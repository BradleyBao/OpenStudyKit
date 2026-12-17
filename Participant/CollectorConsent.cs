using System.Security.Cryptography;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Platform;
using OpenStudyKit.Collectors;

namespace Participant;

internal sealed record CollectorConsent(string Id, string Title, string Policy, string PolicySha256, string AgreementSha256)
{
    private static readonly Regex Token = new(@"\{\{([?!]?)([A-Za-z][A-Za-z0-9]*)\}\}");

    public static IReadOnlyList<CollectorConsent> ForStudy(JsonElement study)
    {
        var agreements = new List<CollectorConsent>();
        if (IsEnabled(study, "CollectMouseActivity"))
        {
            var options = ReadOptions(study, "MouseOptions", MouseCollectionSchema.Defaults);
            agreements.Add(Load("mouse-activity", new Dictionary<string, bool>
            {
                [nameof(options.Clicks)] = options.Clicks,
                [nameof(options.DoubleClicks)] = options.DoubleClicks,
                [nameof(options.Scroll)] = options.Scroll,
                [nameof(options.Movement)] = options.Movement,
                [nameof(options.Coordinates)] = options.Coordinates,
                [nameof(options.ApplicationName)] = options.ApplicationName,
                [nameof(options.WindowTitle)] = options.WindowTitle
            }, FilterValues(options.IgnoredApplicationNames, options.IgnoredWindowTitleContains)));
        }

        if (IsEnabled(study, "CollectWindowActivity"))
        {
            var options = ReadOptions(study, "WindowOptions", WindowCollectionSchema.Defaults);
            agreements.Add(Load("window-activity", new Dictionary<string, bool>
            {
                [nameof(options.Focus)] = options.Focus,
                [nameof(options.Open)] = options.Open,
                [nameof(options.Close)] = options.Close,
                [nameof(options.Minimize)] = options.Minimize,
                [nameof(options.Restore)] = options.Restore,
                [nameof(options.Maximize)] = options.Maximize,
                [nameof(options.FullScreen)] = options.FullScreen,
                [nameof(options.ApplicationName)] = options.ApplicationName,
                [nameof(options.ProcessId)] = options.ProcessId,
                [nameof(options.WindowTitle)] = options.WindowTitle
            }, FilterValues(options.IgnoredApplicationNames, options.IgnoredWindowTitleContains)));
        }

        if (IsEnabled(study, "CollectIdleActivity"))
        {
            agreements.Add(Load("idle-activity", new Dictionary<string, bool>
            {
                ["RecordSessionLock"] = IsEnabled(study, "RecordSessionLock"),
                ["RecordSystemSleep"] = IsEnabled(study, "RecordSystemSleep")
            }, new Dictionary<string, string>
            {
                ["IdleThresholdSeconds"] = ReadNumber(study, "IdleThresholdSeconds", IdleActivityCollector.DefaultThresholdSeconds)
                    .ToString(CultureInfo.InvariantCulture)
            }));
        }

        if (IsEnabled(study, "CollectKeyboardMetadata"))
        {
            var keys = ReadKeyboardKeys(study);
            agreements.Add(Load("keyboard-metadata", new Dictionary<string, bool>
            {
                ["IncludeEmptyKeyboardIntervals"] = IsEnabled(study, "IncludeEmptyKeyboardIntervals"),
                ["HasSelectedKeys"] = keys.Length > 0,
                ["KeyboardPreciseLogging"] = IsEnabled(study, "KeyboardPreciseLogging")
            }, new Dictionary<string, string>
            {
                ["KeyboardIntervalSeconds"] = ReadNumber(study, "KeyboardIntervalSeconds", 5).ToString(CultureInfo.InvariantCulture),
                ["KeyboardSelectedKeys"] = JoinOrNone(keys)
            }));
        }

        return agreements;
    }

    private static CollectorConsent Load(string id, IReadOnlyDictionary<string, bool> flags,
        IReadOnlyDictionary<string, string> values)
    {
        using var asset = AssetLoader.Open(new Uri($"avares://Participant/Consent/{id}.txt"));
        using var buffer = new MemoryStream();
        asset.CopyTo(buffer);
        var hash = Convert.ToHexString(SHA256.HashData(buffer.ToArray()));
        buffer.Position = 0;
        using var reader = new StreamReader(buffer);
        var title = reader.ReadLine()?.Trim();
        var template = reader.ReadToEnd().Trim();
        var policy = RenderPolicy(id, template, flags, values);
        if (string.IsNullOrEmpty(title) || policy.Length == 0)
            throw new InvalidDataException($"The required collector agreement '{id}' is incomplete.");
        var agreementHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{title}\n{policy}")));
        return new CollectorConsent(id, title, policy, hash, agreementHash);
    }

    private static string RenderPolicy(string id, string template, IReadOnlyDictionary<string, bool> flags,
        IReadOnlyDictionary<string, string> values)
    {
        var lines = new List<string>();
        foreach (var templateLine in template.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = templateLine;
            var condition = Token.Match(line);
            if (condition.Success && condition.Index == 0 && condition.Groups[1].Length > 0)
            {
                var name = condition.Groups[2].Value;
                if (!flags.TryGetValue(name, out var enabled))
                    throw new InvalidDataException($"Unknown condition '{name}' in the '{id}' collector agreement.");
                if (enabled != (condition.Groups[1].Value == "?"))
                    continue;
                line = line[condition.Length..].TrimStart();
            }

            lines.Add(Token.Replace(line, match =>
            {
                var name = match.Groups[2].Value;
                if (match.Groups[1].Length != 0 || !values.TryGetValue(name, out var value))
                    throw new InvalidDataException($"Unexpected token '{match.Value}' in the '{id}' collector agreement.");
                return value;
            }));
        }
        return string.Join("\n", lines).Trim();
    }

    private static Dictionary<string, string> FilterValues(IEnumerable<string>? ignoredApps,
        IEnumerable<string>? ignoredTitles) => new()
    {
        ["IgnoredApplicationNames"] = JoinOrNone(ignoredApps),
        ["IgnoredWindowTitleContains"] = JoinOrNone(ignoredTitles)
    };

    private static string JoinOrNone(IEnumerable<string>? values)
    {
        var text = string.Join(", ", values ?? []);
        return string.IsNullOrWhiteSpace(text) ? "None" : text;
    }

    internal static string[] ReadKeyboardKeys(JsonElement study) =>
        study.TryGetProperty("KeyboardSelectedKeys", out var value) && value.ValueKind == JsonValueKind.Array
            ? KeyboardMetadataCollector.ParseSelectedKeys(string.Join(",", value.Deserialize<string[]>() ?? []))
            : [];

    internal static T ReadOptions<T>(JsonElement study, string property, T defaults) where T : class =>
        study.TryGetProperty(property, out var value) ? value.Deserialize<T>() ?? defaults : defaults;

    internal static int ReadNumber(JsonElement study, string property, int fallback) =>
        study.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number : fallback;

    public static bool IsEnabled(JsonElement study, string property) =>
        study.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.True;
}

internal sealed record CollectorConsentAcceptance(string CollectorId, string PolicySha256,
    DateTimeOffset AcceptedAtUtc, string AgreementSha256);
