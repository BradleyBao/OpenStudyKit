using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using OpenStudyKit;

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

    public PackageExportInfo ExportPackage(ResearchProject project, string path, bool requireCode, string notes)
    {
        notes = notes.Trim();
        if (notes.Length > 2000)
            throw new InvalidDataException("Enter up to 2,000 characters of revision notes.");

        var recordPath = PackageExportPath(project.Id);
        Directory.CreateDirectory(Path.GetDirectoryName(recordPath)!);
        using var exportLock = File.Open(recordPath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var previous = LoadLatestPackageExport(project.Id);
        if (previous?.Digest is not null && (previous.Ancestors is null || previous.SignerFingerprint is null))
            throw new InvalidDataException("The previous export is missing signing history. Restore the export record before publishing.");
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var keyPath = GetSigningKeyPath(project.Id);
        if (File.Exists(keyPath))
        {
            signer.ImportFromPem(File.ReadAllText(keyPath));
        }
        else
        {
            if (previous?.Digest is not null)
                throw new InvalidDataException("The study signing key is missing. Restore it before publishing another revision.");
            Directory.CreateDirectory(Path.GetDirectoryName(keyPath)!);
            WriteAtomic(keyPath, signer.ExportPkcs8PrivateKeyPem(), privateFile: true);
        }

        var fingerprint = Convert.ToHexString(SHA256.HashData(signer.ExportSubjectPublicKeyInfo()));
        if (previous?.SignerFingerprint is { } expected && fingerprint != expected)
            throw new InvalidDataException("The saved signing key does not match the last study revision.");
        var revision = new StudyRevision(previous?.Digest is { } digest ? [.. previous.Ancestors!, digest] : [], notes);
        var package = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            var (code, packageDigest) = DraftPackageExporter.Write(project, package, requireCode, signer, revision);
            var export = new PackageExportInfo(Path.GetFileName(path), DateTimeOffset.UtcNow, requireCode ? code : null,
                project.SpecificationRevision, packageDigest, revision.Ancestors, fingerprint);
            // Reserve the signed revision before making the package visible.
            WriteAtomic(recordPath, JsonSerializer.Serialize(export));
            try
            {
                File.Move(package, path, overwrite: true);
            }
            catch
            {
                if (previous is null)
                    File.Delete(recordPath);
                else
                    WriteAtomic(recordPath, JsonSerializer.Serialize(previous));
                throw;
            }
            return export;
        }
        finally { File.Delete(package); }
    }

    private string GetSigningKeyPath(Guid projectId) =>
        Path.Combine(Path.GetDirectoryName(_path)!, "study-signing-keys", $"{projectId:N}.pem");

    private static void WriteAtomic(string path, string text, bool privateFile = false)
    {
        var pending = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (privateFile && !OperatingSystem.IsWindows())
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var writer = new StreamWriter(new FileStream(pending, options)))
                writer.Write(text);
            File.Move(pending, path, overwrite: !privateFile);
        }
        finally { File.Delete(pending); }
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
    Guid? SpecificationRevision = null, string? Digest = null, string[]? Ancestors = null, string? SignerFingerprint = null)
{
    public int? RevisionNumber => Ancestors?.Length + 1;
}
