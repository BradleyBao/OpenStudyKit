namespace OpenStudyKit.Collectors;

public sealed record WindowCollectionOptions
{
    public bool Focus { get; init; } = true;
    public bool Open { get; init; }
    public bool Close { get; init; }
    public bool Minimize { get; init; } = true;
    public bool Restore { get; init; } = true;
    public bool Maximize { get; init; }
    public bool FullScreen { get; init; }
    public bool ApplicationName { get; init; } = true;
    public bool ProcessId { get; init; }
    public bool WindowTitle { get; init; }
    public List<string> IgnoredApplicationNames { get; init; } = [];
    public List<string> IgnoredWindowTitleContains { get; init; } = [];

    public bool HasEventType => Focus || Open || Close || Minimize || Restore || Maximize || FullScreen;
}
