using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using OpenStudyKit;
using Participant;
using Studio.ViewModels;

namespace Studio.Views;

public partial class CollectorPlaygroundView : UserControl
{
    private StudyQuestionnaire? _preview;

    public CollectorPlaygroundView()
    {
        InitializeComponent();
        DetachedFromVisualTree += (_, _) => StopPreview();
        DataContextChanged += (_, _) => StopPreview();
    }

    private void StopPreview()
    {
        _preview?.SetActive(false);
        _preview = null;
        OpenPendingPreview.IsVisible = false;
    }

    private void PushQuestionnaire(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner || DataContext is not CollectorPlaygroundViewModel session)
            return;

        StopPreview();
        var url = PreviewQuestionnaireLink.Text?.Trim();
        if (!string.IsNullOrEmpty(url) && !QuestionnaireDefinition.TryGetExternalUri(url, out _))
        {
            PreviewStatus.Text = "Enter a valid HTTPS questionnaire link.";
            return;
        }

        var sample = new QuestionnaireDefinition("Sample research questionnaire", false, 0, "", 0, 1,
            string.IsNullOrEmpty(url) ?
        [
            new(Guid.NewGuid(), "How easy was the task?", true, ["Easy", "Neutral", "Difficult"], 0),
            new(Guid.NewGuid(), "What could we improve?", false, [], 0)
        ] : [])
        {
            Presentation = (QuestionnairePresentation)PreviewPresentation.SelectedIndex,
            ExternalUrl = string.IsNullOrEmpty(url) ? null : url
        };

        _preview = new StudyQuestionnaire(sample, null, Guid.Empty, owner, OpenPendingPreview,
            () => ReferenceEquals(DataContext, session) && IsEffectivelyVisible, message => PreviewStatus.Text = message);
        PreviewStatus.Text = "Sample pushed. Responses are discarded.";
        _preview.PushPreview();
    }
}
