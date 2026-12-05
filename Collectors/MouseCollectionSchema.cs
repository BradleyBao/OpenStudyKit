namespace OpenStudyKit.Collectors;

public sealed record CollectionOptionDefinition(
    string Id, string Name, string Category, string PrivacyRisk, string Description, bool DefaultEnabled);

public static class MouseCollectionSchema
{
    public static IReadOnlyList<CollectionOptionDefinition> Options { get; } =
    [
        new("clicks", "Mouse clicks", "Events", "Low to medium", "Mouse button presses classified as clicks", true),
        new("doubleClicks", "Double-click", "Events", "Low to medium", "A second press of the same button within the Windows double-click time and distance limits", true),
        new("scroll", "Wheel scroll", "Events", "Low to medium", "Vertical or horizontal wheel input with the scroll delta", true),
        new("movement", "Pointer movement", "Events", "Medium to high", "Changes in pointer position", false),
        new("coordinates", "Pointer coordinates (X, Y)", "Position", "Medium to high", "Screen coordinates at the time of the event", false),
        new("applicationName", "Foreground application name", "Application context", "Medium", "Process name of the foreground window when the mouse input occurred", true),
        new("windowTitle", "Window title", "Window context", "High", "Potentially sensitive window title", false)
    ];

    public static MouseCollectionOptions Defaults { get; } = new();

    public static void Validate(MouseCollectionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.HasEventType)
            throw new ArgumentException("Select at least one mouse event type.", nameof(options));
    }
}
