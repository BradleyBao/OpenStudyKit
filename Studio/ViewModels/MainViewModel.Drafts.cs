using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using CommunityToolkit.Mvvm.Input;
using OpenStudyKit.Collectors;
using Studio.Models;

namespace Studio.ViewModels;

public partial class MainViewModel
{
    private ResearchProject? _savedDraft;

    [RelayCommand]
    private void SaveAsDraft()
    {
        if (!IsCreating || !CanSaveAsDraft) return;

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
                Questionnaire = BuildQuestionnaire(),
                UseOpenStudyKitServer = UseOpenStudyKitServer,
                WindowOptions = AllWindowOptions.ToDictionary(option => option.Id, option => option.IsEnabled),
                MouseOptions = AllMouseOptions.ToDictionary(option => option.Id, option => option.IsEnabled),
                WeeklyDays = WeeklyDays.Select(day => new DraftScheduleDay(day.Day, day.IsEnabled,
                    day.StartTime, day.EndTime, day.IsAllDay)).ToArray()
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
        LoadProjectFields(draft);
    }

    private void EditProject(ResearchProject project)
    {
        var previousExport = TestWorkspace?.LatestPackageExport;
        StartCreating();
        if (previousExport is not null)
            RequireVerificationCode = previousExport.VerificationCode is not null;
        EditingProject = project;
        TestWorkspace = null;

        var window = project.WindowOptions ?? WindowCollectionSchema.Defaults;
        var mouse = project.MouseOptions ?? MouseCollectionSchema.Defaults;
        LoadProjectFields(new ResearchDraft
        {
            StepIndex = 1,
            ProjectName = project.Name,
            ResearchTitle = project.Title,
            Researcher = project.Researcher,
            Contact = project.Contact,
            Description = project.Description,
            DurationMinutes = project.TimingMode == "Weekly" ? 30 : project.DurationMinutes,
            TimingModeIndex = project.TimingMode == "Weekly" ? 1 : 0,
            WeeklyDays = (project.WeeklySessions ?? []).Select(slot =>
                slot.StartTime == TimeSpan.Zero && slot.EndTime == TimeSpan.FromDays(1)
                    ? new DraftScheduleDay(slot.Day, true, null, null, IsAllDay: true)
                    : new DraftScheduleDay(slot.Day, true, slot.StartTime, slot.EndTime)).ToArray(),
            CollectWindowActivity = project.CollectWindowActivity,
            WindowOptions = SavedOptions(window),
            IgnoredWindowApplications = string.Join("\n", window.IgnoredApplicationNames ?? []),
            IgnoredWindowTitles = string.Join("\n", window.IgnoredWindowTitleContains ?? []),
            CollectMouseActivity = project.CollectMouseActivity,
            MouseOptions = SavedOptions(mouse),
            IgnoredMouseApplications = string.Join("\n", mouse.IgnoredApplicationNames ?? []),
            IgnoredMouseWindowTitles = string.Join("\n", mouse.IgnoredWindowTitleContains ?? []),
            CollectIdleActivity = project.CollectIdleActivity,
            IdleThresholdSeconds = project.IdleThresholdSeconds,
            RecordSessionLock = project.RecordSessionLock,
            RecordSystemSleep = project.RecordSystemSleep,
            CollectKeyboardMetadata = project.CollectKeyboardMetadata,
            KeyboardIntervalSeconds = project.KeyboardIntervalSeconds,
            KeyboardSelectedKeys = string.Join(", ", project.KeyboardSelectedKeys ?? []),
            IncludeEmptyKeyboardIntervals = project.IncludeEmptyKeyboardIntervals,
            KeyboardPreciseLogging = project.KeyboardPreciseLogging,
            CollectTimer = project.CollectTimer,
            Questionnaire = project.Questionnaire,
            DataDestinationIndex = project.DataDestination switch { "Sqlite" => 1, "Remote" => 2, _ => 0 },
            DatabaseApiUrl = project.DatabaseApiUrl,
            DatabasePort = project.DatabasePort == 0 ? 443 : project.DatabasePort,
            ConsentModeIndex = project.ConsentMode switch { "Pdf" => 1, "Url" => 2, _ => 0 },
            ConsentText = project.ConsentText,
            ConsentPdfSourcePath = project.ConsentPdfPath,
            ConsentUrl = project.ConsentUrl,
            DataRetention = project.DataRetention,
            UseOpenStudyKitServer = project.UseOpenStudyKitServer,
            ServerUrl = project.ServerUrl,
            ServerPort = project.ServerPort == 0 ? 443 : project.ServerPort
        });
    }

    private static Dictionary<string, bool> SavedOptions<T>(T options) =>
        JsonSerializer.SerializeToElement(options, JsonSerializerOptions.Web).EnumerateObject()
            .Where(property => property.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
            .ToDictionary(property => property.Name, property => property.Value.GetBoolean());

    private void LoadProjectFields(ResearchDraft draft)
    {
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
        LoadQuestionnaire(draft.Questionnaire);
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
            day.IsAllDay = saved.IsAllDay;
            if (!saved.IsAllDay || saved.StartTime.HasValue) day.StartTime = saved.StartTime;
            if (!saved.IsAllDay || saved.EndTime.HasValue) day.EndTime = saved.EndTime;
        }
    }

    private void SaveProjectEntry(ResearchProject project)
    {
        var entries = Projects.Where(entry => entry.Id != project.Id).Prepend(project).ToArray();
        _store.Save(entries);
        var existing = Projects.FirstOrDefault(entry => entry.Id == project.Id);
        if (existing is not null) Projects.Remove(existing);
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
