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
        new("applicationName", "Window owner application name", "Context", "Medium", "Process name of the window that generated the event", true),
        new("processId", "Process ID", "Context", "Medium", "Operating system process ID", false),
        new("windowTitle", "Window title", "Context", "High", "May contain document names or personal information", false)
    ];

    public static WindowCollectionOptions Defaults { get; } = new();

    public static void Validate(WindowCollectionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.HasEventType)
            throw new ArgumentException("Select at least one window event type.", nameof(options));
    }
}
