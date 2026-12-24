using System;
using System.Collections.Generic;
using OpenStudyKit;

namespace Studio.Models;

public sealed class ResearchDraft
{
    public string ProjectName { get; init; } = "";
    public string ResearchTitle { get; init; } = "";
    public string Researcher { get; init; } = "";
    public string Contact { get; init; } = "";
    public string Description { get; init; } = "";
    public string IgnoredWindowApplications { get; init; } = "";
    public string IgnoredWindowTitles { get; init; } = "";
    public string IgnoredMouseWindowTitles { get; init; } = "";
    public string IgnoredMouseApplications { get; init; } = "";
    public string KeyboardSelectedKeys { get; init; } = "";
    public string DatabaseApiUrl { get; init; } = "";
    public string ConsentText { get; init; } = "";
    public string ConsentPdfSourcePath { get; init; } = "";
    public string ConsentUrl { get; init; } = "";
    public string DataRetention { get; init; } = "";
    public string ServerUrl { get; init; } = "";
    public decimal DurationMinutes { get; init; }
    public decimal DatabasePort { get; init; }
    public decimal ServerPort { get; init; }
    public decimal? IdleThresholdSeconds { get; init; }
    public decimal? KeyboardIntervalSeconds { get; init; }
    public int StepIndex { get; init; }
    public int TimingModeIndex { get; init; }
    public int DataDestinationIndex { get; init; }
    public int ConsentModeIndex { get; init; }
    public bool CollectWindowActivity { get; init; }
    public bool CollectMouseActivity { get; init; }
    public bool CollectIdleActivity { get; init; }
    public bool RecordSessionLock { get; init; }
    public bool RecordSystemSleep { get; init; }
    public bool CollectKeyboardMetadata { get; init; }
    public bool IncludeEmptyKeyboardIntervals { get; init; }
    public bool KeyboardPreciseLogging { get; init; }
    public bool CollectTimer { get; init; }
    public QuestionnaireDefinition? Questionnaire { get; init; }
    public bool UseOpenStudyKitServer { get; init; }
    public Dictionary<string, bool> WindowOptions { get; init; } = [];
    public Dictionary<string, bool> MouseOptions { get; init; } = [];
    public DraftScheduleDay[] WeeklyDays { get; init; } = [];
}

public sealed record DraftScheduleDay(DayOfWeek Day, bool IsEnabled, TimeSpan? StartTime, TimeSpan? EndTime, bool IsAllDay = false);
