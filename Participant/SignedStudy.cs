using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using OpenStudyKit;

namespace Participant;

internal sealed class SignedStudy
{
    private readonly byte[] _config;
    private readonly byte[] _key;
    private readonly byte[] _signature;

    private SignedStudy(byte[] config, byte[] pdf, byte[] key, byte[] signature)
    {
        using var signer = ECDsa.Create();
        signer.ImportSubjectPublicKeyInfo(key, out var consumed);
        var digest = StudySignature.Digest(config, pdf);
        if (consumed != key.Length || signer.KeySize != 256 || !signer.VerifyHash(digest, signature))
            throw new CryptographicException("Invalid study signature.");

        using var document = JsonDocument.Parse(config);
        Study = document.RootElement.Clone();
        if (!Study.TryGetProperty("Id", out var id) || !id.TryGetGuid(out var studyId))
            throw new InvalidDataException("Missing study ID.");

        Id = studyId;
        Revision = StudyRevision.Read(Study);
        Digest = Convert.ToHexString(digest);
        SignerFingerprint = Convert.ToHexString(SHA256.HashData(key));
        PackageFingerprint = Convert.ToHexString(SHA256.HashData(
            Encoding.ASCII.GetBytes($"{Digest}:{SignerFingerprint}:{Convert.ToHexString(signature)}")));
        _config = config;
        Pdf = pdf;
        _key = key;
        _signature = signature;
    }

    public Guid Id { get; }
    public StudyRevision? Revision { get; }
    public JsonElement Study { get; }
    public byte[] Pdf { get; }
    public string Digest { get; }
    public string SignerFingerprint { get; }
    public string PackageFingerprint { get; }
    public string VerificationCode => StudySignature.Code(_signature);
    public bool RequiresVerificationCode =>
        !Study.TryGetProperty("RequireVerificationCode", out var required) || required.ValueKind != JsonValueKind.False;

    public bool IsRevisionOf(SignedStudy active) =>
        Id == active.Id && SignerFingerprint == active.SignerFingerprint &&
        active.Revision is { } old && Revision is { } next && next.Number > old.Number &&
        next.Ancestors[old.Number - 1] == active.Digest &&
        next.Ancestors.AsSpan(0, old.Ancestors.Length).SequenceEqual(old.Ancestors);

    public static SignedStudy Read(ZipArchive zip)
    {
        if (zip.Entries.Count > 8 || zip.Entries.Select(e => e.FullName).Distinct(StringComparer.Ordinal).Count() != zip.Entries.Count)
            throw new InvalidDataException("Unexpected package entries.");
        return new SignedStudy(
            StudySignature.Read(zip, "experiment.json", 1024 * 1024),
            StudySignature.Read(zip, "consent/document.pdf", 20 * 1024 * 1024, true),
            StudySignature.Read(zip, "signing-key.bin", 512),
            StudySignature.Read(zip, "signature.sig", 256));
    }

    public void Write(ZipArchive zip)
    {
        void WriteEntry(string name, byte[] value)
        {
            using var stream = zip.CreateEntry(name).Open();
            stream.Write(value);
        }
        WriteEntry("experiment.json", _config);
        if (Pdf.Length > 0)
            WriteEntry("consent/document.pdf", Pdf);
        WriteEntry("signing-key.bin", _key);
        WriteEntry("signature.sig", _signature);
    }
}
