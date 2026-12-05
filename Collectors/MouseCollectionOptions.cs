namespace OpenStudyKit.Collectors;

public sealed record MouseCollectionOptions
{
    public bool Clicks { get; init; } = true;
    public bool DoubleClicks { get; init; } = true;
    public bool Scroll { get; init; } = true;
    public bool Movement { get; init; }
    public bool Coordinates { get; init; }
    public bool ApplicationName { get; init; } = true;
    public bool WindowTitle { get; init; }
    public List<string> IgnoredApplicationNames { get; init; } = [];
    public List<string> IgnoredWindowTitleContains { get; init; } = [];

    public bool HasEventType => Clicks || DoubleClicks || Scroll || Movement;
}
