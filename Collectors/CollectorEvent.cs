namespace OpenStudyKit.Collectors;

public sealed record CollectorEvent(
    string CollectorId,
    string EventType,
    DateTimeOffset Timestamp,
    IReadOnlyDictionary<string, string> Data);
