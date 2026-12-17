using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace OpenStudyKit.Collectors;

internal interface IWindowMonitor : IDisposable
{
    Task? BackgroundWork => null;
    event Action<string, WindowInfo>? WindowEvent;
    void Start();
}

internal sealed class GlobalWindowMonitor : IWindowMonitor
{
    private const uint EventSystemForeground = 0x0003;
    private const uint EventSystemMinimizeStart = 0x0016;
    private const uint EventSystemMinimizeEnd = 0x0017;
    private const uint EventObjectCreate = 0x8000;
    private const uint EventObjectDestroy = 0x8001;
    private const uint WmQuit = 0x0012;
    private const int ObjidWindow = 0;
    private const int ChildidSelf = 0;

    private const uint EventObjectLocationChange = 0x800B;
    private readonly Dictionary<nint, (bool Maximized, bool FullScreen)> _states = [];

    [StructLayout(LayoutKind.Sequential)]
    private record struct Bounds(int Left, int Top, int Right, int Bottom);

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Bounds Monitor;
        public Bounds Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(nint window);
    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint window, out Bounds bounds);
    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint window, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(nint window, int index);

    private bool TracksSize => _options.Maximize || _options.FullScreen;

    private readonly List<IntPtr> _hooks = [];
    private readonly Dictionary<IntPtr, WindowInfo> _windows = [];
    private readonly WindowCollectionOptions _options;
    private readonly WinEventDelegate _callback;
    private Thread? _thread;
    private uint _threadId;

    public event Action<string, WindowInfo>? WindowEvent;

    public GlobalWindowMonitor(WindowCollectionOptions options)
    {
        _options = options;
        _callback = OnWinEvent;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void WinEventDelegate(IntPtr hook, uint type, IntPtr hwnd, int objectId,
        int childId, uint eventThread, uint eventTime);

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public IntPtr Window;
        public uint Id;
        public UIntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public int X;
        public int Y;
        public uint Private;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module,
        WinEventDelegate callback, uint processId, uint threadId, uint flags);
    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetMessage(out Message message, IntPtr window, uint min, uint max);
    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref Message message);
    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessage(ref Message message);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PeekMessage(out Message message, IntPtr window, uint min, uint max, uint remove);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostThreadMessage(uint threadId, uint message, UIntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, StringBuilder text, int capacity);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr window, uint flags);

    public void Start()
    {
        if (_thread is not null) return;
        using var ready = new ManualResetEventSlim();
        Exception? failure = null;
        _thread = new Thread(() =>
        {
            try
            {
                _threadId = GetCurrentThreadId();
                PeekMessage(out _, IntPtr.Zero, 0, 0, 0);
                if (_options.Focus) Register(EventSystemForeground);
                if (_options.Open || _options.Close) Register(EventObjectCreate);
                if (_options.Close || TracksSize) Register(EventObjectDestroy);
                if (TracksSize) Register(EventObjectLocationChange);
                if (_options.Minimize) Register(EventSystemMinimizeStart);
                if (_options.Restore) Register(EventSystemMinimizeEnd);
                ready.Set();

                while (GetMessage(out var message, IntPtr.Zero, 0, 0) > 0)
                {
                    TranslateMessage(ref message);
                    DispatchMessage(ref message);
                }
            }
            catch (Exception ex)
            {
                failure = ex;
                ready.Set();
            }
            finally
            {
                foreach (var hook in _hooks) UnhookWinEvent(hook);
                _hooks.Clear();
                _windows.Clear();
                _states.Clear();
            }
        }) { IsBackground = true, Name = "OpenStudyKit Window Monitor" };
        _thread.Start();
        ready.Wait();
        if (failure is null) return;
        _thread.Join();
        _thread = null;
        throw failure;
    }

    private void Register(uint eventId)
    {
        var hook = SetWinEventHook(eventId, eventId, IntPtr.Zero, _callback, 0, 0, 0);
        if (hook == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Failed to install window event hook.");
        _hooks.Add(hook);
    }

    private void OnWinEvent(IntPtr hook, uint type, IntPtr hwnd, int objectId,
        int childId, uint eventThread, uint eventTime)
    {
        if (hwnd == IntPtr.Zero) return;
        if (type is EventObjectCreate or EventObjectDestroy &&
            (objectId != ObjidWindow || childId != ChildidSelf)) return;
        if (type == EventObjectCreate && GetAncestor(hwnd, 2) != hwnd) return;

        try
        {
            if (type == EventObjectDestroy)
            {
                _states.Remove(hwnd);
                if (_windows.Remove(hwnd, out var closed)) WindowEvent?.Invoke("close", closed);
                return;
            }

            if (type == EventObjectLocationChange)
            {
                if (objectId == ObjidWindow && childId == ChildidSelf && GetAncestor(hwnd, 2) == hwnd)
                    ObserveSize(hwnd);
                return;
            }

            if (type == EventObjectCreate)
            {
                var created = ReadInfo(hwnd);
                if (_options.Close) _windows[hwnd] = created;
                if (_options.Open) WindowEvent?.Invoke("open", created);
                return;
            }

            var info = ReadInfo(hwnd);
            var name = type switch
            {
                EventSystemForeground => "focus",
                EventSystemMinimizeStart => "minimize",
                EventSystemMinimizeEnd => "restore",
                _ => null
            };
            if (name is not null)
                WindowEvent?.Invoke(name, info);
        }
        catch (Exception)
        {
            // Native callbacks must not throw across the Win32 boundary.
        }
    }

    private void ObserveSize(nint window)
    {
        if (IsIconic(window)) return;
        bool maximized = IsZoomed(window);
        bool fullScreen = false;
        if (_options.FullScreen && (GetWindowLong(window, -16) & 0x00C00000) == 0 &&
            GetWindowRect(window, out var bounds))
        {
            var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            fullScreen = GetMonitorInfo(MonitorFromWindow(window, 2), ref monitor) && bounds == monitor.Monitor;
        }

        _states.TryGetValue(window, out var previous);
        _states[window] = (maximized, fullScreen);
        if (_options.Maximize && maximized != previous.Maximized)
            WindowEvent?.Invoke(maximized ? "maximize" : "exit-maximize", ReadInfo(window));
        if (_options.FullScreen && fullScreen != previous.FullScreen)
            WindowEvent?.Invoke(fullScreen ? "enter-full-screen" : "exit-full-screen", ReadInfo(window));
    }

    private WindowInfo ReadInfo(IntPtr hwnd)
    {
        uint processId = 0;
        string? applicationName = null;
        string? title = null;
        if (_options.ApplicationName || _options.ProcessId || _options.IgnoredApplicationNames is { Count: > 0 })
            GetWindowThreadProcessId(hwnd, out processId);
        if ((_options.ApplicationName || _options.IgnoredApplicationNames is { Count: > 0 }) && processId != 0)
        {
            try
            {
                using var process = Process.GetProcessById(checked((int)processId));
                applicationName = process.ProcessName;
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            catch (Win32Exception) { }
        }
        if (_options.WindowTitle || _options.IgnoredWindowTitleContains is { Count: > 0 })
        {
            var buffer = new StringBuilder(512);
            if (GetWindowText(hwnd, buffer, buffer.Capacity) > 0)
                title = buffer.ToString();
        }
        return new WindowInfo(processId, applicationName, title);
    }

    public void Dispose()
    {
        if (_thread is null) return;
        PostThreadMessage(_threadId, WmQuit, UIntPtr.Zero, IntPtr.Zero);
        _thread.Join();
        _thread = null;
    }

}

internal sealed record WindowInfo(uint ProcessId, string? ApplicationName, string? WindowTitle);

public sealed class WindowActivityCollector : CollectorBase
{
    private readonly SemaphoreSlim _lifecycle = new(1, 1);
    private IWindowMonitor? _monitor;
    private bool _disposed;

    public WindowActivityCollector(WindowCollectionOptions? options = null) : base(new CollectorMetadata(
        "window-activity", "Window activity", OperatingSystem.IsMacOS()
            ? "Foreground window and lifecycle events. Requires Accessibility permission on macOS. Brief changes and windows that apps do not expose may be missed."
            : "Foreground window and lifecycle events",
        false, ["Windows", "macOS"], [],
        [
            new CollectorField("timestamp", "datetime", "Event time; always included"),
            new CollectorField("applicationName", "string", "Optional process name"),
            new CollectorField("processId", "integer", "Optional process ID"),
            new CollectorField("windowTitle", "string", "Optional window title")
        ]))
    {
        Options = options ?? WindowCollectionSchema.Defaults;
        WindowCollectionSchema.Validate(Options);
    }

    public WindowCollectionOptions Options { get; }
    public override Task? BackgroundWork => _monitor?.BackgroundWork;

    public override async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsMacOS())
            throw new PlatformNotSupportedException("Window activity collection requires Windows or macOS.");
        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (IsRunning) return;
            IWindowMonitor monitor = OperatingSystem.IsMacOS()
                ? new MacWindowMonitor(Options)
                : new GlobalWindowMonitor(Options);
            monitor.WindowEvent += OnWindowEvent;
            try
            {
                monitor.Start();
                _monitor = monitor;
                IsRunning = true;
            }
            catch
            {
                monitor.WindowEvent -= OnWindowEvent;
                monitor.Dispose();
                throw;
            }
        }
        finally { _lifecycle.Release(); }
    }

    public override async Task StopAsync()
    {
        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!IsRunning) return;
            var monitor = _monitor!;
            monitor.WindowEvent -= OnWindowEvent;
            try { monitor.Dispose(); }
            finally
            {
                _monitor = null;
                IsRunning = false;
            }
        }
        finally { _lifecycle.Release(); }
    }

    public override async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        _disposed = true;
    }

    private void OnWindowEvent(string eventType, WindowInfo info)
    {
        if (WindowEventFilter.ShouldIgnore(Options, info.ApplicationName, info.WindowTitle)) return;
        var data = new Dictionary<string, string>();
        if (Options.ApplicationName && info.ApplicationName is not null)
            data["applicationName"] = info.ApplicationName;
        if (Options.ProcessId && info.ProcessId != 0)
            data["processId"] = info.ProcessId.ToString(CultureInfo.InvariantCulture);
        if (Options.WindowTitle && info.WindowTitle is not null)
            data["windowTitle"] = info.WindowTitle;
        Publish(eventType, data);
    }
}
