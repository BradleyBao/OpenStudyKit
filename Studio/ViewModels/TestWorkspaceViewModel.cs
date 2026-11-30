using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Studio.Models;

namespace Studio.ViewModels;

public partial class TestWorkspaceViewModel : ViewModelBase
{
    private readonly Action _close;

    public TestWorkspaceViewModel(ResearchProject project, Action close)
    {
        Project = project;
        _close = close;
    }

    public ResearchProject Project { get; }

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
        if (project.CollectIdleActivity) collectors.Add("Idle activity");
        if (project.CollectKeyboardMetadata) collectors.Add("Keyboard metadata");
        if (project.CollectTimer) collectors.Add("Experiment timer");
        return collectors;
    }
}
