namespace OpenStudyKit.Collectors;

public static class WindowCollectionSchema
{
    public static IReadOnlyList<CollectionOptionDefinition> Options { get; } =
    [
        new("focus", "Foreground window changes", "Events", "Medium", "Window gains focus", true),
        new("open", "Window created", "Events", "Medium", "Top-level window created", false),
        new("close", "Window destroyed", "Events", "Medium", "Top-level window destroyed", false),
        new("minimize", "Window minimized", "Events", "Low to medium", "Window minimized", true),
        new("restore", "Window restored", "Events", "Low to medium", "Window restored", true),
        new("maximize", "Enter and exit maximize", "Events", "Medium", "Window enters or leaves a maximized state", false),
        new("fullScreen", "Enter and exit full screen", "Events", "Medium", "Window enters or leaves full screen", false),
        new("applicationName", "Window owner application name", "Context", "Medium", "Process name of the window that generated the event", true),
        new("processId", "Process ID", "Context", "Medium", "Operating system process ID", false),
        new("windowTitle", "Window title", "Context", "High", "May contain document names or personal information", false)
    ];

    public static WindowCollectionOptions Defaults { get; } = new();

    public static string? GetPlatformRestriction(string optionId, CollectorPlatform platform) =>
        (platform, optionId) switch
        {
            (CollectorPlatform.MacOS, "maximize") => "Estimated from window size on macOS. Manually enlarged windows may also match.",
            (CollectorPlatform.MacOS, "fullScreen") => "Uses Accessibility full-screen state on macOS when available. Otherwise estimates from screen bounds.",
            (CollectorPlatform.Windows, "fullScreen") => "Estimated from window bounds and style on Windows. Exclusive full-screen apps may not be detected.",
            (CollectorPlatform.MacOS, "open" or "close" or "minimize" or "restore") =>
                "The app must expose the window and its state through Accessibility on macOS.",
            _ => null
        };

    public static void Validate(WindowCollectionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.HasEventType)
            throw new ArgumentException("Select at least one window event type.", nameof(options));
    }
}
