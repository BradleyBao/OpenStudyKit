using System;
using System.IO;
using System.Security.Cryptography;
using OpenStudyKit;
using System.IO.Compression;
using System.Text.Json;

namespace Studio.Models;

public static class DraftPackageExporter
{
    public static string Export(ResearchProject project, string path, bool requireCode)
    {
        if (project.UseOpenStudyKitServer)
            throw new InvalidOperationException("Offline export is only available for projects without OpenStudyKit Server.");

        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var key = signer.ExportSubjectPublicKeyInfo();

        var config = JsonSerializer.SerializeToNode(project)!;
        config["ConsentPdfPath"] = project.ConsentMode == "Pdf" ? "consent/document.pdf" : "";
        config["RequireVerificationCode"] = requireCode;
        var configuration = JsonSerializer.SerializeToUtf8Bytes(config);
        var consent = project.ConsentMode == "Pdf" ? File.ReadAllBytes(project.ConsentPdfPath) : Array.Empty<byte>();
        if (configuration.Length > 1024 * 1024 || consent.Length > 20 * 1024 * 1024)
            throw new InvalidDataException("The study configuration or consent PDF exceeds the import limit.");
        var signature = signer.SignHash(StudySignature.Digest(configuration, consent));
        var temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            using (var archive = ZipFile.Open(temporaryPath, ZipArchiveMode.Create))
            {
                WriteEntry(archive, "experiment.json", configuration);
                WriteEntry(archive, "signing-key.bin", key);
                WriteEntry(archive, "signature.sig", signature);
                if (project.ConsentMode == "Pdf")
                    WriteEntry(archive, "consent/document.pdf", consent);
            }

            File.Move(temporaryPath, path, true);
            return StudySignature.Code(signature);
        }
        catch
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            throw;
        }
    }

    private static void WriteEntry(ZipArchive archive, string entryName, byte[] value)
    {
        var entry = archive.CreateEntry(entryName);
        using var stream = entry.Open();
        stream.Write(value);
    }
}
