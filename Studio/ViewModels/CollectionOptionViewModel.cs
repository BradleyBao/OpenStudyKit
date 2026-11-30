using CommunityToolkit.Mvvm.ComponentModel;
using OpenStudyKit.Collectors;

namespace Studio.ViewModels;

public partial class CollectionOptionViewModel(CollectionOptionDefinition definition) : ObservableObject
{
    public string Id => definition.Id;
    public string Name => definition.Name;
    public string PrivacyRisk => definition.PrivacyRisk;
    public string Description => definition.Description;
    public string Category => definition.Category;

    [ObservableProperty] public partial bool IsEnabled { get; set; } = definition.DefaultEnabled;
}
