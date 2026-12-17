namespace OpenStudyKit.Collectors;

using System;
using System.Diagnostics;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Channels;

internal static class NativeMethods
{
    public const int WH_MOUSE_LL = 14;
    public const int WM_MOUSEMOVE = 0x0200;
    public const int WM_LBUTTONDOWN = 0x0201;
    public const int WM_LBUTTONUP = 0x0202;
    public const int WM_RBUTTONDOWN = 0x0204;
    public const int WM_RBUTTONUP = 0x0205;
    public const int WM_MBUTTONDOWN = 0x0207;
    public const int WM_MBUTTONUP = 0x0208;
    public const int WM_MOUSEWHEEL = 0x020A;
    public const int WM_MOUSEHWHEEL = 0x020E;
    public const uint WM_QUIT = 0x0012;

    public delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    public struct MSLLHOOKSTRUCT
    {
        public POINT pt;
        public uint mouseData;
        public uint flags;
        public uint time;
        public UIntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int x;
        public int y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public UIntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public POINT pt;
        public uint lPrivate;
    }

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr SetWindowsHookEx(
        int idHook,
        LowLevelMouseProc callback,
        IntPtr hMod,
        uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    public static extern IntPtr CallNextHookEx(
        IntPtr hhk, int nCode,
        IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern int GetMessage(
        out MSG lpMsg, IntPtr hWnd,
        uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    public static extern bool TranslateMessage(ref MSG lpMsg);

    [DllImport("user32.dll")]
    public static extern IntPtr DispatchMessage(ref MSG lpMsg);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool PostThreadMessage(
        uint idThread, uint msg,
        UIntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    public static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    public static extern uint GetDoubleClickTime();

    [DllImport("user32.dll")]
    public static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder text, int maxCount);
}

internal sealed class WindowsMouseTracker : IDisposable
{
    private IntPtr _hook;
    private Thread? _thread;
    private uint _threadId;

    private NativeMethods.LowLevelMouseProc? _callback;

    public event Action<int, int, int, int, long>? MouseEvent;

    public void Start()
    {
        if (_thread != null)
            return;

        using var ready = new ManualResetEventSlim();
        var installError = 0;

        _thread = new Thread(() =>
        {
            _threadId = NativeMethods.GetCurrentThreadId();

            _callback = HookCallback;

            _hook = NativeMethods.SetWindowsHookEx(
                NativeMethods.WH_MOUSE_LL,
                _callback,
                IntPtr.Zero,
                0);

            if (_hook == IntPtr.Zero)
                installError = Marshal.GetLastWin32Error();

            ready.Set();

            if (_hook == IntPtr.Zero)
                return;

            int result;
            while ((result = NativeMethods.GetMessage(
                out var msg, IntPtr.Zero, 0, 0)) > 0)
            {
                NativeMethods.TranslateMessage(ref msg);
                NativeMethods.DispatchMessage(ref msg);
            }

            NativeMethods.UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        });

        _thread.IsBackground = true;
        _thread.Start();

        ready.Wait();
        if (_hook == IntPtr.Zero)
        {
            _thread.Join();
            _thread = null;
            throw new Win32Exception(installError, "Failed to install mouse hook.");
        }
    }

    private IntPtr HookCallback(
        int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var data = Marshal.PtrToStructure<
                NativeMethods.MSLLHOOKSTRUCT>(lParam);

            int eventType = unchecked((int)wParam.ToInt64());

            // Keep callback work minimal.
            MouseEvent?.Invoke(
                eventType,
                data.pt.x,
                data.pt.y,
                unchecked((short)(data.mouseData >> 16)),
                Stopwatch.GetTimestamp());
        }

        return NativeMethods.CallNextHookEx(
            _hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_thread == null)
            return;

        NativeMethods.PostThreadMessage(
            _threadId, NativeMethods.WM_QUIT, UIntPtr.Zero, IntPtr.Zero);

        _thread.Join();
        _thread = null;
    }
}


public sealed class MouseActivityCollector : CollectorBase
{
    private readonly SemaphoreSlim _lifecycle = new(1, 1);
    private WindowsMouseTracker? _tracker;
    private MacInputEventTap? _macTracker;
    private Channel<MouseInput>? _events;
    private Task? _processor;
    public override Task? BackgroundWork => _processor;
    private Action<int, int, int, int, long>? _handler;
    private bool _disposed;
    private int _lastClickType;
    private int _lastClickX;
    private int _lastClickY;
    private long _lastClickTime;

    public MouseActivityCollector(MouseCollectionOptions? options = null) : base(new CollectorMetadata(
        "mouse-activity", "Mouse activity", "Records selected clicks, double-clicks, wheel scrolling, and pointer movement, with optional coordinates and foreground window details.",
        false, ["Windows", "macOS"], [],
        [
            new CollectorField("timestamp", "datetime", "Event time; always recorded"),
            new CollectorField("x", "number", "Optional pointer X coordinate"),
            new CollectorField("y", "number", "Optional pointer Y coordinate"),
            new CollectorField("wheelDelta", "number", "Scroll wheel delta"),
            new CollectorField("applicationName", "string", "Optional foreground application"),
            new CollectorField("windowTitle", "string", "Optional window title")
        ]))
    {
        Options = options ?? MouseCollectionSchema.Defaults;
        MouseCollectionSchema.Validate(Options);
    }

    public MouseCollectionOptions Options { get; }

    public override async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsMacOS())
            throw new PlatformNotSupportedException("Mouse activity collection supports Windows and macOS.");

        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (IsRunning)
                return;

            var events = Channel.CreateBounded<MouseInput>(new BoundedChannelOptions(1024)
            {
                SingleReader = true,
                SingleWriter = true,
                FullMode = BoundedChannelFullMode.DropOldest
            });
            if (OperatingSystem.IsMacOS())
            {
                if (Options.ApplicationName || Options.WindowTitle || Options.IgnoredApplicationNames is { Count: > 0 } ||
                    Options.IgnoredWindowTitleContains is { Count: > 0 })
                    MacWindowMonitor.RequireAccessibility("Mouse foreground context");
                var trackerMac = new MacInputEventTap((type, input) =>
                {
                    var point = MacInputEventTap.CGEventGetLocation(input);
                    var delta = type == 22 ? MacInputEventTap.CGEventGetIntegerValueField(input, 11) : 0;
                    if (type == 22 && delta == 0) delta = MacInputEventTap.CGEventGetIntegerValueField(input, 12);
                    var clickCount = MacInputEventTap.CGEventGetIntegerValueField(input, 1);
                    events.Writer.TryWrite(new MouseInput((int)type, point.X, point.Y, delta, 0, IntPtr.Zero, clickCount, DateTimeOffset.UtcNow));
                });
                ulong mask = 0;
                if (Options.Clicks || Options.DoubleClicks) mask |= (1UL << 1) | (1UL << 3) | (1UL << 25);
                if (Options.Movement) mask |= (1UL << 5) | (1UL << 6) | (1UL << 7) | (1UL << 27);
                if (Options.Scroll) mask |= 1UL << 22;
                try { await trackerMac.StartAsync(mask, error => events.Writer.TryComplete(error)).ConfigureAwait(false); }
                catch { trackerMac.Dispose(); throw; }
                _macTracker = trackerMac;
                _events = events;
                _processor = Task.Run(() => ProcessEventsAsync(events.Reader));
                IsRunning = true;
                return;
            }

            var tracker = new WindowsMouseTracker();
            Action<int, int, int, int, long> handler = (type, x, y, wheelDelta, clockTicks) =>
            {
                if (type == NativeMethods.WM_MOUSEMOVE && !Options.Movement ||
                    type is NativeMethods.WM_MOUSEWHEEL or NativeMethods.WM_MOUSEHWHEEL && !Options.Scroll)
                    return;
                events.Writer.TryWrite(new MouseInput(type, x, y, wheelDelta, clockTicks,
                    Options.ApplicationName || Options.WindowTitle || Options.IgnoredWindowTitleContains is { Count: > 0 }
                        || Options.IgnoredApplicationNames is { Count: > 0 }
                        ? NativeMethods.GetForegroundWindow() : IntPtr.Zero));
            };
            tracker.MouseEvent += handler;

            try
            {
                tracker.Start();
                _lastClickType = 0;
                _lastClickTime = 0;
                _tracker = tracker;
                _events = events;
                _handler = handler;
                _processor = Task.Run(() => ProcessEventsAsync(events.Reader));
                IsRunning = true;
            }
            catch
            {
                tracker.MouseEvent -= handler;
                tracker.Dispose();
                events.Writer.TryComplete();
                throw;
            }
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    public override async Task StopAsync()
    {
        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!IsRunning) return;
            if (_tracker is not null)
            {
                _tracker.MouseEvent -= _handler;
                _tracker.Dispose();
            }
            _macTracker?.Dispose();
            _events!.Writer.TryComplete();
            try
            {
                if (_processor is not null)
                    await _processor.ConfigureAwait(false);
            }
            finally
            {
                _tracker = null;
                _macTracker = null;
                _events = null;
                _handler = null;
                _processor = null;
                IsRunning = false;
            }
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    public override async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        _disposed = true;
    }

    private async Task ProcessEventsAsync(ChannelReader<MouseInput> reader)
    {
        await foreach (var input in reader.ReadAllAsync().ConfigureAwait(false))
        {
            string? applicationName = null;
            string? windowTitle = null;
            if (input.Timestamp.HasValue)
            {
                var includeApplication = Options.ApplicationName || Options.IgnoredApplicationNames is { Count: > 0 };
                var includeTitle = Options.WindowTitle || Options.IgnoredWindowTitleContains is { Count: > 0 };
                if (includeApplication || includeTitle)
                    (applicationName, windowTitle) = MacWindowMonitor.ReadMouseContext(includeApplication, includeTitle);
            }
            if (input.ForegroundWindow != IntPtr.Zero &&
                (Options.ApplicationName || Options.IgnoredApplicationNames is { Count: > 0 }))
            {
                NativeMethods.GetWindowThreadProcessId(input.ForegroundWindow, out var processId);
                try
                {
                    using var process = Process.GetProcessById(checked((int)processId));
                    applicationName = process.ProcessName;
                }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
                catch (Win32Exception) { }
            }

            if (WindowEventFilter.MatchesApplicationName(applicationName, Options.IgnoredApplicationNames))
            {
                _lastClickType = 0;
                continue;
            }

            if (input.ForegroundWindow != IntPtr.Zero &&
                (Options.WindowTitle || Options.IgnoredWindowTitleContains is { Count: > 0 }))
            {
                var title = new System.Text.StringBuilder(512);
                if (NativeMethods.GetWindowText(input.ForegroundWindow, title, title.Capacity) > 0)
                    windowTitle = title.ToString();
            }

            if (WindowEventFilter.MatchesTitle(windowTitle, Options.IgnoredWindowTitleContains))
            {
                _lastClickType = 0;
                continue;
            }

            var eventType = GetEventType(input);
            if (eventType is null) continue;

            var data = new Dictionary<string, string>();
            if (Options.Coordinates)
            {
                data["x"] = input.X.ToString(CultureInfo.InvariantCulture);
                data["y"] = input.Y.ToString(CultureInfo.InvariantCulture);
            }
            if (eventType == "scroll")
                data["wheelDelta"] = input.WheelDelta.ToString(CultureInfo.InvariantCulture);

            if (Options.ApplicationName && applicationName is not null)
                data["applicationName"] = applicationName;

            if (Options.WindowTitle && windowTitle is not null)
                data["windowTitle"] = windowTitle;

            Publish(eventType, data, input.Timestamp ?? DateTimeOffset.UtcNow);
        }
    }

    private string? GetEventType(MouseInput input)
    {
        if (input.Timestamp.HasValue)
        {
            return input.Type switch
            {
                1 or 3 or 25 when input.ClickCount == 2 => Options.DoubleClicks ? "double-click" : null,
                1 or 3 or 25 => Options.Clicks ? "click" : null,
                22 => Options.Scroll ? "scroll" : null,
                5 or 6 or 7 or 27 => Options.Movement ? "move" : null,
                _ => null
            };
        }

        switch (input.Type)
        {
            case NativeMethods.WM_LBUTTONDOWN:
            case NativeMethods.WM_RBUTTONDOWN:
            case NativeMethods.WM_MBUTTONDOWN:
                var doubleClick = input.Type == _lastClickType &&
                    (input.ClockTicks - _lastClickTime) * 1000.0 / Stopwatch.Frequency <= NativeMethods.GetDoubleClickTime() &&
                    Math.Abs(input.X - _lastClickX) <= NativeMethods.GetSystemMetrics(36) / 2 &&
                    Math.Abs(input.Y - _lastClickY) <= NativeMethods.GetSystemMetrics(37) / 2;
                _lastClickType = doubleClick ? 0 : input.Type;
                _lastClickTime = input.ClockTicks;
                _lastClickX = (int)input.X;
                _lastClickY = (int)input.Y;
                return doubleClick ? (Options.DoubleClicks ? "double-click" : null) : (Options.Clicks ? "click" : null);
            case NativeMethods.WM_MOUSEWHEEL:
            case NativeMethods.WM_MOUSEHWHEEL:
                return Options.Scroll ? "scroll" : null;
            case NativeMethods.WM_MOUSEMOVE:
                return Options.Movement ? "move" : null;
            default:
                return null;
        }
    }

    private readonly record struct MouseInput(int Type, double X, double Y, long WheelDelta,
        long ClockTicks, IntPtr ForegroundWindow, long ClickCount = 0, DateTimeOffset? Timestamp = null);
}
