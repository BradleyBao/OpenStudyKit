using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;

namespace Participant;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var preferences = new ParticipantPreferences(ParticipantPreferences.LocalDirectory);
        if (args is [StartupRegistration.Argument] && !preferences.HasAccepted)
            return 0;

        return AppBuilder.Configure(() => new ParticipantApp(preferences))
            .UsePlatformDetect().StartWithClassicDesktopLifetime([]);
    }
}

internal sealed class ParticipantApp(ParticipantPreferences preferences) : Application
{
    private TrayIcon? _tray;

    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            StudyWindow? window = null;
            var quitting = false;
            async void Quit()
            {
                if (quitting) return;
                quitting = true;
                if (window is not null) await window.StopStudyAsync();
                desktop.Shutdown();
            }

            window = new StudyWindow(preferences, () => UpdateTray(desktop, Quit), Quit);
            desktop.MainWindow = window;
            window.Closing += (_, e) =>
            {
                if (e.IsProgrammatic || _tray is null) return;
                e.Cancel = true;
                window.Hide();
            };
            desktop.ShutdownRequested += (_, _) => window.RequestStudyStop();
            desktop.Exit += (_, _) =>
            {
                window.StopStudyAsync().GetAwaiter().GetResult();
                _tray?.Dispose();
            };
            UpdateTray(desktop, Quit);
        }
        base.OnFrameworkInitializationCompleted();
    }

    private void UpdateTray(IClassicDesktopStyleApplicationLifetime desktop, Action quitApp)
    {
        if (!preferences.HasAccepted || _tray is not null || desktop.MainWindow is not StudyWindow window) return;

        var menu = new NativeMenu();
        var show = new NativeMenuItem("Open Participant");
        show.Click += (_, _) =>
        {
            window.Show();
            window.Activate();
        };
        var stop = new NativeMenuItem("Stop study") { IsEnabled = window.HasActiveStudy };
        stop.Click += (_, _) => window.RequestStudyStop();
        var quit = new NativeMenuItem("Quit Participant");
        quit.Click += (_, _) => quitApp();
        menu.Items.Add(show);
        menu.Items.Add(stop);
        menu.Items.Add(quit);
        _tray = new TrayIcon { Icon = window.Icon, ToolTipText = "OpenStudyKit Participant", Menu = menu };
        window.StudyStateChanged += () =>
        {
            stop.IsEnabled = window.HasActiveStudy;
            _tray.ToolTipText = window.IsRecording
                ? "OpenStudyKit Participant — recording study activity"
                : "OpenStudyKit Participant";
        };
        TrayIcon.SetIcons(this, new TrayIcons { _tray });
    }
}

