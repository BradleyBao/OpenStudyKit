using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Studio.Models;

public sealed class ProjectStore
{
    private readonly string _path = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "OpenStudyKit", "Studio", "projects.json");

    public IReadOnlyList<ResearchProject> Load()
    {
        if (!File.Exists(_path)) return [];
        return JsonSerializer.Deserialize<List<ResearchProject>>(File.ReadAllText(_path)) ?? [];
    }

    public void Save(IReadOnlyList<ResearchProject> projects)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporaryPath = _path + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(projects, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporaryPath, _path, true);
    }

    public PackageExportInfo? LoadLatestPackageExport(Guid projectId)
    {
        try
        {
            return JsonSerializer.Deserialize<PackageExportInfo>(File.ReadAllText(PackageExportPath(projectId)));
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    public (PackageExportInfo Export, string Warning) ExportPackage(ResearchProject project, string path, bool requireCode)
    {
        var code = DraftPackageExporter.Export(project, path, requireCode);
        var export = new PackageExportInfo(Path.GetFileName(path), DateTimeOffset.UtcNow, requireCode ? code : null,
            project.SpecificationRevision);
        var recordPath = PackageExportPath(project.Id);
        var pending = $"{recordPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(recordPath)!);
            try
            {
                File.WriteAllText(pending, JsonSerializer.Serialize(export));
                File.Move(pending, recordPath, overwrite: true);
            }
            finally { File.Delete(pending); }
            return (export, "");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return (export, $" Studio could not remember this export: {error.Message}");
        }
    }

    private string PackageExportPath(Guid projectId) =>
        Path.Combine(Path.GetDirectoryName(_path)!, "package-exports", $"{projectId:N}.json");

    public string ImportConsentPdf(string sourcePath, Guid projectId, bool isDraft = false)
    {
        if (!File.Exists(sourcePath) || !string.Equals(Path.GetExtension(sourcePath), ".pdf", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a PDF file.");

        using (var stream = File.OpenRead(sourcePath))
        {
            Span<byte> header = stackalloc byte[5];
            if (stream.Read(header) != header.Length || !header.SequenceEqual("%PDF-"u8))
                throw new InvalidDataException("The selected file is not a valid PDF.");
        }

        var directory = Path.Combine(Path.GetDirectoryName(_path)!, isDraft ? "draft-consent" : "consent");
        Directory.CreateDirectory(directory);
        var destination = Path.Combine(directory, $"{projectId:N}.pdf");
        File.Copy(sourcePath, destination, true);
        return destination;
    }

    public void DeleteDraftConsentCopy(string path)
    {
        if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out var id))
            return;

        var expected = Path.Combine(Path.GetDirectoryName(_path)!, "draft-consent", $"{id:N}.pdf");
        if (string.Equals(Path.GetFullPath(path), expected, StringComparison.Ordinal))
            File.Delete(expected);
    }
}

public sealed record PackageExportInfo(string FileName, DateTimeOffset ExportedAtUtc, string? VerificationCode,
    Guid? SpecificationRevision = null);
