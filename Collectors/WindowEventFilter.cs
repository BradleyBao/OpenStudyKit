namespace OpenStudyKit.Collectors;

public static class WindowEventFilter
{
    public static bool ShouldIgnore(WindowCollectionOptions options, string? applicationName, string? windowTitle)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!string.IsNullOrWhiteSpace(applicationName) && options.IgnoredApplicationNames is { } names &&
            names.Any(name => NormalizeApplicationName(name).Equals(
                NormalizeApplicationName(applicationName), StringComparison.OrdinalIgnoreCase)))
            return true;

        return !string.IsNullOrEmpty(windowTitle) && options.IgnoredWindowTitleContains is { } titles &&
            titles.Any(fragment => !string.IsNullOrWhiteSpace(fragment) &&
                windowTitle.Contains(fragment.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private static string NormalizeApplicationName(string name)
    {
        var trimmed = name.Trim();
        return trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? trimmed[..^4] : trimmed;
    }
}
