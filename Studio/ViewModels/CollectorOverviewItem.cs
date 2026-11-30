using System.Collections.Generic;

namespace Studio.ViewModels;

public sealed record CollectorOverviewOption(string Category, string Name, string State, string PrivacyRisk);

public sealed record CollectorOverviewItem(
    string Name,
    string Description,
    string ImplementationStatus,
    IReadOnlyList<CollectorOverviewOption> Options);
