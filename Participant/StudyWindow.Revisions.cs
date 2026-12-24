using System.IO.Compression;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using OpenStudyKit;

namespace Participant;

internal sealed partial class StudyWindow
{
    private async Task<SignedStudy?> ChooseUpdateAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a signed study update",
            FileTypeFilter = [new FilePickerFileType("OpenStudyKit study") { Patterns = ["*.osk"] }]
        });
        if (files.Count == 0)
            return null;
        using var source = await files[0].OpenReadAsync();
        using var zip = new ZipArchive(source, ZipArchiveMode.Read);
        return SignedStudy.Read(zip);
    }

    private async Task<bool> ReviewUpdateAsync(SignedStudy active, StudyCollectionPlan plan, StudyUpdate update,
        DateTimeOffset originalStart)
    {
        var package = update.Package;
        var panel = new StackPanel { Margin = new Thickness(22), Spacing = 10 };
        var dialog = new Window
        {
            Title = "Review study update", Width = 640, Height = 580,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new ScrollViewer { Content = panel }
        };
        void Text(string text) => panel.Children.Add(new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap });
        void Difference(string label, string before, string after)
        {
            if (before != after)
                Text($"{label}\nBefore: {before}\nAfter: {after}");
        }

        Text($"{Field(package.Study, "Title")}\n{RevisionLabel(active)} → {RevisionLabel(package)}");
        Text("Your enrollment, original start time and existing data will be kept. If recording is active, it briefly stops while the revision is applied.");
        if (package.Revision is { Notes.Length: > 0 } revision)
            Text($"Researcher’s revision notes:\n{revision.Notes}");
        Difference("Title", Field(active.Study, "Title"), Field(package.Study, "Title"));
        Difference("Description", Field(active.Study, "Description"), Field(package.Study, "Description"));
        Difference("Researcher", Field(active.Study, "Researcher"), Field(package.Study, "Researcher"));
        Difference("Contact", Field(active.Study, "Contact"), Field(package.Study, "Contact"));
        Difference("Data retention", Field(active.Study, "DataRetention"), Field(package.Study, "DataRetention"));
        Difference("Experiment timer", Timer(active), Timer(package));
        if (update.TimingChanged)
        {
            Text($"Previous collection timing:\n{DescribeTiming(plan, originalStart)}");
            Text($"Updated collection timing:\n{DescribeTiming(update.Plan, originalStart)}");
        }

        TextBox? fingerprint = null;
        if (update.RequiresLegacyTrust)
        {
            Text("Your current package predates signed revision history. Contact the researcher through the channel you already used for this study, and enter the complete signing fingerprint they send you separately.");
            fingerprint = new TextBox { MaxLength = 128, PlaceholderText = "Signing fingerprint from the researcher" };
            panel.Children.Add(fingerprint);
        }
        else
        {
            Text("Signature verified: this revision belongs to the active study’s signed history.");
        }

        TextBox? code = null;
        if (package.RequiresVerificationCode)
        {
            Text("Enter the four-digit code supplied separately for this package.");
            code = new TextBox { MaxLength = 4, PlaceholderText = "Verification code" };
            panel.Children.Add(code);
        }

        var checks = new List<CheckBox>();
        void Check(string label)
        {
            var box = new CheckBox { Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap } };
            checks.Add(box);
            panel.Children.Add(box);
        }

        foreach (var removed in update.RemovedAgreements)
            Text($"Removed collector: {removed.Title}");
        foreach (var (current, previous) in update.ChangedAgreements)
        {
            Text(previous is null ? $"New collector: {current.Title}" : $"Changed collector: {current.Title}");
            if (previous is not null)
                panel.Children.Add(new Expander
                {
                    Header = "Previous collector agreement",
                    Content = new SelectableTextBlock { Text = previous.Policy, TextWrapping = TextWrapping.Wrap }
                });
            Text(current.Policy);
            Check($"I agree to the updated {current.Title} agreement.");
        }

        if (update.QuestionnaireChanged)
        {
            Text($"Previous questionnaire:\n{DescribeQuestionnaire(plan.Questionnaire)}");
            Text($"Updated questionnaire:\n{DescribeQuestionnaire(update.Plan.Questionnaire)}");
        }

        var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        Func<bool> agreementAvailable = () => true;
        if (update.RequiresResearchConsent(active))
        {
            Text(update.ResearchAgreementChanged ? "The research agreement changed. Review the new agreement below." :
                "Review the research agreement for this update.");
            if (update.ResearchAgreementChanged)
            {
                var mode = Field(active.Study, "ConsentMode");
                var oldText = mode switch
                {
                    "Pdf" => "The previous agreement was a PDF.",
                    "Url" => Field(active.Study, "ConsentUrl"),
                    _ => Field(active.Study, "ConsentText")
                };
                panel.Children.Add(new Expander
                {
                    Header = "Previous research agreement",
                    Content = new SelectableTextBlock { Text = oldText, TextWrapping = TextWrapping.Wrap }
                });
            }
            agreementAvailable = AddUpdatedAgreement(panel, dialog, package, status);
            Check("I have read and agree to the research agreement for this revision.");
        }

        panel.Children.Add(status);
        var accept = new Button { Content = "Apply update" };
        var cancel = new Button { Content = "Keep current revision", IsCancel = true };
        panel.Children.Add(accept);
        panel.Children.Add(cancel);
        cancel.Click += (_, _) => dialog.Close(false);
        accept.Click += (_, _) =>
        {
            if (fingerprint is not null && !string.Equals(fingerprint.Text?.Trim(), package.SignerFingerprint, StringComparison.OrdinalIgnoreCase))
                status.Text = "The signing fingerprint does not match.";
            else if (code is not null && code.Text?.Trim() != package.VerificationCode)
                status.Text = "The four-digit code does not match.";
            else if (!agreementAvailable())
                status.Text = "Open or save the research agreement before accepting.";
            else if (checks.Any(check => check.IsChecked != true))
                status.Text = "Confirm the agreements above before applying this update.";
            else
                dialog.Close(true);
        };
        return await dialog.ShowDialog<bool>(this);
    }

    private static Func<bool> AddUpdatedAgreement(StackPanel panel, Window dialog, SignedStudy package, TextBlock status)
    {
        var text = Field(package.Study, "ConsentText");
        var mode = Field(package.Study, "ConsentMode");
        var available = false;
        if (mode == "Text" && !string.IsNullOrWhiteSpace(text))
        {
            panel.Children.Add(new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap });
            available = true;
        }
        else if (mode == "Pdf" && package.Pdf.Length > 0)
        {
            var save = new Button { Content = "Save signed research agreement PDF" };
            panel.Children.Add(save);
            save.Click += async (_, _) =>
            {
                try
                {
                    var file = await dialog.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                    {
                        SuggestedFileName = "study-consent.pdf", DefaultExtension = "pdf"
                    });
                    if (file is null) return;
                    await using (var stream = await file.OpenWriteAsync())
                    {
                        stream.SetLength(0);
                        await stream.WriteAsync(package.Pdf);
                    }
                    available = true;
                }
                catch (Exception error) { status.Text = $"Could not save the agreement: {error.Message}"; }
            };
        }
        else if (mode == "Url" && Uri.TryCreate(Field(package.Study, "ConsentUrl"), UriKind.Absolute, out var uri) &&
                 uri.Scheme == Uri.UriSchemeHttps && uri.UserInfo.Length == 0)
        {
            panel.Children.Add(new SelectableTextBlock { Text = uri.AbsoluteUri, TextWrapping = TextWrapping.Wrap });
            var open = new Button { Content = "Open research agreement" };
            panel.Children.Add(open);
            open.Click += async (_, _) =>
            {
                try
                {
                    available = await dialog.Launcher.LaunchUriAsync(uri);
                    if (!available) status.Text = "Could not open the research agreement in your browser.";
                }
                catch (Exception error) { status.Text = $"Could not open the agreement: {error.Message}"; }
            };
        }
        else
        {
            panel.Children.Add(new TextBlock { Text = "This package has no readable research agreement." });
        }
        return () => available;
    }

    private static string RevisionLabel(SignedStudy package) =>
        package.Revision is { } revision ? $"Revision {revision.Number}" : "Original unversioned package";

    private static string Timer(SignedStudy package) =>
        CollectorConsent.IsEnabled(package.Study, "CollectTimer") ? "On" : "Off";

    private static string DescribeTiming(StudyCollectionPlan plan, DateTimeOffset originalStart) =>
        plan.Duration is { } duration
            ? $"{duration.TotalMinutes:g} minutes from your original start. Ends {(originalStart + duration).ToLocalTime():f} (local time)."
            : "Repeats weekly in your local time:\n" + string.Join("\n", plan.Schedule
                .OrderBy(slot => ((int)slot.Day + 6) % 7).Select(slot => slot.Describe()));

    private static string DescribeQuestionnaire(QuestionnaireDefinition? definition)
    {
        if (definition is null) return "None";
        var format = definition.ExternalUrl is { } link ? $"External site: {link}" : string.Join("\n", definition.Questions.Select(
            question => $"{question.Prompt}{(question.Required ? " (required)" : "")}\nChoices: {string.Join(", ", question.Choices)}"));
        return $"{definition.Title}\n{format}\nPresentation: {definition.Presentation}; countdown: {definition.ActionDelaySeconds} seconds; snooze: {definition.SnoozeMinutes} min." +
            $"\nRepeat interval: {definition.IntervalMinutes} min (0 = off); foreground reminder: {definition.ForegroundApp} ({definition.ForegroundMinutes} min)." +
            $"\nQuestion order: {(definition.RandomOrder ? "randomized" : "fixed")}.";
    }
}
