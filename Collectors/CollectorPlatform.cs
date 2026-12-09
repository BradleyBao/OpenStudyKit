namespace OpenStudyKit.Collectors;

public enum CollectorPlatform
{
    Unknown,
    Windows,
    MacOS,
    Linux
}

public static class CollectorPlatformDetection
{
    public static CollectorPlatform Current =>
        OperatingSystem.IsMacOS() ? CollectorPlatform.MacOS :
        OperatingSystem.IsWindows() ? CollectorPlatform.Windows :
        OperatingSystem.IsLinux() ? CollectorPlatform.Linux :
        CollectorPlatform.Unknown;
}
