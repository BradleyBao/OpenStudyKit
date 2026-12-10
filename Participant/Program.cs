using System.Diagnostics;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Platform;

namespace Participant;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--worker")
            return AppBuilder.Configure<ParticipantApp>().UsePlatformDetect().StartWithClassicDesktopLifetime([]);

        for (int attempt = 0; attempt < 4; attempt++)
        {
            var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Cannot locate Participant.");
            var launch = new ProcessStartInfo(executable);
            if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                launch.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
            launch.ArgumentList.Add("--worker");
            using var worker = Process.Start(launch) ?? throw new InvalidOperationException("Cannot start Participant.");
            worker.WaitForExit();
            if (worker.ExitCode == 0 || attempt == 3) return worker.ExitCode;
            Thread.Sleep(TimeSpan.FromSeconds(1 << attempt));
        }
        return 1;
    }
}

internal sealed class ParticipantApp : Application
{
    private TrayIcon? _tray;

    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new StudyWindow();
            desktop.MainWindow = window;
            using var icon = AssetLoader.Open(new Uri("avares://Participant/Assets/study.ico"));
            var menu = new NativeMenu();
            var show = new NativeMenuItem("Open Participant");
            show.Click += (_, _) => { window.Show(); window.Activate(); };
            var quit = new NativeMenuItem("Quit Participant");
            quit.Click += (_, _) => desktop.Shutdown();
            menu.Items.Add(show);
            menu.Items.Add(quit);
            _tray = new TrayIcon { Icon = new WindowIcon(icon), ToolTipText = "OpenStudyKit Participant", Menu = menu };
            TrayIcon.SetIcons(this, new TrayIcons { _tray });
            window.Closing += (_, e) =>
            {
                if (e.IsProgrammatic || !OperatingSystem.IsWindows() && !OperatingSystem.IsMacOS()) return;
                e.Cancel = true;
                window.Hide();
            };
            desktop.Exit += (_, _) => _tray.Dispose();
        }
        base.OnFrameworkInitializationCompleted();
    }
}

