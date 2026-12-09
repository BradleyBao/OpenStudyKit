using System;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Studio.Models;

namespace Studio.ViewModels;

public partial class MainViewModel
{
    private ResearchProject? _savedDraft;

    [RelayCommand]
    private void SaveAsDraft()
    {
        if (!IsCreating || IsProjectCreated) return;

        string? copiedPdf = null;
        try
        {
            var previousPdf = _savedDraft?.Draft?.ConsentPdfSourcePath;
            var pdfPath = ConsentPdfSourcePath ?? "";
            if (pdfPath.Length > 0 && pdfPath != previousPdf && File.Exists(pdfPath))
                pdfPath = copiedPdf = _store.ImportConsentPdf(pdfPath, Guid.NewGuid(), isDraft: true);

            var draft = new ResearchDraft
            {
                ProjectName = ProjectName ?? "",
                ResearchTitle = ResearchTitle ?? "",
                Researcher = Researcher ?? "",
                Contact = Contact ?? "",
                Description = Description ?? "",
                IgnoredWindowApplications = IgnoredWindowApplications ?? "",
                IgnoredWindowTitles = IgnoredWindowTitles ?? "",
                IgnoredMouseWindowTitles = IgnoredMouseWindowTitles ?? "",
                IgnoredMouseApplications = IgnoredMouseApplications ?? "",
                KeyboardSelectedKeys = KeyboardSelectedKeys ?? "",
                DatabaseApiUrl = DatabaseApiUrl ?? "",
                ConsentText = ConsentText ?? "",
                ConsentPdfSourcePath = pdfPath,
                ConsentUrl = ConsentUrl ?? "",
                DataRetention = DataRetention ?? "",
                ServerUrl = ServerUrl ?? "",
                DurationMinutes = DurationMinutes,
                DatabasePort = DatabasePort,
                ServerPort = ServerPort,
                IdleThresholdSeconds = IdleThresholdSeconds,
                KeyboardIntervalSeconds = KeyboardIntervalSeconds,
                StepIndex = StepIndex,
                TimingModeIndex = TimingModeIndex,
                DataDestinationIndex = DataDestinationIndex,
                ConsentModeIndex = ConsentModeIndex,
                CollectWindowActivity = CollectWindowActivity,
                CollectMouseActivity = CollectMouseActivity,
                CollectIdleActivity = CollectIdleActivity,
                RecordSessionLock = RecordSessionLock,
                RecordSystemSleep = RecordSystemSleep,
                CollectKeyboardMetadata = CollectKeyboardMetadata,
                IncludeEmptyKeyboardIntervals = IncludeEmptyKeyboardIntervals,
                KeyboardPreciseLogging = KeyboardPreciseLogging,
                CollectTimer = CollectTimer,
                UseOpenStudyKitServer = UseOpenStudyKitServer,
                WindowOptions = AllWindowOptions.ToDictionary(option => option.Id, option => option.IsEnabled),
                MouseOptions = AllMouseOptions.ToDictionary(option => option.Id, option => option.IsEnabled),
                WeeklyDays = WeeklyDays.Select(day => new DraftScheduleDay(day.Day, day.IsEnabled, day.StartTime, day.EndTime)).ToArray()
            };
            SaveProjectEntry(new ResearchProject
            {
                Id = _savedDraft?.Id ?? Guid.NewGuid(),
                Name = string.IsNullOrWhiteSpace(ProjectName) ? "Untitled research draft" : ProjectName.Trim(),
                Title = ResearchTitle ?? "",
                Researcher = Researcher ?? "",
                CreatedAt = _savedDraft?.CreatedAt ?? DateTimeOffset.UtcNow,
                Draft = draft
            });
            if (previousPdf is { Length: > 0 } && previousPdf != pdfPath)
                TryDeleteConsentCopy(previousPdf);
            ConsentPdfSourcePath = pdfPath;
            IsCreating = false;
            ErrorMessage = "";
        }
        catch (Exception error)
        {
            if (copiedPdf is not null) TryDeleteConsentCopy(copiedPdf);
            ErrorMessage = $"Could not save draft: {error.Message}";
        }
    }

    private void ResumeDraft(ResearchProject project, ResearchDraft draft)
    {
        StartCreating();
        _savedDraft = project;
        ProjectName = draft.ProjectName;
        ResearchTitle = draft.ResearchTitle;
        Researcher = draft.Researcher;
        Contact = draft.Contact;
        Description = draft.Description;
        IgnoredWindowApplications = draft.IgnoredWindowApplications;
        IgnoredWindowTitles = draft.IgnoredWindowTitles;
        IgnoredMouseWindowTitles = draft.IgnoredMouseWindowTitles;
        IgnoredMouseApplications = draft.IgnoredMouseApplications;
        KeyboardSelectedKeys = draft.KeyboardSelectedKeys;
        DatabaseApiUrl = draft.DatabaseApiUrl;
        ConsentText = draft.ConsentText;
        ConsentPdfSourcePath = draft.ConsentPdfSourcePath;
        ConsentUrl = draft.ConsentUrl;
        DataRetention = draft.DataRetention;
        ServerUrl = draft.ServerUrl;
        DurationMinutes = draft.DurationMinutes;
        DatabasePort = draft.DatabasePort;
        ServerPort = draft.ServerPort;
        IdleThresholdSeconds = draft.IdleThresholdSeconds;
        KeyboardIntervalSeconds = draft.KeyboardIntervalSeconds;
        StepIndex = Math.Clamp(draft.StepIndex, 0, Steps.Length - 1);
        TimingModeIndex = draft.TimingModeIndex;
        DataDestinationIndex = draft.DataDestinationIndex;
        ConsentModeIndex = draft.ConsentModeIndex;
        CollectWindowActivity = draft.CollectWindowActivity;
        CollectMouseActivity = draft.CollectMouseActivity;
        CollectIdleActivity = draft.CollectIdleActivity;
        RecordSessionLock = draft.RecordSessionLock;
        RecordSystemSleep = draft.RecordSystemSleep;
        CollectKeyboardMetadata = draft.CollectKeyboardMetadata;
        IncludeEmptyKeyboardIntervals = draft.IncludeEmptyKeyboardIntervals;
        KeyboardPreciseLogging = draft.KeyboardPreciseLogging;
        CollectTimer = draft.CollectTimer;
        UseOpenStudyKitServer = draft.UseOpenStudyKitServer;
        foreach (var option in AllWindowOptions)
            if (draft.WindowOptions.TryGetValue(option.Id, out var enabled)) option.IsEnabled = enabled;
        foreach (var option in AllMouseOptions)
            if (draft.MouseOptions.TryGetValue(option.Id, out var enabled)) option.IsEnabled = enabled;
        foreach (var day in WeeklyDays)
        {
            var saved = draft.WeeklyDays.FirstOrDefault(item => item.Day == day.Day);
            if (saved is null) continue;
            day.IsEnabled = saved.IsEnabled;
            day.StartTime = saved.StartTime;
            day.EndTime = saved.EndTime;
        }
    }

    private void SaveProjectEntry(ResearchProject project)
    {
        var entries = Projects.Prepend(project).Where(entry => ReferenceEquals(entry, project) || entry.Id != project.Id).ToArray();
        _store.Save(entries);
        if (_savedDraft is not null) Projects.Remove(_savedDraft);
        Projects.Insert(0, project);
        OnPropertyChanged(nameof(HasNoProjects));
    }

    private void TryDeleteConsentCopy(string path)
    {
        try { _store.DeleteDraftConsentCopy(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
