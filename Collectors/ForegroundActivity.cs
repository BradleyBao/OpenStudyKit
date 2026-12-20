using System.ComponentModel;
using System.Diagnostics;

namespace OpenStudyKit.Collectors;

public static class ForegroundActivity
{
    public static bool IsUsingApplication(string expected)
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsMacOS()) return false;
        if (IdleActivityCollector.ReadIdleSeconds() is not (< 60))
            return false;
        if (OperatingSystem.IsMacOS())
            return MacWindowMonitor.IsForegroundApplication(expected);

        var window = NativeMethods.GetForegroundWindow();
        if (window == IntPtr.Zero || NativeMethods.GetWindowThreadProcessId(window, out var pid) == 0)
            return false;

        try
        {
            using var process = Process.GetProcessById((int)pid);
            if (expected.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                expected = expected[..^4];
            return string.Equals(expected, process.ProcessName, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return false;
        }
    }
}
