using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace OpenStudyKit.Collectors;

internal sealed class MacWindowMonitor(WindowCollectionOptions options) : IWindowMonitor
{
    private const string Accessibility = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string AppKit = "/System/Library/Frameworks/AppKit.framework/AppKit";
    private const string ObjectiveC = "/usr/lib/libobjc.A.dylib";
    private static readonly Lazy<nint> AppKitHandle = new(() => NativeLibrary.Load(AppKit));
    private const uint Utf8 = 0x08000100;
    private readonly CancellationTokenSource _stop = new();
    private Task? _worker;
    public Task? BackgroundWork => _worker;

    public event Action<string, WindowInfo>? WindowEvent;

    public void Start()
    {
        RequireAccessibility("Window activity");
        _ = AppKitHandle.Value;
        _worker = Task.Run(ObserveAsync);
    }

    internal static void RequireAccessibility(string activity)
    {
        if (!AXIsProcessTrusted())
            throw new UnauthorizedAccessException(
                $"{activity} requires Accessibility permission on macOS. Enable it for the host app in System Settings → Privacy & Security → Accessibility.");
    }

    private async Task ObserveAsync()
    {
        var system = AXUIElementCreateSystemWide();
        nint previous = 0;
        var applications = new Dictionary<int, Dictionary<nint, WindowState>>();
        bool baseline = true;
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
            do
            {
                if (options.Focus)
                    ObserveFocus(system, ref previous);
                if (options.Open || options.Close || options.Minimize || options.Restore || options.Maximize || options.FullScreen)
                    ObserveWindows(applications, baseline);
                baseline = false;
            }
            while (await timer.WaitForNextTickAsync(_stop.Token).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
        finally
        {
            if (previous != 0) CFRelease(previous);
            if (system != 0) CFRelease(system);
            foreach (var windows in applications.Values)
                foreach (var window in windows.Keys)
                    CFRelease(window);
        }
    }

    private void ObserveFocus(nint system, ref nint previous)
    {
        using var app = ReadAttribute(system, "AXFocusedApplication");
        using var window = ReadAttribute(app.Value, "AXFocusedWindow");
        if (previous != 0 && window.Value != 0 && CFEqual(previous, window.Value))
            return;

        if (previous != 0) CFRelease(previous);
        previous = window.Value == 0 ? 0 : CFRetain(window.Value);
        if (previous == 0) return;

        AXUIElementGetPid(app.Value, out var pid);
        WindowEvent?.Invoke("focus", ReadInfo(previous, pid));
    }

    private void ObserveWindows(Dictionary<int, Dictionary<nint, WindowState>> applications, bool baseline)
    {
        var running = ReadRunningApplications();
        if (running is null) return;

        foreach (int pid in running)
        {
            _stop.Token.ThrowIfCancellationRequested();
            using var app = new OwnedReference(AXUIElementCreateApplication(pid));
            AXUIElementSetMessagingTimeout(app.Value, 0.1f);
            using var list = ReadAttribute(app.Value, "AXWindows");
            if (list.Value == 0 || CFGetTypeID(list.Value) != CFArrayGetTypeID())
                continue;

            if (!applications.TryGetValue(pid, out var windows))
            {
                windows = new Dictionary<nint, WindowState>(WindowIdentity.Instance);
                applications.Add(pid, windows);
            }

            var seen = new HashSet<nint>(WindowIdentity.Instance);
            using var focused = ReadAttribute(app.Value, "AXFocusedWindow");
            var count = CFArrayGetCount(list.Value);
            for (nint i = 0; i <= count; i++)
            {
                _stop.Token.ThrowIfCancellationRequested();
                // A window moving into a full-screen Space can be absent from AXWindows.
                var window = i == count ? focused.Value : CFArrayGetValueAtIndex(list.Value, i);
                if (window == 0 || !seen.Add(window)) continue;
                bool? minimized = null;
                if (options.Minimize || options.Restore)
                {
                    using var value = ReadAttribute(window, "AXMinimized");
                    if (value.Value != 0 && CFGetTypeID(value.Value) == CFBooleanGetTypeID())
                        minimized = CFBooleanGetValue(value.Value);
                }

                bool? fullScreen = options.FullScreen || options.Maximize ? (ReadBoolean(window, "AXFullScreen") ?? IsScreenSized(window, fullScreen: true)) : null;
                bool? maximized = options.Maximize && minimized != true
                    ? fullScreen == true ? false : IsScreenSized(window, fullScreen: false)
                    : null;

                var info = ReadInfo(window, pid);
                if (windows.TryGetValue(window, out var old))
                {
                    windows[window] = new WindowState(info, minimized ?? old.Minimized,
                        maximized ?? old.Maximized, fullScreen ?? old.FullScreen);
                    if (options.Maximize && old.Maximized is bool wasMaximized &&
                        maximized is bool isMaximized && wasMaximized != isMaximized)
                        WindowEvent?.Invoke(isMaximized ? "maximize" : "exit-maximize", info);
                    if (options.FullScreen && old.FullScreen is bool previousFullScreen &&
                        fullScreen is bool currentFullScreen && previousFullScreen != currentFullScreen)
                        WindowEvent?.Invoke(currentFullScreen ? "enter-full-screen" : "exit-full-screen", info);
                    if (old.Minimized == false && minimized == true && options.Minimize)
                        WindowEvent?.Invoke("minimize", info);
                    if (old.Minimized == true && minimized == false && options.Restore)
                        WindowEvent?.Invoke("restore", info);
                }
                else
                {
                    windows.Add(CFRetain(window), new WindowState(info, minimized, maximized, fullScreen));
                    if (!baseline && options.Open)
                        WindowEvent?.Invoke("open", info);
                }
            }

            foreach (var window in windows.Keys.Where(window => !seen.Contains(window)).ToArray())
            {
                var state = windows[window];
                if (options.FullScreen && state.MissingSamples < 4)
                {
                    windows[window] = state with { MissingSamples = state.MissingSamples + 1 };
                    continue;
                }

                windows.Remove(window);
                CFRelease(window);
                if (options.Close) WindowEvent?.Invoke("close", state.Info);
            }
        }

        foreach (var pid in applications.Keys.Where(pid => !running.Contains(pid)).ToArray())
        {
            var windows = applications[pid];
            applications.Remove(pid);
            foreach (var window in windows.Keys) CFRelease(window);
            if (options.Close)
                foreach (var state in windows.Values)
                    WindowEvent?.Invoke("close", state.Info);
        }
    }

    private static HashSet<int>? ReadRunningApplications()
    {
        var pool = objc_autoreleasePoolPush();
        try
        {
            var workspace = Send(objc_getClass("NSWorkspace"), sel_registerName("sharedWorkspace"));
            var apps = Send(workspace, sel_registerName("runningApplications"));
            if (apps == 0) return null;

            var atIndex = sel_registerName("objectAtIndex:");
            var processId = sel_registerName("processIdentifier");
            var count = Send(apps, sel_registerName("count"));
            var result = new HashSet<int>();
            for (nint i = 0; i < count; i++)
            {
                int pid = SendInt(SendIndex(apps, atIndex, i), processId);
                if (pid > 0) result.Add(pid);
            }

            return result;
        }
        finally { objc_autoreleasePoolPop(pool); }
    }

    internal static (string? Application, string? Title) ReadMouseContext(bool includeApplication, bool includeTitle)
    {
        using var system = new OwnedReference(AXUIElementCreateSystemWide());
        using var application = ReadAttribute(system.Value, "AXFocusedApplication");
        if (application.Value == 0) return default;
        AXUIElementSetMessagingTimeout(application.Value, 0.1f);
        string? name = null;
        if (includeApplication && AXUIElementGetPid(application.Value, out var pid) == 0)
            name = ProcessName(pid);
        if (!includeTitle) return (name, null);
        using var window = ReadAttribute(application.Value, "AXFocusedWindow");
        if (window.Value != 0) AXUIElementSetMessagingTimeout(window.Value, 0.1f);
        using var title = ReadAttribute(window.Value, "AXTitle");
        return (name, ReadString(title.Value));
    }

    internal static bool IsForegroundApplication(string expected)
    {
        _ = AppKitHandle.Value;
        var pool = objc_autoreleasePoolPush();
        try
        {
            var workspace = Send(objc_getClass("NSWorkspace"), sel_registerName("sharedWorkspace"));
            var app = Send(workspace, sel_registerName("frontmostApplication"));
            if (app == 0) return false;
            var identifier = Send(app, sel_registerName("bundleIdentifier"));
            var bundleId = Marshal.PtrToStringUTF8(Send(identifier, sel_registerName("UTF8String")));
            var pid = SendInt(app, sel_registerName("processIdentifier"));
            return string.Equals(expected, bundleId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(expected, ProcessName(pid), StringComparison.OrdinalIgnoreCase);
        }
        finally { objc_autoreleasePoolPop(pool); }
    }

    private WindowInfo ReadInfo(nint window, int pid)
    {
        string? title = null;
        if (options.WindowTitle || options.IgnoredWindowTitleContains is { Count: > 0 })
        {
            using var value = ReadAttribute(window, "AXTitle");
            title = ReadString(value.Value);
        }

        var name = options.ApplicationName || options.IgnoredApplicationNames is { Count: > 0 }
            ? ProcessName(pid) : null;
        return new WindowInfo((uint)Math.Max(pid, 0), name, title);
    }

    private readonly record struct WindowState(WindowInfo Info, bool? Minimized, bool? Maximized, bool? FullScreen, int MissingSamples = 0);

    private sealed class WindowIdentity : IEqualityComparer<nint>
    {
        public static WindowIdentity Instance { get; } = new();

        public bool Equals(nint first, nint second) => first == second || CFEqual(first, second);
        public int GetHashCode(nint window) => unchecked((int)CFHash(window));
    }

    private static bool? ReadBoolean(nint window, string attribute)
    {
        using var value = ReadAttribute(window, attribute);
        return value.Value != 0 && CFGetTypeID(value.Value) == CFBooleanGetTypeID()
            ? CFBooleanGetValue(value.Value) : null;
    }

    private static bool? IsScreenSized(nint window, bool fullScreen)
    {
        using var position = ReadAttribute(window, "AXPosition");
        using var size = ReadAttribute(window, "AXSize");
        if (position.Value == 0 || size.Value == 0 ||
            CFGetTypeID(position.Value) != AXValueGetTypeID() || CFGetTypeID(size.Value) != AXValueGetTypeID() ||
            !AXValueGetValue(position.Value, 1, out var origin) ||
            !AXValueGetValue(size.Value, 2, out var dimensions))
            return null;

        // AX coordinates have a top-left origin. AppKit uses the primary screen's bottom-left.
        var pool = objc_autoreleasePoolPush();
        try
        {
            var screens = Send(objc_getClass("NSScreen"), sel_registerName("screens"));
            var count = Send(screens, sel_registerName("count"));
            if (count == 0) return null;
            var atIndex = sel_registerName("objectAtIndex:");
            var primary = SendIndex(screens, atIndex, 0);
            double top = ReadRect(primary, "frame").Size.Y;
            for (nint i = 0; i < count; i++)
            {
                var area = ReadRect(SendIndex(screens, atIndex, i), fullScreen ? "frame" : "visibleFrame");
                if (Near(origin.X, area.Origin.X) && Near(origin.Y, top - area.Origin.Y - area.Size.Y) &&
                    Near(dimensions.X, area.Size.X) && Near(dimensions.Y, area.Size.Y))
                    return true;
            }
            return false;
        }
        finally { objc_autoreleasePoolPop(pool); }
    }

    private static bool Near(double actual, double expected) => Math.Abs(actual - expected) <= 3;

    private static Rectangle ReadRect(nint receiver, string selectorName)
    {
        var selector = sel_registerName(selectorName);
        if (RuntimeInformation.ProcessArchitecture == Architecture.X64)
        {
            SendRectX64(out var result, receiver, selector);
            return result;
        }

        return SendRect(receiver, selector);
    }

    [StructLayout(LayoutKind.Sequential)]
    private record struct Pair(double X, double Y);

    [StructLayout(LayoutKind.Sequential)]
    private record struct Rectangle(Pair Origin, Pair Size);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend_stret")]
    private static extern void SendRectX64(out Rectangle result, nint receiver, nint selector);
    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern Rectangle SendRect(nint receiver, nint selector);
    [DllImport(Accessibility)]
    private static extern nuint AXValueGetTypeID();
    [DllImport(Accessibility)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool AXValueGetValue(nint value, int type, out Pair result);

    private static string? ProcessName(int pid)
    {
        if (pid <= 0) return null;
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.ProcessName;
        }
        catch (ArgumentException) { return null; }
        catch (InvalidOperationException) { return null; }
        catch (Win32Exception) { return null; }
    }

    private static OwnedReference ReadAttribute(nint element, string name)
    {
        if (element == 0) return new OwnedReference(0);
        using var attribute = new OwnedReference(CFStringCreateWithCString(0, name, Utf8));
        return new OwnedReference(
            AXUIElementCopyAttributeValue(element, attribute.Value, out var value) == 0 ? value : 0);
    }

    private static string? ReadString(nint value)
    {
        if (value == 0 || CFGetTypeID(value) != CFStringGetTypeID()) return null;
        var buffer = new byte[4096];
        if (!CFStringGetCString(value, buffer, buffer.Length, Utf8)) return null;
        return Encoding.UTF8.GetString(buffer, 0, Array.IndexOf(buffer, (byte)0));
    }

    public void Dispose()
    {
        _stop.Cancel();
        try { _worker?.GetAwaiter().GetResult(); }
        finally { _stop.Dispose(); }
    }

    private readonly struct OwnedReference(nint value) : IDisposable
    {
        public nint Value { get; } = value;

        public void Dispose()
        {
            if (Value != 0) CFRelease(Value);
        }
    }

    [DllImport(ObjectiveC)]
    private static extern nint objc_autoreleasePoolPush();
    [DllImport(ObjectiveC)]
    private static extern void objc_autoreleasePoolPop(nint pool);
    [DllImport(ObjectiveC)]
    private static extern nint objc_getClass(string name);
    [DllImport(ObjectiveC)]
    private static extern nint sel_registerName(string name);
    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern nint Send(nint receiver, nint selector);
    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern nint SendIndex(nint receiver, nint selector, nint index);
    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern int SendInt(nint receiver, nint selector);
    [DllImport(Accessibility)]
    private static extern nint AXUIElementCreateApplication(int pid);
    [DllImport(Accessibility)]
    private static extern int AXUIElementSetMessagingTimeout(nint element, float timeout);
    [DllImport(CoreFoundation)]
    private static extern nuint CFHash(nint value);
    [DllImport(CoreFoundation)]
    private static extern nuint CFArrayGetTypeID();
    [DllImport(CoreFoundation)]
    private static extern nint CFArrayGetCount(nint array);
    [DllImport(CoreFoundation)]
    private static extern nint CFArrayGetValueAtIndex(nint array, nint index);
    [DllImport(CoreFoundation)]
    private static extern nuint CFBooleanGetTypeID();
    [DllImport(CoreFoundation)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CFBooleanGetValue(nint value);
    [DllImport(Accessibility)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool AXIsProcessTrusted();
    [DllImport(Accessibility)]
    private static extern nint AXUIElementCreateSystemWide();
    [DllImport(Accessibility)]
    private static extern int AXUIElementCopyAttributeValue(nint element, nint attribute, out nint value);
    [DllImport(Accessibility)]
    private static extern int AXUIElementGetPid(nint element, out int pid);
    [DllImport(CoreFoundation)]
    private static extern nint CFStringCreateWithCString(nint allocator, string text, uint encoding);
    [DllImport(CoreFoundation)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CFStringGetCString(nint value, [Out] byte[] buffer, nint size, uint encoding);
    [DllImport(CoreFoundation)]
    private static extern nuint CFGetTypeID(nint value);
    [DllImport(CoreFoundation)]
    private static extern nuint CFStringGetTypeID();
    [DllImport(CoreFoundation)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CFEqual(nint first, nint second);
    [DllImport(CoreFoundation)]
    private static extern nint CFRetain(nint value);
    [DllImport(CoreFoundation)]
    private static extern void CFRelease(nint value);
}
