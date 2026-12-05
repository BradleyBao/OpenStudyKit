namespace OpenStudyKit.Collectors;

public static class WindowEventFilter
{
    public static bool ShouldIgnore(WindowCollectionOptions options, string? applicationName, string? windowTitle)
    {
        ArgumentNullException.ThrowIfNull(options);
        return MatchesApplicationName(applicationName, options.IgnoredApplicationNames) ||
            MatchesTitle(windowTitle, options.IgnoredWindowTitleContains);
    }

    internal static bool MatchesApplicationName(string? applicationName, IEnumerable<string>? names)
    {
        if (string.IsNullOrWhiteSpace(applicationName) || names is null) return false;

        var normalized = NormalizeApplicationName(applicationName);
        return names.Any(name => !string.IsNullOrWhiteSpace(name) &&
            NormalizeApplicationName(name).Equals(normalized, StringComparison.OrdinalIgnoreCase));
    }

    internal static bool MatchesTitle(string? windowTitle, IEnumerable<string>? titles) =>
        !string.IsNullOrEmpty(windowTitle) && titles is not null &&
            titles.Any(fragment => !string.IsNullOrWhiteSpace(fragment) &&
                windowTitle.Contains(fragment.Trim(), StringComparison.OrdinalIgnoreCase));

    private static string NormalizeApplicationName(string name)
    {
        var trimmed = name.Trim();
        return trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? trimmed[..^4] : trimmed;
    }
}
