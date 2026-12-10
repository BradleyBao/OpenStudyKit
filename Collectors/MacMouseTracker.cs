using System.Runtime.InteropServices;

namespace OpenStudyKit.Collectors;

internal sealed class MacMouseTracker(Action<uint, double, double, long, long, DateTimeOffset> publish) : IDisposable
{
    private const string Graphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string Foundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Thread? _thread;
    private volatile bool _stopping;

    public Task StartAsync(ulong mask, Action<Exception> failed)
        => StartAsync(mask, ReadMouseEvent, failed, "mouse");

    internal Task StartAsync(ulong mask, Action<uint, nint> observe, Action<Exception> failed, string category)
    {
        _thread = new Thread(() => Run(mask, observe, failed, category)) { IsBackground = true };
        _thread.Start();
        return _ready.Task;
    }

    private void ReadMouseEvent(uint type, nint evt)
    {
        var point = CGEventGetLocation(evt);
        var delta = type == 22 ? CGEventGetIntegerValueField(evt, 11) : 0;
        if (type == 22 && delta == 0) delta = CGEventGetIntegerValueField(evt, 12);
        publish(type, point.X, point.Y, delta, CGEventGetIntegerValueField(evt, 1), DateTimeOffset.UtcNow);
    }

    private void Run(ulong mask, Action<uint, nint> observe, Action<Exception> failed, string category)
    {
        nint tap = 0, source = 0, mode = 0;
        TapCallback callback = OnEvent;
        try
        {
            tap = CGEventTapCreate(1, 0, 1, mask, callback, 0);
            if (tap == 0)
                throw new InvalidOperationException($"Could not start the macOS {category} event tap. Check Input Monitoring permissions for the host application.");
            source = CFMachPortCreateRunLoopSource(0, tap, 0);
            mode = CFStringCreateWithCString(0, "kCFRunLoopDefaultMode", 0x08000100);
            if (source == 0 || mode == 0) throw new InvalidOperationException("Could not initialize the mouse event run loop.");
            CFRunLoopAddSource(CFRunLoopGetCurrent(), source, mode);
            CGEventTapEnable(tap, true);
            _ready.SetResult();
            while (!_stopping)
                CFRunLoopRunInMode(mode, 0.1, false);
        }
        catch (Exception error)
        {
            if (!_ready.TrySetException(error)) failed(error);
        }
        finally
        {
            if (tap != 0) CFMachPortInvalidate(tap);
            if (source != 0) CFRelease(source);
            if (mode != 0) CFRelease(mode);
            if (tap != 0) CFRelease(tap);
            GC.KeepAlive(callback);
        }

        nint OnEvent(nint proxy, uint type, nint evt, nint user)
        {
            try
            {
                if (_stopping) return evt;
                if (type is 0xfffffffe or 0xffffffff)
                    CGEventTapEnable(tap, true);
                else if (evt != 0)
                    observe(type, evt);
            }
            catch (Exception error)
            {
                _stopping = true;
                failed(error);
            }
            return evt;
        }
    }

    public void Dispose()
    {
        _stopping = true;
        _thread?.Join();
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate nint TapCallback(nint proxy, uint type, nint evt, nint user);
    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public double X; public double Y; }
    [DllImport(Graphics)] private static extern nint CGEventTapCreate(uint location, uint placement, uint options, ulong mask, TapCallback callback, nint user);
    [DllImport(Graphics)] private static extern void CGEventTapEnable(nint tap, [MarshalAs(UnmanagedType.I1)] bool enabled);
    [DllImport(Graphics)] private static extern Point CGEventGetLocation(nint evt);
    [DllImport(Graphics)] internal static extern long CGEventGetIntegerValueField(nint evt, uint field);
    [DllImport(Graphics)] internal static extern ulong CGEventGetFlags(nint evt);
    [DllImport(Foundation)] private static extern nint CFMachPortCreateRunLoopSource(nint allocator, nint port, nint order);
    [DllImport(Foundation)] private static extern void CFMachPortInvalidate(nint port);
    [DllImport(Foundation)] private static extern nint CFRunLoopGetCurrent();
    [DllImport(Foundation)] private static extern void CFRunLoopAddSource(nint loop, nint source, nint mode);
    [DllImport(Foundation)] private static extern int CFRunLoopRunInMode(nint mode, double seconds, [MarshalAs(UnmanagedType.I1)] bool returnAfterSourceHandled);
    [DllImport(Foundation)] private static extern nint CFStringCreateWithCString(nint allocator, string text, uint encoding);
    [DllImport(Foundation)] private static extern void CFRelease(nint value);
}
