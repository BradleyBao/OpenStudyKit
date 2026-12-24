using System.Text.Json;
using OpenStudyKit;
using OpenStudyKit.Collectors;

namespace Participant;

internal sealed record StudyCollectionPlan(
    string Destination, TimeSpan? Duration, IReadOnlyList<StudySchedule> Schedule,
    IReadOnlyList<Func<ICollector>> Collectors, QuestionnaireDefinition? Questionnaire = null)
{
    private static readonly TimeSpan EndOfDay = TimeSpan.FromDays(1);

    public bool HasWork => Collectors.Count > 0 || Questionnaire is not null;

    public static StudyCollectionPlan FromStudy(JsonElement study)
    {
        bool Enabled(string property) => CollectorConsent.IsEnabled(study, property);
        int Number(string property, int fallback) => CollectorConsent.ReadNumber(study, property, fallback);
        string? Text(string property) => study.TryGetProperty(property, out var value) ? value.GetString() : null;

        var collectors = new List<Func<ICollector>>();
        if (Enabled("CollectMouseActivity"))
        {
            var options = CollectorConsent.ReadOptions(study, "MouseOptions", MouseCollectionSchema.Defaults);
            MouseCollectionSchema.Validate(options);
            collectors.Add(() => new MouseActivityCollector(options));
        }
        if (Enabled("CollectWindowActivity"))
        {
            var options = CollectorConsent.ReadOptions(study, "WindowOptions", WindowCollectionSchema.Defaults);
            WindowCollectionSchema.Validate(options);
            collectors.Add(() => new WindowActivityCollector(options));
        }
        if (Enabled("CollectIdleActivity"))
        {
            var threshold = Number("IdleThresholdSeconds", IdleActivityCollector.DefaultThresholdSeconds);
            if (threshold is < 1 or > 3600)
                throw new InvalidDataException("The study's idle threshold must be between 1 and 3,600 seconds.");
            var recordLock = Enabled("RecordSessionLock");
            var recordSleep = Enabled("RecordSystemSleep");
            collectors.Add(() => new IdleActivityCollector(threshold, recordLock, recordSleep));
        }
        if (Enabled("CollectKeyboardMetadata"))
        {
            var interval = Number("KeyboardIntervalSeconds", 5);
            if (interval is < 1 or > 60)
                throw new InvalidDataException("The study's keyboard counting interval must be between 1 and 60 seconds.");
            var keys = string.Join(",", CollectorConsent.ReadKeyboardKeys(study));
            var includeEmpty = Enabled("IncludeEmptyKeyboardIntervals");
            var precise = Enabled("KeyboardPreciseLogging");
            collectors.Add(() => new KeyboardMetadataCollector(interval, includeEmpty, keys, precise));
        }
        if (Enabled("CollectTimer"))
            collectors.Add(() => new TimerCollector());

        var questionnaire = study.TryGetProperty("Questionnaire", out var definition)
            ? definition.Deserialize<QuestionnaireDefinition>() : null;
        questionnaire?.Validate();

        var destination = Text("DataDestination") ?? "Csv";
        if (collectors.Count == 0 && questionnaire is null)
            return new StudyCollectionPlan(destination, null, [], collectors);
        if (destination is not ("Csv" or "Sqlite"))
            throw new InvalidDataException("This study requires an unsupported data destination. Ask the researcher for a study configured for local CSV or SQLite storage.");

        if (Text("TimingMode") == "Weekly")
        {
            var schedule = CollectorConsent.ReadOptions<StudySchedule[]>(study, "WeeklySessions", []);
            if (schedule.Length == 0 || schedule.Any(slot => slot is null || !Enum.IsDefined(slot.Day) ||
                    slot.StartTime < TimeSpan.Zero || slot.EndTime > EndOfDay || slot.EndTime <= slot.StartTime) ||
                schedule.Select(slot => slot.Day).Distinct().Count() != schedule.Length)
                throw new InvalidDataException("The study has an invalid weekly schedule.");
            return new StudyCollectionPlan(destination, null, schedule, collectors, questionnaire);
        }

        var minutes = Number("DurationMinutes", 0);
        if (Text("TimingMode") is not (null or "Duration") || minutes < 1)
            throw new InvalidDataException("The study must specify a positive collection duration or a valid weekly schedule.");
        return new StudyCollectionPlan(destination, TimeSpan.FromMinutes(minutes), [], collectors, questionnaire);
    }

    public DateTime? ActiveWindowEnd(DateTime localTime)
    {
        var slot = Schedule.FirstOrDefault(slot => slot.Day == localTime.DayOfWeek &&
            localTime.TimeOfDay >= slot.StartTime && localTime.TimeOfDay < slot.EndTime);
        if (slot is null) return null;

        var date = localTime.Date;
        while (slot.EndTime == EndOfDay)
        {
            if (date == DateTime.MaxValue.Date) return DateTime.MaxValue;
            date = date.AddDays(1);
            var next = Schedule.FirstOrDefault(day => day.Day == date.DayOfWeek && day.StartTime == TimeSpan.Zero);
            if (next is null) return date;
            // A full week with no break has no scheduled end.
            if (next.Day == localTime.DayOfWeek) return DateTime.MaxValue;
            slot = next;
        }
        return date + slot.EndTime;
    }
}

internal sealed record StudySchedule(DayOfWeek Day, TimeSpan StartTime, TimeSpan EndTime)
{
    public string Describe()
    {
        if (EndTime == TimeSpan.FromDays(1))
            return StartTime == TimeSpan.Zero ? $"{Day}: all day (00:00–24:00)" : $"{Day}: {StartTime:hh\\:mm}–24:00";
        return $"{Day}: {StartTime:hh\\:mm}–{EndTime:hh\\:mm}";
    }
}
