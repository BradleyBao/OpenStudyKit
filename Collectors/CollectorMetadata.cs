namespace OpenStudyKit.Collectors;

public sealed record CollectorField(string Name, string Type, string Description);

public sealed record CollectorMetadata(
    string Id,
    string Name,
    string Description,
    bool IsSensitive,
    IReadOnlyList<string> SupportedPlatforms,
    IReadOnlyList<string> RequiredPermissions,
    IReadOnlyList<CollectorField> Fields);
