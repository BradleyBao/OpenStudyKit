using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Studio.Models;
using OpenStudyKit.Collectors;

namespace Studio.ViewModels;

public partial class TestWorkspaceViewModel : ViewModelBase
{
    private readonly Action _close;

    public TestWorkspaceViewModel(ResearchProject project, Action close)
    {
        Project = project;
        _close = close;
        CollectorItems = BuildCollectorItems(project);
    }

    public ResearchProject Project { get; }
    public IReadOnlyList<CollectorOverviewItem> CollectorItems { get; }
    public bool HasCollectors => CollectorItems.Count > 0;

    [ObservableProperty] public partial int SelectedTabIndex { get; set; }
    [ObservableProperty] public partial string TestMessage { get; set; } = "";

    public bool IsServerEnabled => Project.UseOpenStudyKitServer;
    public string TimingDetail => Project.TimingMode == "Weekly"
        ? string.Join("; ", (Project.WeeklySessions ?? []).Select(session =>
            $"{session.Day} {session.StartTime:hh\\:mm} - {session.EndTime:hh\\:mm}"))
        : $"{Project.DurationMinutes} minutes";
    public string StorageDetail => Project.DataDestination == "Remote"
        ? $"Remote API: {Project.DatabaseApiUrl} (port {Project.DatabasePort})"
        : Project.StorageLabel;
    public string ServerDetail => Project.UseOpenStudyKitServer
        ? $"{Project.ServerUrl} (port {Project.ServerPort})" : "Offline package";
    public string ConsentDetail => Project.ConsentMode switch
    {
        "Pdf" => $"PDF: {Path.GetFileName(Project.ConsentPdfPath)}",
        "Url" => $"URL: {Project.ConsentUrl}",
        _ => "Text document"
    };
    public string ConsentPreview => Project.ConsentMode == "Text"
        ? Project.ConsentText : ConsentDetail;
    public string CollectorSummary => SelectedCollectors(Project) is { Count: > 0 } collectors
            ? string.Join(", ", collectors) : "No collectors selected";
    public string MouseOptionsSummary => !Project.CollectMouseActivity ? "" : string.Join(" · ", new[]
    {
        (Project.MouseOptions.Clicks, "Click"), (Project.MouseOptions.DoubleClicks, "Double-click"),
        (Project.MouseOptions.Scroll, "Scroll"), (Project.MouseOptions.Movement, "Movement"),
        (Project.MouseOptions.Coordinates, "Coordinates"), (Project.MouseOptions.ApplicationName, "Foreground application name"),
        (Project.MouseOptions.WindowTitle, "Window title")
    }.Where(option => option.Item1).Select(option => option.Item2));

    private static IReadOnlyList<CollectorOverviewItem> BuildCollectorItems(ResearchProject project)
    {
        var items = new List<CollectorOverviewItem>();
        if (project.CollectWindowActivity)
        {
            var options = project.WindowOptions ?? WindowCollectionSchema.Defaults;
            bool Enabled(string id) => id switch
            {
                "focus" => options.Focus, "open" => options.Open, "close" => options.Close,
                "minimize" => options.Minimize, "restore" => options.Restore,
                "applicationName" => options.ApplicationName, "processId" => options.ProcessId,
                "windowTitle" => options.WindowTitle, _ => false
            };
            var subitems = new List<CollectorOverviewOption>
            {
                new("Timing", "Event timestamp", "Always included", "Low to medium")
            };
            subitems.AddRange(WindowCollectionSchema.Options.Select(option =>
                new CollectorOverviewOption(option.Category, option.Name,
                    Enabled(option.Id) ? "On" : "Off", option.PrivacyRisk)));
            subitems.AddRange((options.IgnoredApplicationNames ?? []).Select(name =>
                new CollectorOverviewOption("Filter", $"Ignore window owner application name: {name}", "Active", "N/A")));
            subitems.AddRange((options.IgnoredWindowTitleContains ?? []).Select(title =>
                new CollectorOverviewOption("Filter", $"Ignore title containing: {title}", "Active", "N/A")));
            items.Add(new("Window activity", "Foreground and window lifecycle events", "Windows implementation", subitems));
        }

        if (project.CollectMouseActivity)
        {
            var options = project.MouseOptions ?? MouseCollectionSchema.Defaults;
            bool Enabled(string id) => id switch
            {
                "clicks" => options.Clicks,
                "doubleClicks" => options.DoubleClicks,
                "scroll" => options.Scroll,
                "movement" => options.Movement,
                "coordinates" => options.Coordinates,
                "applicationName" => options.ApplicationName,
                "windowTitle" => options.WindowTitle,
                _ => false
            };
            var subitems = new List<CollectorOverviewOption>
            {
                new("Timing", "Event timestamp", "Always included", "Low to medium")
            };
            subitems.AddRange(MouseCollectionSchema.Options.Select(option =>
                new CollectorOverviewOption(option.Category, option.Name,
                    Enabled(option.Id) ? "On" : "Off", option.PrivacyRisk)));
            subitems.AddRange((options.IgnoredApplicationNames ?? []).Select(name =>
                new CollectorOverviewOption("Filter", $"Ignore foreground application name: {name}", "Active", "N/A")));
            subitems.AddRange((options.IgnoredWindowTitleContains ?? []).Select(title =>
                new CollectorOverviewOption("Filter", $"Ignore foreground title containing: {title}", "Active", "N/A")));
            items.Add(new("Mouse activity", "Mouse input and optional foreground context", "Windows implementation", subitems));
        }

        if (project.CollectIdleActivity)
            items.Add(new("Session Activity", "Active and idle states with optional lock and sleep events", "Windows implementation",
            [
                new("Events", "Lock and unlock", project.RecordSessionLock ? "On" : "Off", "Low to medium"),
                new("Events", "Sleep and resume", project.RecordSystemSleep ? "On" : "Off", "Low to medium"),
                new("Events", "Initial state and transitions", "On", "Low to medium"),
                new("Timing", "Idle threshold (seconds)", project.IdleThresholdSeconds.ToString(), "N/A"),
                new("Timing", "Seconds since last input", "On", "Low to medium")
            ]));

        if (project.CollectKeyboardMetadata)
            items.Add(new("Keyboard activity", "Key press counts and optional events from the current Windows desktop", "Available in Playground",
            [
                new("Timing", "Counting interval (seconds)", project.KeyboardIntervalSeconds.ToString(), "N/A"),
                new("Events", "Include empty intervals", project.IncludeEmptyKeyboardIntervals ? "On" : "Off", "Low to medium"),
                new("Events", "Key press count", "On", "Low to medium"),
                new("Events", "Selected keys", string.Join(", ", project.KeyboardSelectedKeys ?? []), "Medium"),
                new("Events", "Precise logging", project.KeyboardPreciseLogging ? "On" : "Off", "High")
            ]));

        if (project.CollectTimer)
            items.Add(new("Experiment timer", "Elapsed experiment time", "Available in Playground",
            [new("Timing", "Elapsed seconds", "On", "Low")]));

        return items;
    }

    [RelayCommand]
    private void Back() => _close();

    [RelayCommand]
    private void RunLocalTest()
    {
        // TODO: implement here - run an isolated Studio test session; never collect participant data without consent.
        TestMessage = "Local experiment testing is not implemented yet.";
    }

    [RelayCommand]
    private void CheckCollectors()
    {
        // TODO: implement here - initialize selected collectors in a safe test session and show permission/data diagnostics.
        TestMessage = "Collector checks are not implemented yet.";
    }

    [RelayCommand]
    private void CheckDataDestination()
    {
        // TODO: implement here - validate CSV/SQLite write access or test the authenticated ingestion API without participant data.
        TestMessage = "Data destination checks are not implemented yet.";
    }

    [RelayCommand]
    private void CheckServer()
    {
        // TODO: implement here - verify OpenStudyKit Server connectivity and authentication without starting an experiment.
        TestMessage = Project.UseOpenStudyKitServer
            ? "Server checks are not implemented yet."
            : "This project uses offline distribution.";
    }

    private static IReadOnlyList<string> SelectedCollectors(ResearchProject project)
    {
        var collectors = new List<string>();
        if (project.CollectWindowActivity) collectors.Add("Window activity");
        if (project.CollectMouseActivity) collectors.Add("Mouse activity");
        if (project.CollectIdleActivity) collectors.Add("Session Activity");
        if (project.CollectKeyboardMetadata) collectors.Add("Keyboard activity");
        if (project.CollectTimer) collectors.Add("Experiment timer");
        return collectors;
    }
}
