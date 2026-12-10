using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading.Channels;

namespace OpenStudyKit.Collectors;

internal sealed class WindowsKeyboardHook : IKeyboardHook
{
    private readonly Channel<string?> _presses = Channel.CreateBounded<string?>(
        new BoundedChannelOptions(1024) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true, SingleWriter = true });
    private readonly NativeMethods.LowLevelMouseProc _callback;
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private uint _threadId;

    public WindowsKeyboardHook() => _callback = OnInput;

    public ChannelReader<string?> Presses => _presses.Reader;

    public Task StartAsync()
    {
        new Thread(Run) { IsBackground = true, Name = "OpenStudyKit keyboard hook" }.Start();
        return _ready.Task;
    }

    public async Task StopAsync()
    {
        if (!_finished.Task.IsCompleted &&
            !NativeMethods.PostThreadMessage(_threadId, NativeMethods.WM_QUIT, UIntPtr.Zero, IntPtr.Zero) &&
            !_finished.Task.IsCompleted)
            throw new Win32Exception(Marshal.GetLastWin32Error());
        await _finished.Task.ConfigureAwait(false);
    }

    private void Run()
    {
        IntPtr hook = IntPtr.Zero;
        try
        {
            _threadId = NativeMethods.GetCurrentThreadId();
            PeekMessage(out _, IntPtr.Zero, 0, 0, 0);
            hook = NativeMethods.SetWindowsHookEx(13, _callback, GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            _ready.SetResult();

            int result;
            while ((result = NativeMethods.GetMessage(out var message, IntPtr.Zero, 0, 0)) > 0)
                NativeMethods.DispatchMessage(ref message);
            if (result < 0) throw new Win32Exception(Marshal.GetLastWin32Error());
            _presses.Writer.TryComplete();
        }
        catch (Exception error)
        {
            _ready.TrySetException(error);
            _presses.Writer.TryComplete(error);
        }
        finally
        {
            if (hook != IntPtr.Zero) NativeMethods.UnhookWindowsHookEx(hook);
            _finished.SetResult();
        }
    }

    private IntPtr OnInput(int code, IntPtr message, IntPtr data)
    {
        if (code == 0 && message.ToInt64() is 0x100 or 0x104)
            _presses.Writer.TryWrite(KeyName(Marshal.ReadInt32(data)));
        return NativeMethods.CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    private static readonly string[] FunctionKeys =
        ["F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12"];

    private static string? KeyName(int key) => key switch
    {
        0xA0 => "LeftShift", 0xA1 => "RightShift",
        0xA2 => "LeftCtrl", 0xA3 => "RightCtrl",
        0xA4 => "LeftAlt", 0xA5 => "RightAlt",
        0x0D => "Enter", 0x1B => "Escape", 0x09 => "Tab", 0x08 => "Back",
        0x21 => "PageUp", 0x22 => "PageDown", 0x23 => "End", 0x24 => "Home",
        0x25 => "Left", 0x26 => "Up", 0x27 => "Right", 0x28 => "Down",
        0x2D => "Insert", 0x2E => "Delete",
        >= 0x70 and <= 0x7B => FunctionKeys[key - 0x70],
        _ => null
    };

    [DllImport("user32.dll", EntryPoint = "PeekMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PeekMessage(out NativeMethods.MSG message, IntPtr window, uint min, uint max, uint remove);

    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? name);
}
