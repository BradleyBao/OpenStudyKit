using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;

namespace OpenStudyKit.Collectors;

public sealed class IdleActivityCollector : CollectorBase
{
    public const int DefaultThresholdSeconds = 60;
    private readonly SemaphoreSlim _lifecycle = new(1, 1);
    private CancellationTokenSource? _session;
    private Task? _worker;
    private bool _disposed;

    public IdleActivityCollector(int thresholdSeconds = DefaultThresholdSeconds) : base(new CollectorMetadata(
        "idle-activity", "Active / idle", "Session input inactivity and state changes",
        false, ["Windows"], [],
        [new CollectorField("secondsSinceLastInput", "decimal", "Time since the last session input at observation")]))
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(thresholdSeconds, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(thresholdSeconds, 3600);
        ThresholdSeconds = thresholdSeconds;
    }

    public int ThresholdSeconds { get; }

    public override async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Active / idle collection currently supports Windows only.");

        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_worker is { IsCompleted: false }) return;
            await StopCoreAsync().ConfigureAwait(false);
            var initialSeconds = ReadIdleSeconds() ?? throw new Win32Exception(
                Marshal.GetLastWin32Error(), "Could not read Windows session input activity.");
            _session = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var token = _session.Token;
            IsRunning = true;
            _worker = Task.Run(() => MonitorAsync(initialSeconds, token));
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

    private async Task MonitorAsync(double initialSeconds, CancellationToken token)
    {
        bool? wasIdle = null;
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
            Observe(initialSeconds);
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(500));
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
                if (ReadIdleSeconds() is { } seconds) Observe(seconds);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally { IsRunning = false; }
    }

    private static double? ReadIdleSeconds()
    {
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
