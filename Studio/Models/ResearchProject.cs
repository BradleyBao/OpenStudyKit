using System;
using System.Collections.Generic;
using OpenStudyKit.Collectors;
using OpenStudyKit;
using System.Text.Json.Serialization;

namespace Studio.Models;

public sealed class ResearchProject
{
    public Guid Id { get; init; }
    public ResearchDraft? Draft { get; init; }
    public bool IsDraft => Draft is not null;
    public string Name { get; init; } = "";
    public string Title { get; init; } = "";
    public string Researcher { get; init; } = "";
    public string Contact { get; init; } = "";
    public string Description { get; init; } = "";
    public int DurationMinutes { get; init; }
    public string TimingMode { get; init; } = "Duration";
    public List<WeeklySession> WeeklySessions { get; init; } = [];
    public bool CollectWindowActivity { get; init; }
    public WindowCollectionOptions WindowOptions { get; init; } = new();
    public bool CollectMouseActivity { get; init; }
    public MouseCollectionOptions MouseOptions { get; init; } = new();
    public bool CollectIdleActivity { get; init; }
    public bool RecordSessionLock { get; init; }
    public bool RecordSystemSleep { get; init; }
    public int IdleThresholdSeconds { get; init; } = IdleActivityCollector.DefaultThresholdSeconds;
    public bool CollectKeyboardMetadata { get; init; }
    public int KeyboardIntervalSeconds { get; init; } = 5;
    public bool IncludeEmptyKeyboardIntervals { get; init; }
    public string[] KeyboardSelectedKeys { get; init; } = [];
    public bool KeyboardPreciseLogging { get; init; }
    public bool CollectTimer { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public QuestionnaireDefinition? Questionnaire { get; init; }
    public string DataDestination { get; init; } = "Csv";
    public string DatabaseApiUrl { get; init; } = "";
    public int DatabasePort { get; init; }
    public string ConsentMode { get; init; } = "Text";
    public string ConsentText { get; init; } = "";
    public string ConsentPdfPath { get; init; } = "";
    public string ConsentUrl { get; init; } = "";
    public string DataRetention { get; init; } = "";
    public bool UseOpenStudyKitServer { get; init; }
    public string ServerUrl { get; init; } = "";
    public int ServerPort { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public Guid? SpecificationRevision { get; set; }

    public string CreatedDate => CreatedAt.ToLocalTime().ToString("yyyy-MM-dd");
    public string TimingLabel => TimingMode == "Weekly" ? "Weekly schedule" : $"{DurationMinutes} minutes";
    public string CollectorCount => $"{(CollectWindowActivity ? 1 : 0) + (CollectMouseActivity ? 1 : 0) + (CollectIdleActivity ? 1 : 0) + (CollectKeyboardMetadata ? 1 : 0) + (CollectTimer ? 1 : 0)} collectors";
    public string StorageLabel => DataDestination switch
    {
        "Sqlite" => "Local SQLite",
        "Remote" => "Remote database via API",
        _ => "Local CSV"
    };
}
