using System.Runtime.InteropServices;

namespace OpenStudyKit.Collectors;

internal sealed class MacSessionNotifications : IDisposable
{
    private const string CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string IO = "/System/Library/Frameworks/IOKit.framework/IOKit";
    private const uint CanSleep = 0xe0000270;
    private const uint WillSleep = 0xe0000280;
    private const uint HasPoweredOn = 0xe0000300;

    private readonly PowerCallback _powerCallback;
    private readonly nint _mode = String("kCFRunLoopDefaultMode");
    private readonly nint _loop = CFRunLoopGetCurrent();
    private nint _lockKey;
    private bool? _wasLocked;
    public bool IsLocked => _wasLocked == true;
    private nint _port;
    private nint _source;
    private uint _connection;
    private uint _notifier;

    public Queue<(string Type, DateTimeOffset Timestamp)> Markers { get; } = new();

    public MacSessionNotifications(bool recordLock, bool recordSleep)
    {
        _powerCallback = OnPower;
        try
        {
            if (recordLock)
            {
                _lockKey = String("CGSSessionScreenIsLocked");
                _wasLocked = ReadLockState();
            }

            if (recordSleep)
            {
                _connection = IORegisterForSystemPower(0, out _port, _powerCallback, out _notifier);
                if (_connection == 0) throw new InvalidOperationException("Could not subscribe to macOS power notifications.");
                _source = IONotificationPortGetRunLoopSource(_port);
                if (_source == 0) throw new InvalidOperationException("Could not attach macOS power notifications.");
                CFRunLoopAddSource(_loop, _source, _mode);
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private bool? ReadLockState()
    {
        var session = CGSessionCopyCurrentDictionary();
        if (session == 0) return null;
        try
        {
            var value = CFDictionaryGetValue(session, _lockKey);
            return value != 0 && CFBooleanGetValue(value);
        }
        finally { CFRelease(session); }
    }

    private void OnPower(nint context, uint service, uint message, nint argument)
    {
        if (message is CanSleep or WillSleep)
            IOAllowPowerChange(_connection, argument);
        if (message == WillSleep) Markers.Enqueue(("suspended", DateTimeOffset.UtcNow));
        if (message == HasPoweredOn) Markers.Enqueue(("resumed", DateTimeOffset.UtcNow));
    }

    public void Wait(CancellationToken token)
    {
        var result = CFRunLoopRunInMode(_mode, 0.5, false);
        if (result == 1) token.WaitHandle.WaitOne(500);
        if (_lockKey != 0 && ReadLockState() is bool locked)
        {
            if (_wasLocked is bool previous && previous != locked)
                Markers.Enqueue((locked ? "locked" : "unlocked", DateTimeOffset.UtcNow));
            _wasLocked = locked;
        }
    }

    public void Dispose()
    {
        if (_source != 0) CFRunLoopRemoveSource(_loop, _source, _mode);
        if (_notifier != 0) IODeregisterForSystemPower(ref _notifier);
        if (_connection != 0) IOServiceClose(_connection);
        if (_port != 0) IONotificationPortDestroy(_port);
        if (_lockKey != 0) CFRelease(_lockKey);
        CFRelease(_mode);
        GC.KeepAlive(_powerCallback);
    }

    private static nint String(string value) => CFStringCreateWithCString(0, value, 0x08000100);

    public static double IdleSeconds() => CGEventSourceSecondsSinceLastEventType(0, uint.MaxValue);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void PowerCallback(nint context, uint service, uint message, nint argument);

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern double CGEventSourceSecondsSinceLastEventType(int state, uint eventType);
    [DllImport(CF)] private static extern nint CFStringCreateWithCString(nint allocator, string value, uint encoding);
    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern nint CGSessionCopyCurrentDictionary();
    [DllImport(CF)] private static extern nint CFDictionaryGetValue(nint dictionary, nint key);
    [DllImport(CF)] [return: MarshalAs(UnmanagedType.I1)] private static extern bool CFBooleanGetValue(nint value);
    [DllImport(CF)] private static extern void CFRelease(nint value);
    [DllImport(CF)] private static extern nint CFRunLoopGetCurrent();
    [DllImport(CF)] private static extern int CFRunLoopRunInMode(nint mode, double seconds, [MarshalAs(UnmanagedType.I1)] bool returnAfterSourceHandled);
    [DllImport(CF)] private static extern void CFRunLoopAddSource(nint loop, nint source, nint mode);
    [DllImport(CF)] private static extern void CFRunLoopRemoveSource(nint loop, nint source, nint mode);
    [DllImport(IO)] private static extern uint IORegisterForSystemPower(nint context, out nint port, PowerCallback callback, out uint notifier);
    [DllImport(IO)] private static extern int IODeregisterForSystemPower(ref uint notifier);
    [DllImport(IO)] private static extern int IOAllowPowerChange(uint connection, nint argument);
    [DllImport(IO)] private static extern int IOServiceClose(uint connection);
    [DllImport(IO)] private static extern nint IONotificationPortGetRunLoopSource(nint port);
    [DllImport(IO)] private static extern void IONotificationPortDestroy(nint port);
}
