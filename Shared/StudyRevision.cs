using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenStudyKit;

internal sealed record StudyRevision(string[] Ancestors, string Notes)
{
    [JsonIgnore] public int Number => Ancestors.Length + 1;

    public static StudyRevision? Read(JsonElement study)
    {
        if (!study.TryGetProperty("Revision", out var value))
            return null;

        var revision = value.Deserialize<StudyRevision>();
        if (revision?.Ancestors is null || revision.Notes is null || revision.Notes.Length > 2000 ||
            revision.Ancestors.Any(digest => !IsFingerprint(digest)) ||
            revision.Ancestors.Distinct(StringComparer.Ordinal).Count() != revision.Ancestors.Length)
            throw new InvalidDataException("The package has invalid study revision information.");

        return revision;
    }

    private static bool IsFingerprint(string? value) =>
        value is { Length: 64 } && value.All(character => character is >= '0' and <= '9' or >= 'A' and <= 'F');
}
