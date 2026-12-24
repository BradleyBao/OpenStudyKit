using System.Text.Json;

namespace Participant;

internal sealed class StudyUpdate
{
    private readonly IReadOnlyList<CollectorConsent> _agreements;

    public StudyUpdate(SignedStudy active, StudyCollectionPlan currentPlan, SignedStudy candidate)
    {
        Package = candidate;
        if (candidate.Id != active.Id || candidate.Revision is null)
            throw new InvalidDataException("Choose a numbered revision of this study.");
        RequiresLegacyTrust = active.Revision is null;
        if (!RequiresLegacyTrust && !candidate.IsRevisionOf(active))
            throw new InvalidDataException("This package is not a newer, signed descendant of the active study revision.");

        Plan = StudyCollectionPlan.FromStudy(candidate.Study);
        if (!Plan.HasWork)
            throw new InvalidDataException("The updated study must have at least one collector or questionnaire.");
        if (Plan.Destination != currentPlan.Destination)
            throw new InvalidDataException($"The update changes the data destination from {currentPlan.Destination} to {Plan.Destination}. Use the current data destination when exporting the revision.");
        TimingChanged = Plan.Duration != currentPlan.Duration ||
            !Plan.Schedule.OrderBy(slot => slot.Day).SequenceEqual(currentPlan.Schedule.OrderBy(slot => slot.Day));

        var previous = CollectorConsent.ForStudy(active.Study).ToDictionary(item => item.Id);
        _agreements = CollectorConsent.ForStudy(candidate.Study);
        ChangedAgreements = _agreements.Where(item =>
            !previous.TryGetValue(item.Id, out var old) || old.AgreementSha256 != item.AgreementSha256)
            .Select(item => (Current: item, Previous: previous.GetValueOrDefault(item.Id))).ToArray();
        RemovedAgreements = previous.Values.Where(old => _agreements.All(item => item.Id != old.Id)).ToArray();
        QuestionnaireChanged = !SameField(active, candidate, "Questionnaire");
        ResearchAgreementChanged = !SameField(active, candidate, "ConsentMode") ||
            !SameField(active, candidate, "ConsentText") || !SameField(active, candidate, "ConsentUrl") ||
            !active.Pdf.AsSpan().SequenceEqual(candidate.Pdf);
    }

    public SignedStudy Package { get; }
    public StudyCollectionPlan Plan { get; }
    public bool RequiresLegacyTrust { get; }
    public bool TimingChanged { get; }
    public bool QuestionnaireChanged { get; }
    public bool ResearchAgreementChanged { get; }
    public IReadOnlyList<(CollectorConsent Current, CollectorConsent? Previous)> ChangedAgreements { get; }
    public IReadOnlyList<CollectorConsent> RemovedAgreements { get; }

    public bool RequiresResearchConsent(SignedStudy active) => RequiresLegacyTrust || TimingChanged || ResearchAgreementChanged ||
        ChangedAgreements.Count > 0 || RemovedAgreements.Count > 0 || QuestionnaireChanged ||
        (Package.Study.TryGetProperty("ConsentMode", out var mode) && mode.GetString() == "Url") ||
        new[] { "Description", "Researcher", "Contact", "DataRetention", "CollectTimer", "UseOpenStudyKitServer", "ServerUrl", "DatabaseApiUrl" }
            .Any(property => !SameField(active, Package, property));

    public void ValidateEndTime(DateTimeOffset originalStart, DateTimeOffset now)
    {
        if (Plan.Duration is { } duration && now >= originalStart + duration)
            throw new InvalidDataException("The new duration would end the study already because it is measured from your original start time. The current study has not been updated.");
    }

    public StudyReceipt Accept(SignedStudy active, StudyReceipt receipt, string softwareAgreementVersion)
    {
        var acceptedAt = DateTimeOffset.UtcNow;
        var accepted = receipt.CollectorAgreements.ToDictionary(item => item.CollectorId);
        return receipt with
        {
            PackageDigest = Package.Digest,
            PackageFingerprint = Package.PackageFingerprint,
            SignerFingerprint = Package.SignerFingerprint,
            SoftwareAgreementVersion = softwareAgreementVersion,
            RevisionNumber = Package.Revision!.Number,
            RevisionAppliedAtUtc = acceptedAt,
            ResearchAgreementAcceptedAtUtc = RequiresResearchConsent(active) ? acceptedAt :
                receipt.ResearchAgreementAcceptedAtUtc ?? receipt.AcceptedAtUtc,
            PreviousReceiptId = receipt.StorageId,
            ReceiptId = Guid.NewGuid(),
            LegacySignerConfirmed = RequiresLegacyTrust,
            CollectorAgreements = _agreements.Select(item =>
                accepted.TryGetValue(item.Id, out var old) && old.AgreementSha256 == item.AgreementSha256 ? old :
                    new CollectorConsentAcceptance(item.Id, item.PolicySha256, acceptedAt, item.AgreementSha256)).ToArray()
        };
    }

    private static bool SameField(SignedStudy active, SignedStudy candidate, string name) =>
        active.Study.TryGetProperty(name, out var before) == candidate.Study.TryGetProperty(name, out var after) &&
        (before.ValueKind == JsonValueKind.Undefined || JsonElement.DeepEquals(before, after));
}
