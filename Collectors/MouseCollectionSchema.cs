namespace OpenStudyKit.Collectors;

public sealed record CollectionOptionDefinition(
    string Id, string Name, string Category, string PrivacyRisk, string Description, bool DefaultEnabled);

public static class MouseCollectionSchema
{
    public static IReadOnlyList<CollectionOptionDefinition> Options { get; } =
    [
        new("clicks", "Mouse clicks", "Event", "Low to medium", "Click events", true),
        new("doubleClicks", "Double-click events", "Event", "Low to medium", "Double-click events", true),
        new("scroll", "Scroll events", "Event", "Low to medium", "Scroll events", true),
        new("movement", "Mouse movement", "Event", "Medium to high", "Movement events", false),
        new("coordinates", "Mouse coordinates (X, Y)", "Position", "Medium to high", "Pointer coordinates", false),
        new("applicationName", "Foreground application name", "Application context", "Medium", "Application name at the event", true),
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
