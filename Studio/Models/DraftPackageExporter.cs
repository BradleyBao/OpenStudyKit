using System;
using System.IO;
using System.IO.Compression;
using System.Text.Json;

namespace Studio.Models;

public static class DraftPackageExporter
{
    public static void Export(ResearchProject project, string path)
    {
        if (project.UseOpenStudyKitServer)
            throw new InvalidOperationException("Offline export is only available for projects without OpenStudyKit Server.");

        var temporaryPath = path + ".tmp";
        try
        {
            using (var archive = ZipFile.Open(temporaryPath, ZipArchiveMode.Create))
            {
                // TODO: Define the final .osk manifest, sign the package, and verify signatures in Participant.
                WriteJson(archive, "manifest.json", new
                {
                    Format = "OpenStudyKit draft",
                    Version = 1,
                    Signed = false,
                    ProjectId = project.Id,
                    ExportedAt = DateTimeOffset.UtcNow
                });

                var config = JsonSerializer.SerializeToNode(project)!;
                config["ConsentPdfPath"] = project.ConsentMode == "Pdf" ? "consent/document.pdf" : "";
                WriteJson(archive, "experiment.json", config);

                if (project.ConsentMode == "Pdf")
                {
                    if (!File.Exists(project.ConsentPdfPath))
                        throw new FileNotFoundException("The project's consent PDF could not be found.", project.ConsentPdfPath);
                    archive.CreateEntryFromFile(project.ConsentPdfPath, "consent/document.pdf");
                }
            }

            File.Move(temporaryPath, path, true);
        }
        catch
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            throw;
        }
    }

    private static void WriteJson(ZipArchive archive, string entryName, object value)
    {
        var entry = archive.CreateEntry(entryName);
        using var stream = entry.Open();
        JsonSerializer.Serialize(stream, value, new JsonSerializerOptions { WriteIndented = true });
    }
}
