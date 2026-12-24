using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Studio.Models;
using OpenStudyKit.Collectors;

namespace Studio.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    private readonly ProjectStore _store = new();

    public MainViewModel()
    {
        WindowEventOptions = BuildWindowOptions("Events");
        WindowContextOptions = BuildWindowOptions("Context");
        foreach (var option in AllWindowOptions)
            option.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(CollectionOptionViewModel.IsEnabled))
                    OnPropertyChanged(nameof(WindowOptionsPreview));
            };
        MouseEventOptions = BuildMouseOptions("Events");
        MousePositionOptions = BuildMouseOptions("Position");
        MouseApplicationOptions = BuildMouseOptions("Application context");
        MouseWindowOptions = BuildMouseOptions("Window context");
        foreach (var option in AllMouseOptions)
            option.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(CollectionOptionViewModel.IsEnabled))
                    OnPropertyChanged(nameof(MouseOptionsPreview));
            };
        WeeklyDays =
        [
            new(DayOfWeek.Monday, "Monday"), new(DayOfWeek.Tuesday, "Tuesday"),
            new(DayOfWeek.Wednesday, "Wednesday"), new(DayOfWeek.Thursday, "Thursday"),
            new(DayOfWeek.Friday, "Friday"), new(DayOfWeek.Saturday, "Saturday"),
            new(DayOfWeek.Sunday, "Sunday")
        ];
        foreach (var day in WeeklyDays)
            day.PropertyChanged += (_, _) => OnPropertyChanged(nameof(TimingSummary));

        try
        {
            foreach (var project in _store.Load()) Projects.Add(project);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not load projects: {ex.Message}";
        }
    }

    public ObservableCollection<ResearchProject> Projects { get; } = [];
    public IReadOnlyList<CollectionOptionViewModel> WindowEventOptions { get; }
    public IReadOnlyList<CollectionOptionViewModel> WindowContextOptions { get; }
    private IEnumerable<CollectionOptionViewModel> AllWindowOptions => WindowEventOptions.Concat(WindowContextOptions);
    public string WindowOptionsPreview => string.Join(" · ", AllWindowOptions
        .Where(option => option.IsEnabled).Select(option => option.Name));
    public IReadOnlyList<CollectionOptionViewModel> MouseEventOptions { get; }
    public IReadOnlyList<CollectionOptionViewModel> MousePositionOptions { get; }
    public IReadOnlyList<CollectionOptionViewModel> MouseApplicationOptions { get; }
    public IReadOnlyList<CollectionOptionViewModel> MouseWindowOptions { get; }
    private IEnumerable<CollectionOptionViewModel> AllMouseOptions => MouseEventOptions
        .Concat(MousePositionOptions).Concat(MouseApplicationOptions).Concat(MouseWindowOptions);
    public string MouseOptionsPreview => string.Join(" · ", AllMouseOptions
        .Where(option => option.IsEnabled).Select(option => option.Name));
    public ObservableCollection<ScheduleDay> WeeklyDays { get; }
    public bool HasNoProjects => Projects.Count == 0;
    public string[] Steps { get; } =
    [
        "Welcome", "Create research project", "Research information", "Experiment configuration",
        "Data collection", "Data storage", "Consent configuration", "OpenStudyKit Server", "Review", "Finish"
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsProjectGridVisible))]
    public partial bool IsCreating { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsProjectGridVisible))]
    [NotifyPropertyChangedFor(nameof(IsTestWorkspaceVisible))]
    public partial TestWorkspaceViewModel? TestWorkspace { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsProjectGridVisible))]
    [NotifyPropertyChangedFor(nameof(IsPlaygroundVisible))]
    public partial CollectorPlaygroundViewModel? Playground { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWelcomeStep))]
    [NotifyPropertyChangedFor(nameof(IsProjectStep))]
    [NotifyPropertyChangedFor(nameof(IsResearchStep))]
    [NotifyPropertyChangedFor(nameof(IsExperimentStep))]
    [NotifyPropertyChangedFor(nameof(IsCollectionStep))]
    [NotifyPropertyChangedFor(nameof(IsStorageStep))]
    [NotifyPropertyChangedFor(nameof(IsConsentStep))]
    [NotifyPropertyChangedFor(nameof(IsServerStep))]
    [NotifyPropertyChangedFor(nameof(IsReviewStep))]
    [NotifyPropertyChangedFor(nameof(IsFinishStep))]
    [NotifyPropertyChangedFor(nameof(StepTitle))]
    [NotifyPropertyChangedFor(nameof(StepCount))]
    [NotifyPropertyChangedFor(nameof(StepProgress))]
    [NotifyPropertyChangedFor(nameof(IsPreviousVisible))]
    [NotifyPropertyChangedFor(nameof(IsNextVisible))]
    [NotifyPropertyChangedFor(nameof(IsCreateVisible))]
    [NotifyPropertyChangedFor(nameof(TimingSummary))]
    [NotifyPropertyChangedFor(nameof(ConsentSummary))]
    [NotifyPropertyChangedFor(nameof(StorageSummary))]
    [NotifyPropertyChangedFor(nameof(ServerSummary))]
    public partial int StepIndex { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPreviousVisible))]
    [NotifyPropertyChangedFor(nameof(IsCreateVisible))]
    [NotifyPropertyChangedFor(nameof(IsCancelVisible))]
    [NotifyPropertyChangedFor(nameof(CanSaveAsDraft))]
    [NotifyPropertyChangedFor(nameof(IsReturnVisible))]
    [NotifyPropertyChangedFor(nameof(IsExportVisible))]
    public partial bool IsProjectCreated { get; set; }

    [ObservableProperty] public partial ResearchProject? CreatedProject { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditingProject))]
    [NotifyPropertyChangedFor(nameof(CanSaveAsDraft))]
    [NotifyPropertyChangedFor(nameof(IsPreviousVisible))]
    [NotifyPropertyChangedFor(nameof(SaveProjectLabel))]
    [NotifyPropertyChangedFor(nameof(ExportPackageLabel))]
    [NotifyPropertyChangedFor(nameof(ReturnLabel))]
    public partial ResearchProject? EditingProject { get; set; }

    [ObservableProperty] public partial string ProjectName { get; set; } = "";
    [ObservableProperty] public partial string ResearchTitle { get; set; } = "";
    [ObservableProperty] public partial string Researcher { get; set; } = "";
    [ObservableProperty] public partial string Contact { get; set; } = "";
    [ObservableProperty] public partial string Description { get; set; } = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TimingSummary))]
    public partial decimal DurationMinutes { get; set; } = 30;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDurationMode))]
    [NotifyPropertyChangedFor(nameof(IsWeeklyMode))]
    [NotifyPropertyChangedFor(nameof(TimingSummary))]
    public partial int TimingModeIndex { get; set; }

    // TODO (Studio): Populate these demonstration choices from shared collector metadata.
    // TODO (Participant): Start only consented collectors after permission checks when that app exists.
    [ObservableProperty] public partial bool CollectWindowActivity { get; set; }
    [ObservableProperty] public partial string IgnoredWindowApplications { get; set; } = "";
    [ObservableProperty] public partial string IgnoredWindowTitles { get; set; } = "";
    [ObservableProperty] public partial bool CollectMouseActivity { get; set; }
    [ObservableProperty] public partial string IgnoredMouseWindowTitles { get; set; } = "";
    [ObservableProperty] public partial string IgnoredMouseApplications { get; set; } = "";
    [ObservableProperty] public partial bool CollectIdleActivity { get; set; }
    [ObservableProperty] public partial bool RecordSessionLock { get; set; }
    [ObservableProperty] public partial bool RecordSystemSleep { get; set; }
    [ObservableProperty] public partial decimal? IdleThresholdSeconds { get; set; } = IdleActivityCollector.DefaultThresholdSeconds;
    [ObservableProperty] public partial bool CollectKeyboardMetadata { get; set; }
    [ObservableProperty] public partial decimal? KeyboardIntervalSeconds { get; set; } = 5;
    [ObservableProperty] public partial bool IncludeEmptyKeyboardIntervals { get; set; }
    [ObservableProperty] public partial string KeyboardSelectedKeys { get; set; } = "";
    [ObservableProperty] public partial bool KeyboardPreciseLogging { get; set; }

    private string? KeyboardKeyValidationError()
    {
        try { KeyboardMetadataCollector.ParseSelectedKeys(KeyboardSelectedKeys); }
        catch (ArgumentException error) { return error.Message; }
        return null;
    }
    [ObservableProperty] public partial bool CollectTimer { get; set; }

    // TODO (Participant): Write CSV/SQLite locally or upload events to an authenticated ingestion API.
    // TODO (Server): Store authenticated uploads in a database such as PostgreSQL; never expose DB credentials to Participant.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRemoteDestination))]
    [NotifyPropertyChangedFor(nameof(StorageSummary))]
    public partial int DataDestinationIndex { get; set; }

    [ObservableProperty] public partial string DatabaseApiUrl { get; set; } = "";
    [ObservableProperty] public partial decimal DatabasePort { get; set; } = 443;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTextConsent))]
    [NotifyPropertyChangedFor(nameof(IsPdfConsent))]
    [NotifyPropertyChangedFor(nameof(IsUrlConsent))]
    [NotifyPropertyChangedFor(nameof(ConsentSummary))]
    public partial int ConsentModeIndex { get; set; }

    [ObservableProperty] public partial string ConsentText { get; set; } = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConsentPdfFileName))]
    [NotifyPropertyChangedFor(nameof(ConsentSummary))]
    public partial string ConsentPdfSourcePath { get; set; } = "";
    [ObservableProperty] public partial string ConsentUrl { get; set; } = "";
    [ObservableProperty] public partial string DataRetention { get; set; } = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOfflineMode))]
    [NotifyPropertyChangedFor(nameof(IsExportVisible))]
    [NotifyPropertyChangedFor(nameof(ServerSummary))]
    public partial bool UseOpenStudyKitServer { get; set; }

    // TODO (Studio/Server): Publish experiment links and implement status monitoring and predefined remote commands.

    [ObservableProperty] public partial string ServerUrl { get; set; } = "";
    [ObservableProperty] public partial decimal ServerPort { get; set; } = 443;
    [ObservableProperty] public partial string ErrorMessage { get; set; } = "";
    [ObservableProperty] public partial string StatusMessage { get; set; } = "";

    public bool IsProjectGridVisible => !IsCreating && TestWorkspace is null && Playground is null;
    public bool IsTestWorkspaceVisible => TestWorkspace is not null;
    public bool IsPlaygroundVisible => Playground is not null;
    public bool IsWelcomeStep => StepIndex == 0;
    public bool IsProjectStep => StepIndex == 1;
    public bool IsResearchStep => StepIndex == 2;
    public bool IsExperimentStep => StepIndex == 3;
    public bool IsCollectionStep => StepIndex == 4;
    public bool IsStorageStep => StepIndex == 5;
    public bool IsConsentStep => StepIndex == 6;
    public bool IsServerStep => StepIndex == 7;
    public bool IsReviewStep => StepIndex == 8;
    public bool IsFinishStep => StepIndex == 9;
    public bool IsDurationMode => TimingModeIndex == 0;
    public bool IsWeeklyMode => TimingModeIndex == 1;
    public bool IsTextConsent => ConsentModeIndex == 0;
    public bool IsPdfConsent => ConsentModeIndex == 1;
    public bool IsUrlConsent => ConsentModeIndex == 2;
    public bool IsRemoteDestination => DataDestinationIndex == 2;
    public bool IsOfflineMode => !UseOpenStudyKitServer;
    public string ConsentPdfFileName => string.IsNullOrEmpty(ConsentPdfSourcePath)
        ? "No PDF selected" : Path.GetFileName(ConsentPdfSourcePath);
    public string ConsentSummary => ConsentModeIndex switch
    {
        1 => $"PDF: {ConsentPdfFileName}",
        2 => $"URL: {ConsentUrl}",
        _ => ConsentText
    };
    public string TimingSummary => IsDurationMode
        ? $"Estimated duration: {DurationMinutes:0} minutes"
        : string.Join("; ", WeeklyDays.Where(day => day.IsEnabled)
            .Select(day => day.IsAllDay ? $"{day.Name}: all day" : $"{day.Name}: {day.StartTime:hh\\:mm}–{day.EndTime:hh\\:mm}"));
    public string StorageSummary => DataDestinationIndex switch
    {
        1 => "Local SQLite database",
        2 => $"Remote database via API: {DatabaseApiUrl} (port {DatabasePort:0})",
        _ => "Local CSV files"
    };
    public string ServerSummary => UseOpenStudyKitServer
        ? $"Enabled: {ServerUrl} (port {ServerPort:0})" : "Disabled; use an offline .osk package";
    public string StepTitle => Steps[StepIndex];
    public string StepCount => $"Step {StepIndex + 1} of {Steps.Length}";
    public int StepProgress => StepIndex + 1;
    public bool IsPreviousVisible => StepIndex > (IsEditingProject ? 1 : 0) && !IsProjectCreated;
    public bool IsNextVisible => StepIndex < Steps.Length - 1;
    public bool IsCreateVisible => StepIndex == Steps.Length - 1 && !IsProjectCreated;
    public bool IsCancelVisible => !IsProjectCreated;
    public bool IsReturnVisible => IsProjectCreated;
    public bool IsExportVisible => IsProjectCreated && IsOfflineMode;
    public bool IsEditingProject => EditingProject is not null;
    public bool CanSaveAsDraft => IsCancelVisible && !IsEditingProject;
    public string SaveProjectLabel => IsEditingProject ? "Save changes" : "Create project";
    public string ExportPackageLabel => IsEditingProject ? "Regenerate signed .osk" : "Export signed .osk";
    public string ReturnLabel => IsEditingProject ? "Back to project" : "Back to projects";

    public void SetConsentPdf(string path)
    {
        if (!File.Exists(path) || !string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            ErrorMessage = "Choose a PDF file.";
            return;
        }

        ConsentPdfSourcePath = path;
        ErrorMessage = "";
    }

    [RelayCommand]
    private void StartCreating()
    {
        _savedDraft = null;
        EditingProject = null;
        ProjectName = ResearchTitle = Researcher = Contact = Description = ConsentText = ConsentPdfSourcePath = ConsentUrl = DataRetention = ErrorMessage = "";
        DatabaseApiUrl = ServerUrl = "";
        StatusMessage = "";
        RequireVerificationCode = true;
        RevisionNotes = "";
        DatabasePort = ServerPort = 443;
        DurationMinutes = 30;
        TimingModeIndex = ConsentModeIndex = DataDestinationIndex = StepIndex = 0;
        UseOpenStudyKitServer = false;
        IsProjectCreated = false;
        CreatedProject = null;
        CollectWindowActivity = CollectMouseActivity = CollectIdleActivity = CollectKeyboardMetadata = CollectTimer = false;
        LoadQuestionnaire(null);
        RecordSessionLock = RecordSystemSleep = false;
        IdleThresholdSeconds = IdleActivityCollector.DefaultThresholdSeconds;
        KeyboardIntervalSeconds = 5;
        IncludeEmptyKeyboardIntervals = false;
        KeyboardSelectedKeys = "";
        KeyboardPreciseLogging = false;
        IgnoredWindowApplications = IgnoredWindowTitles = "";
        IgnoredMouseWindowTitles = IgnoredMouseApplications = "";
        foreach (var option in AllWindowOptions)
            option.IsEnabled = WindowCollectionSchema.Options.First(definition => definition.Id == option.Id).DefaultEnabled;
        foreach (var option in AllMouseOptions)
            option.IsEnabled = MouseCollectionSchema.Options.First(definition => definition.Id == option.Id).DefaultEnabled;
        foreach (var day in WeeklyDays)
        {
            day.IsEnabled = false;
            day.IsAllDay = false;
            day.StartTime = new TimeSpan(6, 30, 0);
            day.EndTime = new TimeSpan(18, 30, 0);
        }
        IsCreating = true;
    }

    [RelayCommand]
    private void ScheduleEveryDay() => SetAllDaySchedule(workdaysOnly: false);

    [RelayCommand]
    private void ScheduleWorkdays() => SetAllDaySchedule(workdaysOnly: true);

    private void SetAllDaySchedule(bool workdaysOnly)
    {
        foreach (var day in WeeklyDays)
        {
            day.IsEnabled = !workdaysOnly || day.Day is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
            day.IsAllDay = day.IsEnabled;
        }
        ErrorMessage = "";
    }

    [RelayCommand]
    private void OpenPlayground()
    {
        Playground = new CollectorPlaygroundViewModel(() => Playground = null);
    }

    [RelayCommand]
    private void OpenProject(ResearchProject? project)
    {
        if (project is null) return;
        if (project.Draft is { } draft)
        {
            ResumeDraft(project, draft);
            return;
        }
        TestWorkspace = new TestWorkspaceViewModel(project, _store, () => TestWorkspace = null, () => EditProject(project));
    }

    [RelayCommand]
    private void CancelCreating()
    {
        ErrorMessage = "";
        StatusMessage = "";
        IsCreating = false;
        if (EditingProject is { } original)
        {
            EditingProject = null;
            OpenProject(original);
        }
    }

    [RelayCommand]
    private void ReturnToProjects()
    {
        ErrorMessage = "";
        StatusMessage = "";
        IsCreating = false;
        if (EditingProject is not null)
        {
            EditingProject = null;
            OpenProject(CreatedProject);
        }
    }

    [RelayCommand]
    private void Previous()
    {
        ErrorMessage = "";
        if (IsPreviousVisible) StepIndex--;
    }

    [RelayCommand]
    private void Next()
    {
        ErrorMessage = "";
        if (ValidateCurrentStep() && StepIndex < Steps.Length - 1) StepIndex++;
    }

    [RelayCommand]
    private void CreateProject()
    {
        if (IsProjectCreated) return;
        ErrorMessage = "";
        for (var step = 1; step <= 7; step++)
        {
            var error = GetStepError(step);
            if (error.Length == 0) continue;
            StepIndex = step;
            ErrorMessage = error;
            return;
        }
        string? copiedPdf = null;
        var original = EditingProject;
        try
        {
            var projectId = original?.Id ?? _savedDraft?.Id ?? Guid.NewGuid();
            var consentPdf = "";
            if (IsPdfConsent)
            {
                // Keep the saved project's PDF intact until its replacement has been saved.
                consentPdf = original?.ConsentPdfPath == ConsentPdfSourcePath ? ConsentPdfSourcePath
                    : copiedPdf = _store.ImportConsentPdf(ConsentPdfSourcePath, original is null ? projectId : Guid.NewGuid());
            }

            var project = new ResearchProject
            {
                Id = projectId,
                Name = ProjectName.Trim(), Title = ResearchTitle.Trim(), Researcher = Researcher.Trim(),
                Contact = Contact.Trim(), Description = Description?.Trim() ?? "",
                TimingMode = IsWeeklyMode ? "Weekly" : "Duration",
                DurationMinutes = IsDurationMode ? (int)DurationMinutes : 0,
                WeeklySessions = IsWeeklyMode ? WeeklyDays.Where(day => day.IsEnabled)
                    .Select(day => new WeeklySession
                    {
                         Day = day.Day,
                         StartTime = day.IsAllDay ? TimeSpan.Zero : day.StartTime!.Value,
                         EndTime = day.IsAllDay ? TimeSpan.FromDays(1) : day.EndTime!.Value
                    }).ToList() : [],
                CollectWindowActivity = CollectWindowActivity, CollectMouseActivity = CollectMouseActivity,
                WindowOptions = BuildWindowConfiguration(),
                MouseOptions = BuildMouseConfiguration(),
                CollectIdleActivity = CollectIdleActivity, CollectKeyboardMetadata = CollectKeyboardMetadata,
                KeyboardIntervalSeconds = CollectKeyboardMetadata ? (int)KeyboardIntervalSeconds!.Value : 5,
                IncludeEmptyKeyboardIntervals = CollectKeyboardMetadata && IncludeEmptyKeyboardIntervals,
                KeyboardSelectedKeys = CollectKeyboardMetadata ? KeyboardMetadataCollector.ParseSelectedKeys(KeyboardSelectedKeys) : [],
                KeyboardPreciseLogging = CollectKeyboardMetadata && KeyboardPreciseLogging,
                RecordSessionLock = CollectIdleActivity && RecordSessionLock,
                RecordSystemSleep = CollectIdleActivity && RecordSystemSleep,
                IdleThresholdSeconds = CollectIdleActivity
                    ? (int)IdleThresholdSeconds!.Value : IdleActivityCollector.DefaultThresholdSeconds,
                CollectTimer = CollectTimer,
                Questionnaire = BuildQuestionnaire(),
                DataDestination = DataDestinationIndex switch { 1 => "Sqlite", 2 => "Remote", _ => "Csv" },
                DatabaseApiUrl = IsRemoteDestination ? DatabaseApiUrl.Trim() : "",
                DatabasePort = IsRemoteDestination ? (int)DatabasePort : 0,
                ConsentMode = ConsentModeIndex switch { 1 => "Pdf", 2 => "Url", _ => "Text" },
                ConsentText = IsTextConsent ? ConsentText.Trim() : "",
                ConsentPdfPath = consentPdf,
                ConsentUrl = IsUrlConsent ? ConsentUrl.Trim() : "",
                DataRetention = DataRetention?.Trim() ?? "",
                UseOpenStudyKitServer = UseOpenStudyKitServer,
                ServerUrl = UseOpenStudyKitServer ? ServerUrl.Trim() : "",
                ServerPort = UseOpenStudyKitServer ? (int)ServerPort : 0,
                CreatedAt = original?.CreatedAt ?? _savedDraft?.CreatedAt ?? DateTimeOffset.UtcNow,
                SpecificationRevision = original?.SpecificationRevision
            };

            if (original is not null && JsonNode.DeepEquals(JsonSerializer.SerializeToNode(original), JsonSerializer.SerializeToNode(project)))
            {
                CreatedProject = original;
                IsProjectCreated = true;
                StatusMessage = "No specification changes were made.";
                return;
            }
            if (original is not null)
                project.SpecificationRevision = Guid.NewGuid();

            SaveProjectEntry(project);
            copiedPdf = null;
            if (_savedDraft?.Draft?.ConsentPdfSourcePath is { Length: > 0 } draftPdf)
                TryDeleteConsentCopy(draftPdf);
            _savedDraft = null;
            CreatedProject = project;
            IsProjectCreated = true;
            if (original is not null && !project.UseOpenStudyKitServer)
                StatusMessage = "Changes saved. Export a new signed .osk package before distributing this version.";
        }
        catch (Exception ex)
        {
            if (copiedPdf is not null)
            {
                try { File.Delete(copiedPdf); }
                catch (Exception cleanupError) when (cleanupError is IOException or UnauthorizedAccessException) { }
            }
            ErrorMessage = $"Could not save project: {ex.Message}";
        }
    }

    [ObservableProperty] public partial bool RequireVerificationCode { get; set; } = true;
    [ObservableProperty] public partial string RevisionNotes { get; set; } = "";

    public void ExportDraftPackage(string path)
    {
        if (CreatedProject is null || CreatedProject.UseOpenStudyKitServer)
            return;

        try
        {
            var export = _store.ExportPackage(CreatedProject, path, RequireVerificationCode, RevisionNotes);
            ErrorMessage = "";
            StatusMessage = $"Signed study revision {export.RevisionNumber} exported." +
                (export.VerificationCode is { } code ? $" Share this four-digit code separately: {code}." : "") +
                $"\nFor updates from older unversioned packages, share this signing fingerprint through your established contact channel:\n{export.SignerFingerprint}";
        }
        catch (Exception ex)
        {
            StatusMessage = "";
            ErrorMessage = $"Could not export package: {ex.Message}";
        }
    }

    private bool ValidateCurrentStep()
    {
        ErrorMessage = GetStepError(StepIndex);
        return ErrorMessage.Length == 0;
    }

    private string GetStepError(int step) => step switch
        {
            1 when string.IsNullOrWhiteSpace(ProjectName) => "Enter a project name.",
            2 when string.IsNullOrWhiteSpace(ResearchTitle) || string.IsNullOrWhiteSpace(Researcher) || string.IsNullOrWhiteSpace(Contact)
                => "Enter a research title, researcher, and contact details.",
            3 when IsDurationMode && DurationMinutes < 1 => "Estimated duration must be at least one minute.",
            3 when IsWeeklyMode && !WeeklyDays.Any(day => day.IsEnabled) => "Select at least one day or use an all-day preset.",
            3 when IsWeeklyMode && WeeklyDays.Any(day => day.IsEnabled && !day.IsAllDay &&
                (!day.StartTime.HasValue || !day.EndTime.HasValue || day.EndTime <= day.StartTime))
                => "Each selected day needs an end time later than its start time.",
            4 when CollectKeyboardMetadata && KeyboardKeyValidationError() is { } keyError => keyError,
            4 when CollectKeyboardMetadata && (KeyboardIntervalSeconds is not (>= 1 and <= 60) ||
                decimal.Truncate(KeyboardIntervalSeconds.Value) != KeyboardIntervalSeconds.Value)
                => "Enter a whole keyboard interval from 1 to 60 seconds.",
            4 when CollectIdleActivity && (IdleThresholdSeconds is not (>= 1 and <= 3600) ||
                decimal.Truncate(IdleThresholdSeconds.Value) != IdleThresholdSeconds.Value)
                => "Enter a whole idle threshold from 1 to 3600 seconds.",
            4 when CollectMouseActivity && !BuildMouseConfiguration().HasEventType
                => "Select at least one mouse event type.",
            4 when CollectWindowActivity && !BuildWindowConfiguration().HasEventType
                => "Select at least one window event type.",
            4 => QuestionnaireValidationError(),
            5 when IsRemoteDestination && !IsValidEndpoint(DatabaseApiUrl, DatabasePort)
                => "Enter a valid HTTPS database API URL and port (1-65535).",
            6 when IsTextConsent && string.IsNullOrWhiteSpace(ConsentText) => "Enter consent text.",
            6 when IsPdfConsent && !File.Exists(ConsentPdfSourcePath) => "Choose a PDF file.",
            6 when IsUrlConsent && (!Uri.TryCreate(ConsentUrl?.Trim(), UriKind.Absolute, out var url) ||
                (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp))
                => "Enter a valid HTTP or HTTPS URL.",
            7 when UseOpenStudyKitServer && !IsValidEndpoint(ServerUrl, ServerPort)
                => "Enter a valid HTTPS OpenStudyKit Server URL and port (1-65535).",
            _ => ""
        };

    private static bool IsValidEndpoint(string? url, decimal port) =>
        port is >= 1 and <= 65535 && port == decimal.Truncate(port) &&
        Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var parsed) &&
        parsed.Scheme == Uri.UriSchemeHttps && parsed.UserInfo.Length == 0 &&
        parsed.Query.Length == 0 && parsed.Fragment.Length == 0 &&
        (parsed.IsDefaultPort || parsed.Port == (int)port);

    private static IReadOnlyList<CollectionOptionViewModel> BuildMouseOptions(string category) =>
        MouseCollectionSchema.Options.Where(option => option.Category == category)
            .Select(option => new CollectionOptionViewModel(option)).ToArray();

    private static IReadOnlyList<CollectionOptionViewModel> BuildWindowOptions(string category) =>
        WindowCollectionSchema.Options.Where(option => option.Category == category)
            .Select(option => new CollectionOptionViewModel(option)).ToArray();

    private WindowCollectionOptions BuildWindowConfiguration()
    {
        bool Enabled(string id) => AllWindowOptions.First(option => option.Id == id).IsEnabled;
        return new WindowCollectionOptions
        {
            Focus = Enabled("focus"), Open = Enabled("open"), Close = Enabled("close"),
            Minimize = Enabled("minimize"), Restore = Enabled("restore"),
            Maximize = Enabled("maximize"), FullScreen = Enabled("fullScreen"),
            ApplicationName = Enabled("applicationName"), ProcessId = Enabled("processId"),
            WindowTitle = Enabled("windowTitle"),
            IgnoredApplicationNames = SplitFilterLines(IgnoredWindowApplications),
            IgnoredWindowTitleContains = SplitFilterLines(IgnoredWindowTitles)
        };
    }

    private static List<string> SplitFilterLines(string? input) =>
        (input ?? "").Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    private MouseCollectionOptions BuildMouseConfiguration()
    {
        bool Enabled(string id) => AllMouseOptions.First(option => option.Id == id).IsEnabled;
        return new MouseCollectionOptions
        {
            Clicks = Enabled("clicks"), DoubleClicks = Enabled("doubleClicks"),
            Scroll = Enabled("scroll"), Movement = Enabled("movement"),
            Coordinates = Enabled("coordinates"), ApplicationName = Enabled("applicationName"),
            WindowTitle = Enabled("windowTitle"),
            IgnoredApplicationNames = SplitFilterLines(IgnoredMouseApplications),
            IgnoredWindowTitleContains = SplitFilterLines(IgnoredMouseWindowTitles)
        };
    }
}
