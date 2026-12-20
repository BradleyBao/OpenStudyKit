using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Collections.Concurrent;
using Microsoft.Win32;

namespace OpenStudyKit.Collectors;

public sealed class IdleActivityCollector : CollectorBase
{
    public const int DefaultThresholdSeconds = 60;
    private readonly SemaphoreSlim _lifecycle = new(1, 1);
    private CancellationTokenSource? _session;
    private Task? _worker;
    public override Task? BackgroundWork => _worker;
    private bool _disposed;
    private readonly bool _recordLock;
    private readonly bool _recordSleep;

    public IdleActivityCollector(int thresholdSeconds = DefaultThresholdSeconds,
        bool recordLock = false, bool recordSleep = false) : base(new CollectorMetadata(
        "idle-activity", "Session Activity", "Active and idle states with optional lock and sleep events",
        false, ["Windows", "macOS"], [],
        [new CollectorField("secondsSinceLastInput", "decimal", "Time since last session input on active and idle events")]))
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(thresholdSeconds, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(thresholdSeconds, 3600);
        ThresholdSeconds = thresholdSeconds;
        _recordLock = recordLock;
        _recordSleep = recordSleep;
    }

    public int ThresholdSeconds { get; }

    public override async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsMacOS())
            throw new PlatformNotSupportedException("Session Activity requires Windows or macOS.");

        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_worker is { IsCompleted: false }) return;
            await StopCoreAsync().ConfigureAwait(false);
            var initialSeconds = ReadIdleSeconds() ?? throw new Win32Exception(
                Marshal.GetLastWin32Error(), "Could not read session input activity.");
            _session = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var token = _session.Token;
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            IsRunning = true;
            _worker = OperatingSystem.IsMacOS()
                ? Task.Factory.StartNew(() => MonitorMac(initialSeconds, ready, token),
                    CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)
                : Task.Run(() => OperatingSystem.IsWindows()
                    ? MonitorAsync(initialSeconds, ready, token)
                    : throw new PlatformNotSupportedException());
            try { await ready.Task.ConfigureAwait(false); }
            catch
            {
                await StopCoreAsync().ConfigureAwait(false);
                throw;
            }
        }
        finally { _lifecycle.Release(); }
    }

    public override async Task StopAsync()
    {
        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try { await StopCoreAsync().ConfigureAwait(false); }
        finally { _lifecycle.Release(); }
    }

    public override async ValueTask DisposeAsync()
    {
        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            _disposed = true;
            await StopCoreAsync().ConfigureAwait(false);
        }
        finally { _lifecycle.Release(); }
    }

    private async Task StopCoreAsync()
    {
        if (_session is null) return;
        _session.Cancel();
        try { await _worker!.ConfigureAwait(false); }
        finally
        {
            _session.Dispose();
            _session = null;
            _worker = null;
        }
    }

    [SupportedOSPlatform("windows")]
    private async Task MonitorAsync(double initialSeconds, TaskCompletionSource ready, CancellationToken token)
    {
        bool? wasIdle = null;
        bool locked = false;
        bool sleeping = false;
        var markers = new ConcurrentQueue<(string Type, DateTimeOffset Timestamp)>();

        void SessionChanged(object sender, SessionSwitchEventArgs args)
        {
            if (args.Reason == SessionSwitchReason.SessionLock) markers.Enqueue(("locked", DateTimeOffset.UtcNow));
            if (args.Reason == SessionSwitchReason.SessionUnlock) markers.Enqueue(("unlocked", DateTimeOffset.UtcNow));
        }

        void PowerChanged(object sender, PowerModeChangedEventArgs args)
        {
            if (args.Mode == PowerModes.Suspend) markers.Enqueue(("suspended", DateTimeOffset.UtcNow));
            if (args.Mode == PowerModes.Resume) markers.Enqueue(("resumed", DateTimeOffset.UtcNow));
        }

        void Observe(double seconds)
        {
            var isIdle = seconds >= ThresholdSeconds;
            if (wasIdle == isIdle) return;
            wasIdle = isIdle;
            Publish(isIdle ? "idle" : "active", new Dictionary<string, string>
            {
                ["secondsSinceLastInput"] = seconds.ToString("F3", CultureInfo.InvariantCulture)
            });
        }

        try
        {
            token.ThrowIfCancellationRequested();
            if (_recordLock) SystemEvents.SessionSwitch += SessionChanged;
            if (_recordSleep) SystemEvents.PowerModeChanged += PowerChanged;
            ready.TrySetResult();
            Observe(initialSeconds);
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(500));
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
            {
                while (markers.TryDequeue(out var marker))
                {
                    switch (marker.Type)
                    {
                        case "locked": locked = true; break;
                        case "unlocked": locked = false; break;
                        case "suspended": sleeping = true; break;
                        case "resumed": sleeping = false; break;
                    }
                    Publish(marker.Type, new Dictionary<string, string>(), marker.Timestamp);
                    wasIdle = null;
                }
                if (!locked && !sleeping && ReadIdleSeconds() is { } seconds) Observe(seconds);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            ready.TrySetCanceled(token);
        }
        catch (Exception exception) when (ready.TrySetException(exception)) { }
        finally
        {
            if (_recordLock) SystemEvents.SessionSwitch -= SessionChanged;
            if (_recordSleep) SystemEvents.PowerModeChanged -= PowerChanged;
            IsRunning = false;
        }
    }

    private void MonitorMac(double initialSeconds, TaskCompletionSource ready, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            using var notifications = new MacSessionNotifications(_recordLock, _recordSleep);
            bool? wasIdle = null;
            bool locked = notifications.IsLocked;
            bool sleeping = false;
            ready.TrySetResult();
            double seconds = initialSeconds;
            while (!token.IsCancellationRequested)
            {
                while (notifications.Markers.TryDequeue(out var marker))
                {
                    if (marker.Type is "locked" or "unlocked") locked = marker.Type == "locked";
                    if (marker.Type is "suspended" or "resumed") sleeping = marker.Type == "suspended";
                    Publish(marker.Type, new Dictionary<string, string>(), marker.Timestamp);
                    wasIdle = null;
                }

                var idle = seconds >= ThresholdSeconds;
                if (!locked && !sleeping && wasIdle != idle)
                {
                    wasIdle = idle;
                    Publish(idle ? "idle" : "active", new Dictionary<string, string>
                    {
                        ["secondsSinceLastInput"] = seconds.ToString("F3", CultureInfo.InvariantCulture)
                    });
                }

                notifications.Wait(token);
                seconds = MacSessionNotifications.IdleSeconds();
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { ready.TrySetCanceled(token); }
        catch (Exception exception) when (ready.TrySetException(exception)) { }
        finally { IsRunning = false; }
    }

    internal static double? ReadIdleSeconds()
    {
        if (OperatingSystem.IsMacOS()) return MacSessionNotifications.IdleSeconds();

        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        if (!GetLastInputInfo(ref info)) return null;

        // Windows exposes the last-input tick as a wrapping 32-bit counter.
        return unchecked((uint)Environment.TickCount - info.Tick) / 1000.0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public uint Size;
        public uint Tick;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLastInputInfo(ref LastInputInfo info);
}
