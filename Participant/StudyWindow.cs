using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using OpenStudyKit;

namespace Participant;

internal sealed class StudyWindow : Window
{
    private readonly StackPanel _panel = new() { Margin = new Thickness(24), Spacing = 12 };
    private readonly ScrollViewer _scroll = new();
    private readonly string _local = ParticipantPreferences.LocalDirectory;
    private readonly ParticipantPreferences _preferences;
    private readonly Action _updateBackground;
    private readonly Action _quit;
    private StudyCollection? _collection;

    public bool HasActiveStudy => _collection is not null;
    public bool IsRecording { get; private set; }
    public event Action? StudyStateChanged;

    public StudyWindow(ParticipantPreferences preferences, Action updateBackground, Action quit)
    {
        _preferences = preferences;
        _updateBackground = updateBackground;
        _quit = quit;
        Title = "OpenStudyKit Participant";
        Width = 680;
        Height = 580;
        using var icon = AssetLoader.Open(new Uri("avares://Participant/Assets/openstudykit-participant.ico"));
        Icon = new WindowIcon(icon);
        using var logoStream = AssetLoader.Open(new Uri("avares://Participant/Assets/openstudykit-participant.png"));
        var logo = new Bitmap(logoStream);
        Closed += (_, _) => logo.Dispose();

        var header = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(24, 16, 24, 0),
            Spacing = 12,
            Children =
            {
                new Image { Source = logo, Width = 40, Height = 40 },
                new TextBlock { Text = Title, FontSize = 17, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center }
            }
        };
        DockPanel.SetDock(header, Dock.Top);
        _scroll.Content = _panel;
        Content = new DockPanel { Children = { header, _scroll } };
        if (_preferences.HasAccepted)
            ImportPage();
        else
            SoftwareSettingsPage();
    }

    private void StartPage()
    {
        _panel.Children.Clear();
        _scroll.Offset = default;
    }

    private void Label(string text) => _panel.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });

    private void Heading(string text) => _panel.Children.Add(new TextBlock
    {
        Text = text, FontSize = 22, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap
    });

    private Button Button(string text, Action action)
    {
        var button = new Button { Content = text, HorizontalAlignment = HorizontalAlignment.Left };
        button.Click += (_, _) => action();
        _panel.Children.Add(button);
        return button;
    }

    private void SoftwareSettingsPage()
    {
        StartPage();
        Heading(_preferences.HasAccepted ? "Software settings" : "Before you begin");
        _panel.Children.Add(new SelectableTextBlock { Text = _preferences.Agreement, TextWrapping = TextWrapping.Wrap });
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        _panel.Children.Add(status);
        if (_preferences.HasAccepted)
        {
            Button("Withdraw software agreement and quit", () =>
            {
                try
                {
                    _preferences.Withdraw();
                    _quit();
                }
                catch (Exception error) { status.Text = $"Could not withdraw the software agreement: {error.Message}"; }
            });
            Button("Back", ImportPage);
            return;
        }
        if (!StartupRegistration.IsSupported)
        {
            Label("Participant requires Windows or macOS.");
            Button("Quit", _quit);
            return;
        }

        var confirmation = AddCheckBox("I agree to the software terms, including background operation and launch at sign-in.");
        var save = Button("Agree and continue", () =>
        {
            try
            {
                _preferences.Accept();
                _updateBackground();
                ImportPage();
            }
            catch (Exception error) { status.Text = $"Could not apply software settings: {error.Message}"; }
        });
        save.IsEnabled = false;
        confirmation.IsCheckedChanged += (_, _) => save.IsEnabled = confirmation.IsChecked == true;
        Button("Decline and quit", _quit);
    }

    private CheckBox AddCheckBox(string text)
    {
        var checkBox = new CheckBox { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap } };
        _panel.Children.Add(checkBox);
        return checkBox;
    }

    private void ImportPage()
    {
        StartPage();
        Label("Open a signed research package");
        var choose = new Button { Content = "Choose .osk file" };
        _panel.Children.Add(choose);
        var status = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        _panel.Children.Add(status);
        var settings = Button("Software settings", SoftwareSettingsPage);
        choose.Click += async (_, _) =>
        {
            choose.IsEnabled = settings.IsEnabled = false;
            try
            {
                var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Choose a signed study",
                    FileTypeFilter = [new FilePickerFileType("OpenStudyKit study") { Patterns = ["*.osk"] }]
                });
                if (files.Count == 0) return;
                using var source = await files[0].OpenReadAsync();
                using var zip = new ZipArchive(source, ZipArchiveMode.Read);
                if (zip.Entries.Count > 8 || zip.Entries.Select(e => e.FullName).Distinct(StringComparer.Ordinal).Count() != zip.Entries.Count)
                    throw new InvalidDataException("Unexpected package entries.");
                var config = StudySignature.Read(zip, "experiment.json", 1024 * 1024);
                var pdf = StudySignature.Read(zip, "consent/document.pdf", 20 * 1024 * 1024, true);
                var key = StudySignature.Read(zip, "signing-key.bin", 512);
                var signature = StudySignature.Read(zip, "signature.sig", 256);
                using var signer = ECDsa.Create();
                signer.ImportSubjectPublicKeyInfo(key, out var consumed);
                var digest = StudySignature.Digest(config, pdf);
                if (consumed != key.Length || signer.KeySize != 256 || !signer.VerifyHash(digest, signature))
                    throw new CryptographicException("Invalid study signature.");
                using var document = JsonDocument.Parse(config);
                var study = document.RootElement.Clone();
                if (!study.TryGetProperty("Id", out var id) || !id.TryGetGuid(out _))
                    throw new InvalidDataException("Missing study ID.");
                var agreements = CollectorConsent.ForStudy(study);
                var plan = StudyCollectionPlan.FromStudy(study);
                var packageDigest = Convert.ToHexString(digest);
                var fingerprint = Convert.ToHexString(SHA256.HashData(key));
                void ShowStudy() => StudySummaryPage(study, pdf, packageDigest, fingerprint, agreements, plan);
                if (!study.TryGetProperty("RequireVerificationCode", out var required) || required.ValueKind != JsonValueKind.False)
                    CodePage(StudySignature.Code(signature), ShowStudy);
                else
                    ShowStudy();
            }
            catch (Exception error) { status.Text = error.Message; }
            finally { choose.IsEnabled = settings.IsEnabled = true; }
        };
    }

    private void CodePage(string expected, Action next)
    {
        StartPage();
        Label("Enter the four-digit code supplied separately by the researcher.");
        var input = new TextBox { MaxLength = 4, PlaceholderText = "0000" };
        var status = new TextBlock();
        _panel.Children.Add(input);
        Button("Continue", () =>
        {
            if (input.Text?.Trim() == expected) next();
            else status.Text = "The code does not match this package.";
        });
        _panel.Children.Add(status);
        Button("Choose another file", ImportPage);
    }

    private static string Field(JsonElement study, string name) =>
        study.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

    private void StudySummaryPage(JsonElement study, byte[] pdf, string digest, string signer,
        IReadOnlyList<CollectorConsent> agreements, StudyCollectionPlan plan)
    {
        StartPage();
        Heading(Field(study, "Title"));
        Label(Field(study, "Description"));
        Label($"Researcher: {Field(study, "Researcher")} · {Field(study, "Contact")}");
        Heading("Study data and permissions");
        if (agreements.Count > 0)
        {
            Label("Read and agree to each collector agreement below before reviewing the research agreement. Agreeing here does not grant operating system permissions.");
            Label(string.Join("\n", agreements.Select(agreement => agreement.Title)));
        }
        else
        {
            Label("This study has no activity collector agreements to review.");
        }

        if (CollectorConsent.IsEnabled(study, "CollectTimer"))
            Label("Experiment timer: Records elapsed study time and observation timestamps. It does not monitor device activity and is covered by the research agreement.");

        var destination = plan.Destination switch
        {
            "Csv" => "Local CSV files",
            "Sqlite" => "Local SQLite database",
            "Remote" => "Remote database via the study's configured API",
            _ => "See the research agreement or contact the researcher."
        };
        Label($"Data destination: {destination}");
        if (plan.Duration is { } duration)
            Label($"Collection starts after consent and runs for up to {duration.TotalMinutes:g} minutes.");
        if (plan.Schedule.Count > 0)
        {
            Label("Collection runs during the following weekly sessions (local time) while Participant is running:");
            Label(string.Join("\n", plan.Schedule.OrderBy(slot => slot.Day)
                .Select(slot => $"{slot.Day}: {slot.StartTime:hh\\:mm}–{slot.EndTime:hh\\:mm}")));
        }
        var retention = Field(study, "DataRetention");
        Label($"Data retention: {(string.IsNullOrWhiteSpace(retention) ? "See the research agreement or contact the researcher." : retention)}");

        var accepted = new List<CollectorConsentAcceptance>();
        void ShowResearchAgreement() => ConsentPage(study, pdf, digest, signer, accepted, plan);
        if (agreements.Count > 0)
            Button("Review collector agreements", () => CollectorConsentPage(agreements, accepted, ShowResearchAgreement));
        else
            Button("Review research agreement", ShowResearchAgreement);
        Button("Decline", ImportPage);
    }

    private void CollectorConsentPage(IReadOnlyList<CollectorConsent> agreements,
        List<CollectorConsentAcceptance> accepted, Action next)
    {
        var index = accepted.Count;
        var agreement = agreements[index];
        StartPage();
        Label($"Collector agreement {index + 1} of {agreements.Count}");
        Heading(agreement.Title);
        _panel.Children.Add(new SelectableTextBlock { Text = agreement.Policy, TextWrapping = TextWrapping.Wrap });
        var confirmation = AddCheckBox("I have read and agree to this collector agreement.");
        var advance = Button("Agree and continue", () =>
        {
            accepted.Add(new CollectorConsentAcceptance(agreement.Id, agreement.PolicySha256, DateTimeOffset.UtcNow, agreement.AgreementSha256));
            if (accepted.Count < agreements.Count)
                CollectorConsentPage(agreements, accepted, next);
            else
                next();
        });
        advance.IsEnabled = false;
        confirmation.IsCheckedChanged += (_, _) => advance.IsEnabled = confirmation.IsChecked == true;
        Button("Decline", ImportPage);
    }

    private void ConsentPage(JsonElement study, byte[] pdf, string digest, string signer,
        IReadOnlyList<CollectorConsentAcceptance> accepted, StudyCollectionPlan plan)
    {
        StartPage();
        Heading("Research agreement");
        var mode = Field(study, "ConsentMode");
        var text = Field(study, mode == "Url" ? "ConsentUrl" : "ConsentText");
        var available = mode == "Text" && !string.IsNullOrWhiteSpace(text);
        if (plan.Collectors.Count > 0)
            Label("Accepting this agreement starts the study. Data is recorded only within the collection times shown in the study summary.");
        _panel.Children.Add(new SelectableTextBlock
        {
            Text = mode == "Pdf" ? "Save the signed consent PDF and read it before agreeing." : text,
            TextWrapping = TextWrapping.Wrap
        });
        Button? agree = null;
        CheckBox? confirmation = null;
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        if (mode == "Pdf" && pdf.Length != 0)
        {
            var save = new Button { Content = "Save consent PDF" };
            _panel.Children.Add(save);
            save.Click += async (_, _) =>
            {
                try
                {
                    var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { SuggestedFileName = "study-consent.pdf", DefaultExtension = "pdf" });
                    if (file is null) return;
                    using var stream = await file.OpenWriteAsync();
                    stream.SetLength(0);
                    await stream.WriteAsync(pdf);
                    available = true;
                    confirmation!.IsEnabled = true;
                }
                catch (Exception error) { status.Text = error.Message; }
            };
        }
        if (mode == "Url" && Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme == "https")
        {
            available = true;
            var open = new Button { Content = "Open research agreement" };
            _panel.Children.Add(open);
            open.Click += async (_, _) =>
            {
                try
                {
                    if (!await Launcher.LaunchUriAsync(uri))
                        status.Text = "Could not open the browser. Copy the displayed address to open the agreement.";
                }
                catch (Exception error) { status.Text = error.Message; }
            };
        }

        confirmation = AddCheckBox("I have read and agree to the research agreement.");
        confirmation.IsEnabled = available;
        _panel.Children.Add(status);
        agree = Button(plan.Collectors.Count == 0 ? "Agree and finish" : "Agree and start study", () =>
        {
            agree!.IsEnabled = false;
            try
            {
                if (!_preferences.HasAccepted)
                    throw new InvalidOperationException("Accept the software agreement before starting a study.");
                Directory.CreateDirectory(_local);
                var sessionId = Guid.NewGuid();
                var studyId = study.GetProperty("Id").GetGuid();
                var receipt = new
                {
                    StudyId = studyId, SessionId = sessionId, PackageDigest = digest, SignerFingerprint = signer,
                    AcceptedAtUtc = DateTimeOffset.UtcNow, PermissionsAcknowledged = true, ConsentAccepted = true,
                    SoftwareAgreementVersion = _preferences.AgreementVersion, CollectorAgreements = accepted
                };
                var receiptPath = Path.Combine(_local, $"{sessionId:N}.json");
                var pending = receiptPath + ".tmp";
                try
                {
                    File.WriteAllText(pending, JsonSerializer.Serialize(receipt));
                    File.Move(pending, receiptPath);
                }
                finally { File.Delete(pending); }
                CollectionPage(Field(study, "Title"), plan, Path.Combine(_local, "studies", $"{studyId:N}", $"{sessionId:N}"));
            }
            catch (Exception error)
            {
                status.Text = $"Could not save consent: {error.Message}";
                agree.IsEnabled = true;
            }
        });
        agree.IsEnabled = false;
        confirmation.IsCheckedChanged += (_, _) => agree.IsEnabled = available && confirmation.IsChecked == true;
        Button("Decline", ImportPage);
    }

    private void CollectionPage(string title, StudyCollectionPlan plan, string directory)
    {
        StartPage();
        Heading(title);
        Label("Your consent was saved locally.");
        var status = new TextBlock { Text = "Preparing the study…", FontSize = 18, TextWrapping = TextWrapping.Wrap };
        _panel.Children.Add(status);
        if (plan.Collectors.Count > 0)
        {
            Label("Closing this window keeps the study running. Stop the study here or from the Participant tray menu.");
            _panel.Children.Add(new SelectableTextBlock { Text = $"Study data folder: {directory}", TextWrapping = TextWrapping.Wrap });
        }
        var stop = Button("Stop study", RequestStudyStop);
        var files = new StackPanel { Spacing = 8 };
        _panel.Children.Add(files);
        var back = Button("Open another study", ImportPage);
        back.IsEnabled = false;
        var collection = new StudyCollection(plan, directory, (message, recording) => Dispatcher.UIThread.Post(() =>
        {
            status.Text = message;
            IsRecording = recording;
            StudyStateChanged?.Invoke();
        }));
        _collection = collection;
        StudyStateChanged?.Invoke();
        _ = ShowStudyCompleteAsync(collection, stop, back, files, directory, plan);
    }

    private async Task ShowStudyCompleteAsync(StudyCollection collection, Button stop, Button back,
        StackPanel files, string directory, StudyCollectionPlan plan)
    {
        await collection.Completion;
        _collection = null;
        IsRecording = false;
        stop.IsEnabled = false;
        back.IsEnabled = true;
        StudyStateChanged?.Invoke();
        if (plan.Collectors.Count == 0) return;

        var fileStatus = new TextBlock { TextWrapping = TextWrapping.Wrap };
        try
        {
            var pattern = plan.Destination == "Sqlite" ? "*.sqlite" : "*.csv";
            var paths = Directory.Exists(directory) ? Directory.GetFiles(directory, pattern) : [];
            if (paths.Length == 0)
            {
                fileStatus.Text = "No study data files were saved.";
                files.Children.Add(fileStatus);
                return;
            }

            files.Children.Add(new TextBlock { Text = "Saved study data files", FontWeight = FontWeight.SemiBold });
            files.Children.Add(new SelectableTextBlock
            {
                Text = string.Join("\n", paths.Order(StringComparer.Ordinal)),
                TextWrapping = TextWrapping.Wrap
            });
            var open = new Button { Content = "Open file directory" };
            files.Children.Add(open);
            files.Children.Add(fileStatus);
            open.Click += async (_, _) =>
            {
                fileStatus.Text = "";
                try
                {
                    if (!await Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(directory)))
                        fileStatus.Text = "Could not open the file directory.";
                }
                catch (Exception error) { fileStatus.Text = $"Could not open the file directory: {error.Message}"; }
            };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            fileStatus.Text = $"Could not list saved study files: {error.Message}";
            files.Children.Add(fileStatus);
        }
    }

    public void RequestStudyStop() => _collection?.RequestStop();

    public Task StopStudyAsync() => _collection?.StopAsync() ?? Task.CompletedTask;
}

