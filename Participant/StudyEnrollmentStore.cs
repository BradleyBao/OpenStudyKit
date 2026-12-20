using System.IO.Compression;
using System.Text;
using System.Text.Json;
using OpenStudyKit;

namespace Participant;

internal sealed class StudyEnrollmentStore(string directory)
{
    private string EnrollmentPath => Path.Combine(directory, "active-study.osk");
    private string ReceiptPath(Guid sessionId) => Path.Combine(directory, $"{sessionId:N}.json");

    public string DataDirectory(SignedStudy package, Guid sessionId, string destination)
    {
        var studyDirectory = Path.Combine(directory, "studies", $"{package.Id:N}");
        return destination == "Csv"
            ? Path.Combine(studyDirectory, "packages", package.PackageFingerprint)
            : Path.Combine(studyDirectory, $"{sessionId:N}");
    }

    public void Save(SignedStudy package, StudyReceipt receipt)
    {
        Directory.CreateDirectory(directory);
        SaveReceipt(receipt);
        if (receipt.ResumeAtSignIn)
        {
            WriteAtomically(EnrollmentPath, path =>
            {
                using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
                package.Write(zip);
                using var entry = zip.CreateEntry("participant/session-id").Open();
                entry.Write(Encoding.ASCII.GetBytes($"{receipt.SessionId:N}"));
            }, overwrite: true);
        }
        else
            Clear();
    }

    public void SaveReceipt(StudyReceipt receipt) =>
        WriteAtomically(ReceiptPath(receipt.SessionId), path =>
            File.WriteAllText(path, JsonSerializer.Serialize(receipt)), overwrite: true);

    public (SignedStudy Package, StudyReceipt Receipt)? Load()
    {
        if (!File.Exists(EnrollmentPath))
            return null;

        using var zip = ZipFile.OpenRead(EnrollmentPath);
        var package = SignedStudy.Read(zip);
        var session = Encoding.ASCII.GetString(StudySignature.Read(zip, "participant/session-id", 32));
        if (!Guid.TryParseExact(session, "N", out var sessionId))
            throw new InvalidDataException("The active study is missing a valid session ID.");

        var receipt = JsonSerializer.Deserialize<StudyReceipt>(File.ReadAllText(ReceiptPath(sessionId)));
        if (receipt is null || receipt.StudyId != package.Id || receipt.SessionId != sessionId ||
            receipt.AcceptedAtUtc == default || !receipt.ConsentAccepted || !receipt.PermissionsAcknowledged ||
            !receipt.ResumeAtSignIn || string.IsNullOrWhiteSpace(receipt.SoftwareAgreementVersion) ||
            receipt.PackageDigest != package.Digest || receipt.SignerFingerprint != package.SignerFingerprint ||
            (receipt.PackageFingerprint is { } fingerprint && fingerprint != package.PackageFingerprint))
            throw new InvalidDataException("The active study does not match its consent receipt. Import the study to review and accept it again.");

        var agreements = CollectorConsent.ForStudy(package.Study);
        var approved = receipt.CollectorAgreements;
        if (approved is null || approved.Count != agreements.Count || agreements.Where((agreement, index) =>
                approved[index] is not { } acceptance || acceptance.CollectorId != agreement.Id ||
                acceptance.AgreementSha256 != agreement.AgreementSha256).Any())
            throw new InvalidDataException("The collector agreements have changed. Import the study to review and accept it again.");

        return (package, receipt);
    }

    public void Clear() => File.Delete(EnrollmentPath);

    private static void WriteAtomically(string destination, Action<string> write, bool overwrite = false)
    {
        var pending = $"{destination}.{Guid.NewGuid():N}.tmp";
        try
        {
            write(pending);
            File.Move(pending, destination, overwrite);
        }
        finally { File.Delete(pending); }
    }
}

internal sealed record StudyReceipt(Guid StudyId, Guid SessionId, string PackageDigest, string SignerFingerprint,
    DateTimeOffset AcceptedAtUtc, bool PermissionsAcknowledged, bool ConsentAccepted, string SoftwareAgreementVersion,
    IReadOnlyList<CollectorConsentAcceptance> CollectorAgreements, bool ResumeAtSignIn, string? PackageFingerprint = null,
    string? PauseReason = null, string? ParticipantId = null);
