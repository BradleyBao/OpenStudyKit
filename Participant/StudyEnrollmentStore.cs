using System.IO.Compression;
using System.Globalization;
using System.Text;
using System.Text.Json;
using OpenStudyKit;

namespace Participant;

internal sealed class StudyEnrollmentStore(string directory)
{
    private string EnrollmentPath => Path.Combine(directory, "active-study.osk");
    private string ReceiptPath(Guid receiptId) => Path.Combine(directory, $"{receiptId:N}.json");

    public string DataDirectory(SignedStudy package, StudyReceipt receipt, string destination)
    {
        var studyDirectory = Path.Combine(directory, "studies", $"{package.Id:N}");
        if (destination == "Csv")
            return Path.Combine(studyDirectory, "packages", package.PackageFingerprint);
        var sessionDirectory = Path.Combine(studyDirectory, $"{receipt.SessionId:N}");
        return receipt.PreviousReceiptId is null
            ? sessionDirectory
            : Path.Combine(sessionDirectory, "revisions", package.Revision!.Number.ToString(CultureInfo.InvariantCulture));
    }

    public void Save(SignedStudy package, StudyReceipt receipt)
    {
        Directory.CreateDirectory(directory);
        SaveReceipt(receipt);
        if (receipt.ResumeAtSignIn)
            SaveEnrollment(package, receipt);
        else
            Clear();
    }

    public void SaveReceipt(StudyReceipt receipt) =>
        WriteAtomically(ReceiptPath(receipt.StorageId), path =>
            File.WriteAllText(path, JsonSerializer.Serialize(receipt)), overwrite: true);

    public void SaveRevision(SignedStudy package, StudyReceipt receipt, StudyReceipt previous)
    {
        var history = Path.Combine(directory, "study-revision-history", $"{receipt.SessionId:N}");
        Directory.CreateDirectory(history);
        var archive = Path.Combine(history, $"{previous.StorageId:N}.osk");
        if (!File.Exists(archive))
            WriteAtomically(archive, path => File.Copy(EnrollmentPath, path));

        SaveReceipt(receipt);
        try { SaveEnrollment(package, receipt); }
        catch
        {
            File.Delete(ReceiptPath(receipt.StorageId));
            throw;
        }
    }

    private void SaveEnrollment(SignedStudy package, StudyReceipt receipt) =>
        WriteAtomically(EnrollmentPath, path =>
        {
            using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
            package.Write(zip);
            WriteId(zip, "participant/session-id", receipt.SessionId);
            if (receipt.ReceiptId is { } id)
                WriteId(zip, "participant/receipt-id", id);
        }, overwrite: true);

    private static void WriteId(ZipArchive zip, string name, Guid id)
    {
        using var entry = zip.CreateEntry(name).Open();
        entry.Write(Encoding.ASCII.GetBytes($"{id:N}"));
    }

    private static Guid ReadId(ZipArchive zip, string name)
    {
        if (!Guid.TryParseExact(Encoding.ASCII.GetString(StudySignature.Read(zip, name, 32)), "N", out var id))
            throw new InvalidDataException("The active study is missing a valid enrollment ID.");
        return id;
    }

    public (SignedStudy Package, StudyReceipt Receipt)? Load()
    {
        if (!File.Exists(EnrollmentPath))
            return null;

        using var zip = ZipFile.OpenRead(EnrollmentPath);
        var package = SignedStudy.Read(zip);
        var sessionId = ReadId(zip, "participant/session-id");
        var receiptId = zip.GetEntry("participant/receipt-id") is null ? sessionId : ReadId(zip, "participant/receipt-id");

        var receipt = JsonSerializer.Deserialize<StudyReceipt>(File.ReadAllText(ReceiptPath(receiptId)));
        if (receipt is null || receipt.StudyId != package.Id || receipt.SessionId != sessionId || receipt.StorageId != receiptId ||
            receipt.AcceptedAtUtc == default || !receipt.ConsentAccepted || !receipt.PermissionsAcknowledged ||
            !receipt.ResumeAtSignIn || string.IsNullOrWhiteSpace(receipt.SoftwareAgreementVersion) ||
            receipt.PackageDigest != package.Digest || receipt.SignerFingerprint != package.SignerFingerprint ||
            (receipt.PreviousReceiptId is not null && (package.Revision is null || receipt.RevisionNumber != package.Revision.Number)) ||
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
    string? PauseReason = null, string? ParticipantId = null, Guid? ReceiptId = null, Guid? PreviousReceiptId = null,
    int? RevisionNumber = null, DateTimeOffset? RevisionAppliedAtUtc = null, DateTimeOffset? ResearchAgreementAcceptedAtUtc = null,
    bool LegacySignerConfirmed = false)
{
    public Guid StorageId => ReceiptId ?? SessionId;
}
