using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Participant;

internal sealed class QuestionnaireSystemNotification(Window owner) : IDisposable
{
    private const uint CallbackMessage = 0x8000 + 45;
    private const uint BalloonClick = 0x0405;
    private const uint IconId = 0x4f534b;
    private SubclassProc? _callback;
    private nint _handle;

    public bool Show(Action open)
    {
        if (OperatingSystem.IsWindows())
            return ShowWindows(open);
        if (!OperatingSystem.IsMacOS()) return false;

        // Notification Center can surface this reminder. The Participant window
        // also provides an entry point for the pending questionnaire.
        try
        {
            using var process = Process.Start(new ProcessStartInfo("/usr/bin/osascript")
            {
                UseShellExecute = false,
                ArgumentList = { "-e", "display notification \"Open Participant to answer.\" with title \"Research questionnaire ready\"" }
            });
            return process is not null;
        }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    private bool ShowWindows(Action open)
    {
        _handle = owner.TryGetPlatformHandle()?.Handle ?? 0;
        if (_handle == 0) return false;
        _callback = (window, message, wParam, lParam, id, data) =>
        {
            if (message == CallbackMessage && (uint)wParam == IconId && (uint)lParam == BalloonClick)
                Dispatcher.UIThread.Post(open);
            return DefSubclassProc(window, message, wParam, lParam);
        };
        if (!SetWindowSubclass(_handle, _callback, IconId, 0))
        {
            _callback = null;
            _handle = 0;
            return false;
        }

        var info = NewData();
        info.Flags = 1 | 2 | 16; // NIF_MESSAGE, NIF_ICON, NIF_INFO
        info.Callback = CallbackMessage;
        info.Icon = LoadIcon(0, 32512); // IDI_APPLICATION
        info.Title = "Research questionnaire ready";
        info.Body = "Select this notification to open the questionnaire.";
        info.InfoFlags = 1; // NIIF_INFO
        if (ShellNotifyIcon(0, ref info)) return true;
        Dispose();
        return false;
    }

    public void Dispose()
    {
        if (_handle == 0 || _callback is null) return;
        var info = NewData();
        ShellNotifyIcon(2, ref info);
        RemoveWindowSubclass(_handle, _callback, IconId);
        _callback = null;
        _handle = 0;
    }

    private NotificationData NewData() => new()
    {
        Size = (uint)Marshal.SizeOf<NotificationData>(),
        Window = _handle,
        Id = IconId,
        Tip = "",
        Title = "",
        Body = ""
    };

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotificationData
    {
        public uint Size;
        public nint Window;
        public uint Id, Flags, Callback;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Body;
        public uint Timeout;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Title;
        public uint InfoFlags;
        public Guid Guid;
        public nint BalloonIcon;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate nint SubclassProc(nint window, uint message, nuint wParam, nint lParam, nuint id, nuint data);

    [DllImport("shell32.dll", EntryPoint = "Shell_NotifyIconW")]
    private static extern bool ShellNotifyIcon(uint action, ref NotificationData info);
    [DllImport("user32.dll", EntryPoint = "LoadIconW")]
    private static extern nint LoadIcon(nint instance, nint name);
    [DllImport("comctl32.dll")]
    private static extern bool SetWindowSubclass(nint window, SubclassProc callback, nuint id, nuint data);
    [DllImport("comctl32.dll")]
    private static extern bool RemoveWindowSubclass(nint window, SubclassProc callback, nuint id);
    [DllImport("comctl32.dll")]
    private static extern nint DefSubclassProc(nint window, uint message, nuint wParam, nint lParam);
}
