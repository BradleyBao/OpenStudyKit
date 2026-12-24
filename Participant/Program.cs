using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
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
        var launchedAtSignIn = args is [StartupRegistration.Argument];
        var refreshStartup = OperatingSystem.IsMacOS() || args is [StartupRegistration.RefreshArgument];
        if (launchedAtSignIn && !preferences.HasAccepted)
            return 0;

        var accountKey = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(preferences.DirectoryPath)));
        using var instance = new Mutex(initiallyOwned: true, $"OpenStudyKit.Participant.{accountKey}", out var isFirstInstance);
        if (!isFirstInstance) return 0;
        try
        {
            if (!launchedAtSignIn && refreshStartup && preferences.HasAccepted)
            {
                try { StartupRegistration.SetEnabled(true); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                {
                    Trace.TraceWarning("Could not refresh Participant's launch-at-sign-in registration: {0}", error.Message);
                }
            }

            return AppBuilder.Configure(() => new ParticipantApp(preferences))
                .UsePlatformDetect().StartWithClassicDesktopLifetime([]);
        }
        finally { instance.ReleaseMutex(); }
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
                if (window is not null)
                    await window.ShutdownAsync();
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
            desktop.ShutdownRequested += (_, _) => window.RequestShutdown();
            desktop.Exit += (_, _) =>
            {
                window.RequestShutdown();
                window.WaitForCollectionAsync().GetAwaiter().GetResult();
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
        var pause = new NativeMenuItem("Pause study") { IsEnabled = window.CanPauseStudy };
        pause.Click += (_, _) => window.RequestStudyPause();
        var quit = new NativeMenuItem("Quit Participant");
        quit.Click += (_, _) => quitApp();
        menu.Items.Add(show);
        menu.Items.Add(pause);
        menu.Items.Add(quit);
        _tray = new TrayIcon { Icon = window.Icon, ToolTipText = "OpenStudyKit Participant", Menu = menu };
        window.StudyStateChanged += () =>
        {
            pause.IsEnabled = window.CanPauseStudy;
            _tray.ToolTipText = window.IsRecording
                ? "OpenStudyKit Participant — recording study activity"
                : "OpenStudyKit Participant";
        };
        TrayIcon.SetIcons(this, new TrayIcons { _tray });
    }
}

