using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Xml.Linq;
using Microsoft.Win32;

namespace Participant;

internal static class StartupRegistration
{
    public const string Argument = "--sign-in";
    public const string RefreshArgument = "--refresh-startup";
    private const string Name = "org.openstudykit.participant";

    public static bool IsSupported => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();

    public static void SetEnabled(bool enabled)
    {
        if (OperatingSystem.IsWindows())
            SetWindowsStartup(enabled);
        else if (OperatingSystem.IsMacOS())
            SetMacStartup(enabled);
    }

    private static string[] LaunchArguments()
    {
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Cannot locate Participant.");
        return Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
            ? [executable, typeof(StartupRegistration).Assembly.Location, Argument]
            : [executable, Argument];
    }

    [SupportedOSPlatform("windows")]
    private static void SetWindowsStartup(bool enabled)
    {
        const string runKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        using var key = enabled ? Registry.CurrentUser.CreateSubKey(runKey) : Registry.CurrentUser.OpenSubKey(runKey, writable: true);
        if (enabled)
            key!.SetValue(Name, string.Join(" ", LaunchArguments().Select(arg => $"\"{arg}\"")), RegistryValueKind.String);
        else
            key?.DeleteValue(Name, throwOnMissingValue: false);
    }

    private static void SetMacStartup(bool enabled)
    {
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "LaunchAgents");
        var path = Path.Combine(directory, $"{Name}.plist");
        if (!enabled)
        {
            if (Directory.Exists(directory))
                File.Delete(path);
            return;
        }

        Directory.CreateDirectory(directory);
        var settings = new XElement("dict",
            new XElement("key", "Label"), new XElement("string", Name),
            new XElement("key", "ProgramArguments"),
            new XElement("array", LaunchArguments().Select(arg => new XElement("string", arg))),
            new XElement("key", "LimitLoadToSessionType"), new XElement("string", "Aqua"),
            new XElement("key", "RunAtLoad"), new XElement("true"));

        // A login session does not inherit the terminal's .NET runtime settings.
        var environment = new XElement("dict");
        var architecture = RuntimeInformation.ProcessArchitecture.ToString().ToUpperInvariant();
        foreach (var variable in new[] { $"DOTNET_ROOT_{architecture}", "DOTNET_ROOT" })
        {
            if (Environment.GetEnvironmentVariable(variable) is { Length: > 0 } value)
                environment.Add(new XElement("key", variable), new XElement("string", value));
        }
        if (environment.HasElements)
            settings.Add(new XElement("key", "EnvironmentVariables"), environment);

        var plist = new XDocument(
            new XDocumentType("plist", "-//Apple//DTD PLIST 1.0//EN", "http://www.apple.com/DTDs/PropertyList-1.0.dtd", null),
            new XElement("plist", new XAttribute("version", "1.0"), settings)).ToString();
        if (File.Exists(path) && File.ReadAllText(path) == plist)
            return;

        var pending = Path.Combine(directory, $"{Name}-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(pending, plist);
            File.Move(pending, path, overwrite: true);
        }
        finally { File.Delete(pending); }
    }
}
