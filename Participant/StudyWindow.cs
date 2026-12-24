using System.IO.Compression;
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

internal sealed partial class StudyWindow : Window
{
    private readonly StackPanel _panel = new() { Margin = new Thickness(24), Spacing = 12 };
    private readonly ScrollViewer _scroll = new();
    private readonly StudyEnrollmentStore _enrollments;
    private readonly ParticipantPreferences _preferences;
    private readonly string _participantId;
    private readonly Action _updateBackground;
    private readonly Action _quit;
    private StudyCollection? _collection;
    private StudyQuestionnaire? _questionnaire;
    private Task _collectionSettled = Task.CompletedTask;
    private Action? _stopStudy;
    private Action? _pauseStudy;
    private bool _shuttingDown;

    public bool HasActiveStudy => _stopStudy is not null;
    public bool CanPauseStudy => _pauseStudy is not null;
    public bool IsRecording { get; private set; }
    public event Action? StudyStateChanged;

    public StudyWindow(ParticipantPreferences preferences, Action updateBackground, Action quit)
    {
        _preferences = preferences;
        _participantId = ParticipantIdentity.LoadOrCreate(preferences.DirectoryPath);
        _enrollments = new StudyEnrollmentStore(preferences.DirectoryPath);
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
                new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        new TextBlock { Text = Title, FontSize = 17, FontWeight = FontWeight.SemiBold },
                        new SelectableTextBlock { Text = $"Participant ID: {_participantId}" }
                    }
                }
            }
        };
        DockPanel.SetDock(header, Dock.Top);
        _scroll.Content = _panel;
        Content = new DockPanel { Children = { header, _scroll } };
        if (_preferences.HasAccepted)
            RestoreStudyOrImport();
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

    private Button Button(string text, Action? action = null)
    {
        var button = new Button { Content = text, HorizontalAlignment = HorizontalAlignment.Left };
        if (action is not null)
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
                    _enrollments.Clear();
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
                RestoreStudyOrImport();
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

    private void RestoreStudyOrImport()
    {
        try
        {
            if (_preferences.HasAccepted && _enrollments.Load() is { } saved)
            {
                var plan = StudyCollectionPlan.FromStudy(saved.Package.Study);
                CollectionPage(saved.Package, plan, saved.Receipt, resumed: true);
                return;
            }
        }
        catch (Exception error)
        {
            ImportPage($"Could not resume the active study: {error.Message}");
            return;
        }
        ImportPage();
    }

    private void ImportPage() => ImportPage("");

    private void ImportPage(string message)
    {
        StartPage();
        Label("Open a signed research package");
        var choose = new Button { Content = "Choose .osk file" };
        _panel.Children.Add(choose);
        var status = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap };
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
                var package = SignedStudy.Read(zip);
                var agreements = CollectorConsent.ForStudy(package.Study);
                var plan = StudyCollectionPlan.FromStudy(package.Study);
                void ShowStudy() => StudySummaryPage(package, agreements, plan);
                if (package.RequiresVerificationCode)
                    CodePage(package.VerificationCode, ShowStudy);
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

    private void StudySummaryPage(SignedStudy package,
        IReadOnlyList<CollectorConsent> agreements, StudyCollectionPlan plan)
    {
        var study = package.Study;
        StartPage();
        Heading(Field(study, "Title"));
        Label(RevisionLabel(package));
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
        if (plan.Questionnaire is { } questionnaire)
        {
            Label(questionnaire.ExternalUrl is { } link
                ? $"Questionnaire: {questionnaire.Title}. Answers are submitted to the external site ({link}). Participant saves your completion confirmation."
                : $"Questionnaire: {questionnaire.Title} ({questionnaire.Questions.Count} questions). Submitted answers are saved locally with this study.");
            Label($"Skip becomes available after {questionnaire.ActionDelaySeconds} seconds. For an external questionnaire, confirmation also requires waiting after opening the link.");
            Label(questionnaire.Presentation switch
            {
                QuestionnairePresentation.SystemNotification => "Participant requests a system notification when the questionnaire is ready. You can also open it from Participant.",
                QuestionnairePresentation.Window => "Participant automatically opens a questionnaire window over your current work.",
                QuestionnairePresentation.FullScreen => "Participant automatically opens the questionnaire full screen. You can skip it or close the window.",
                _ => "Participant shows its own notification so you can choose when to open the questionnaire."
            });
            if (questionnaire.IntervalMinutes > 0)
                Label($"Participant shows a reminder every {questionnaire.IntervalMinutes} minutes of an active study session.");
            if (questionnaire.ForegroundMinutes > 0)
                Label($"Participant checks whether {questionnaire.ForegroundApp} is in the foreground and you are active. A reminder follows {questionnaire.ForegroundMinutes} continuous minutes. The trigger does not save application activity.");
        }

        var destination = plan.Destination switch
        {
            "Csv" => "Local CSV file for this signed study package",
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
            Label(string.Join("\n", plan.Schedule.OrderBy(slot => ((int)slot.Day + 6) % 7)
                .Select(slot => slot.Describe())));
        }
        var retention = Field(study, "DataRetention");
        Label($"Data retention: {(string.IsNullOrWhiteSpace(retention) ? "See the research agreement or contact the researcher." : retention)}");

        var accepted = new List<CollectorConsentAcceptance>();
        void ShowResearchAgreement() => ConsentPage(package, accepted, plan);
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

    private void ConsentPage(SignedStudy package, IReadOnlyList<CollectorConsentAcceptance> accepted, StudyCollectionPlan plan)
    {
        var study = package.Study;
        var pdf = package.Pdf;
        StartPage();
        Heading("Research agreement");
        var mode = Field(study, "ConsentMode");
        var text = Field(study, mode == "Url" ? "ConsentUrl" : "ConsentText");
        var available = mode == "Text" && !string.IsNullOrWhiteSpace(text);
        if (plan.HasWork)
            Label("Accepting starts the study and allows it to resume automatically when you reopen Participant or sign in again. A paused study needs you to choose Continue study. Collection stays within the original duration or weekly schedule. Use Stop study to end participation.");
        if (plan.Questionnaire is not null)
            Label("The study includes questionnaire prompts as described on the permissions page. You can close a questionnaire at any time or use Skip after the countdown.");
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
        agree = Button(plan.HasWork ? "Agree and start study" : "Agree and finish", () =>
        {
            agree!.IsEnabled = false;
            try
            {
                if (!_preferences.HasAccepted)
                    throw new InvalidOperationException("Accept the software agreement before starting a study.");
                var receipt = new StudyReceipt(package.Id, Guid.NewGuid(), package.Digest, package.SignerFingerprint,
                    DateTimeOffset.UtcNow, PermissionsAcknowledged: true, ConsentAccepted: true, _preferences.AgreementVersion,
                    accepted, ResumeAtSignIn: plan.HasWork, PackageFingerprint: package.PackageFingerprint,
                    ParticipantId: _participantId, RevisionNumber: package.Revision?.Number);
                _enrollments.Save(package, receipt);
                CollectionPage(package, plan, receipt);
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

    private void CollectionPage(SignedStudy package, StudyCollectionPlan plan, StudyReceipt receipt, bool resumed = false, bool updated = false)
    {
        var directory = _enrollments.DataDirectory(package, receipt, plan.Destination);
        StartPage();
        Heading(Field(package.Study, "Title"));
        Label(RevisionLabel(package));
        Label(updated ? "The revision was applied to your existing study." :
            resumed ? "Restored your active study using your saved consent." : "Your consent was saved locally.");
        var status = new TextBlock { FontSize = 18, TextWrapping = TextWrapping.Wrap };
        _panel.Children.Add(status);
        if (plan.HasWork)
        {
            Label("Closing this window keeps the study running. Pause study keeps it paused until you choose Continue study. Stop study ends participation.");
            _panel.Children.Add(new SelectableTextBlock { Text = $"Study data folder: {directory}", TextWrapping = TextWrapping.Wrap });
            if (receipt.PreviousReceiptId is not null)
                Label("Data recorded under previous revisions remains in its original folders.");
        }
        var pause = Button("Pause study");
        var resume = Button("Continue study");
        var stop = Button("Stop study");
        stop.Background = Brushes.Firebrick;
        stop.Foreground = Brushes.White;
        stop.Click += async (_, _) => await ConfirmStudyStopAsync(stop);
        stop.IsVisible = plan.HasWork;
        var update = Button("Review study update");
        update.IsVisible = plan.HasWork;
        var updateStatus = new TextBlock { TextWrapping = TextWrapping.Wrap };
        _panel.Children.Add(updateStatus);
        var files = new StackPanel { Spacing = 8 };
        _panel.Children.Add(files);
        var back = Button("Open another study", ImportPage);
        back.IsEnabled = false;
        var stopRequested = false;
        var applyingUpdate = false;
        var collectionEnded = false;
        string? pauseSaveError = null;
        var questionnaireStatus = new TextBlock { TextWrapping = TextWrapping.Wrap };
        _panel.Children.Add(questionnaireStatus);
        var pendingQuestionnaire = new Button { Content = "Open pending questionnaire", IsVisible = false };
        _panel.Children.Add(pendingQuestionnaire);
        var questionnaire = plan.Questionnaire is { } definition
            ? new StudyQuestionnaire(definition, directory, receipt.SessionId, this, pendingQuestionnaire, CanPrompt, message => questionnaireStatus.Text = message)
            : null;
        _questionnaire = questionnaire;
        _stopStudy = stop.IsVisible ? Stop : null;
        pause.Click += (_, _) => Pause();
        resume.Click += (_, _) => Continue();
        update.Click += async (_, _) => await ReviewAndApplyAsync();

        if (receipt.PauseReason is not null)
            ShowPaused();
        else
            StartCollection();
        StudyStateChanged?.Invoke();

        async Task ReviewAndApplyAsync()
        {
            update.IsEnabled = false;
            updateStatus.Text = "";
            var committed = false;
            try
            {
                var candidate = await ChooseUpdateAsync();
                if (candidate is null || _stopStudy != (Action)Stop || _shuttingDown || stopRequested) return;
                var revision = new StudyUpdate(package, plan, candidate);
                revision.ValidateEndTime(receipt.AcceptedAtUtc, DateTimeOffset.UtcNow);
                if (!await ReviewUpdateAsync(package, plan, revision, receipt.AcceptedAtUtc) || _stopStudy != (Action)Stop ||
                    _shuttingDown || stopRequested) return;
                if (plan.Duration is { } duration && DateTimeOffset.UtcNow >= receipt.AcceptedAtUtc + duration)
                    throw new InvalidOperationException("This study has reached its original end time.");
                revision.ValidateEndTime(receipt.AcceptedAtUtc, DateTimeOffset.UtcNow);

                applyingUpdate = true;
                pause.IsEnabled = resume.IsEnabled = stop.IsEnabled = false;
                _pauseStudy = null;
                StudyStateChanged?.Invoke();
                questionnaire?.SetActive(false);
                status.Text = "Finishing the current recording before applying the update…";
                var current = _collection;
                current?.RequestStop();
                await _collectionSettled;
                if (_shuttingDown) return;
                if (current is not null)
                {
                    var (end, message) = await current.Completion;
                    if (end == StudyEnd.Completed)
                    {
                        applyingUpdate = false;
                        Finish(message);
                        return;
                    }
                    if (end == StudyEnd.Failed)
                    {
                        SavePause(message);
                        throw new IOException("The previous recording could not finish cleanly.");
                    }
                }
                if (plan.Duration is { } remainingDuration && DateTimeOffset.UtcNow >= receipt.AcceptedAtUtc + remainingDuration)
                {
                    applyingUpdate = false;
                    Finish("Study complete. Recording has stopped.");
                    return;
                }

                revision.ValidateEndTime(receipt.AcceptedAtUtc, DateTimeOffset.UtcNow);
                var revisedReceipt = revision.Accept(package, receipt, _preferences.AgreementVersion);
                _enrollments.SaveRevision(candidate, revisedReceipt, receipt);
                committed = true;
                CollectionPage(candidate, revision.Plan, revisedReceipt, updated: true);
            }
            catch (Exception error)
            {
                if (committed)
                {
                    StartPage();
                    Label($"The study update was saved, but could not be opened: {error.Message}");
                    Button("Reopen study", RestoreStudyOrImport);
                    return;
                }
                updateStatus.Text = $"Could not apply the study update: {error.Message}";
                if (applyingUpdate && !_shuttingDown && _stopStudy == (Action)Stop)
                {
                    applyingUpdate = false;
                    resume.IsEnabled = stop.IsEnabled = true;
                    if (receipt.PauseReason is null)
                        StartCollection();
                    else
                        ShowPaused();
                    StudyStateChanged?.Invoke();
                }
            }
            finally { update.IsEnabled = !applyingUpdate && !collectionEnded && _stopStudy == (Action)Stop && !stopRequested; }
        }

        bool CanPrompt() => !_shuttingDown && !stopRequested && receipt.PauseReason is null &&
            _collection is { Completion.IsCompleted: false } &&
            (plan.Duration is { } duration
                ? DateTimeOffset.UtcNow < receipt.AcceptedAtUtc + duration
                : plan.ActiveWindowEnd(DateTime.Now) is not null);

        void StartCollection()
        {
            status.Text = "Preparing the study…";
            pause.IsVisible = plan.HasWork;
            pause.IsEnabled = true;
            resume.IsVisible = false;
            StudyCollection? collection = null;
            collection = new StudyCollection(plan, directory, receipt.SessionId, receipt.AcceptedAtUtc, (message, recording) =>
                Dispatcher.UIThread.Post(() =>
                {
                    if (_collection != collection || receipt.PauseReason is not null || stopRequested || applyingUpdate || _shuttingDown) return;
                    status.Text = message;
                    IsRecording = recording && plan.Collectors.Count > 0;
                    questionnaire?.SetActive(recording);
                    StudyStateChanged?.Invoke();
                }));
            _collection = collection;
            _pauseStudy = Pause;
            StudyStateChanged?.Invoke();
            _collectionSettled = ObserveCollectionAsync(collection);
        }

        void Pause()
        {
            if (_collection is null || _shuttingDown || applyingUpdate || stopRequested || receipt.PauseReason is not null) return;
            pause.IsEnabled = false;
            _pauseStudy = null;
            status.Text = "Pausing study…";
            questionnaire?.SetActive(false);
            _collection.RequestStop();
            SavePause("No activity is being recorded.");
            StudyStateChanged?.Invoke();
        }

        void SavePause(string reason)
        {
            receipt = receipt with { PauseReason = reason };
            try
            {
                _enrollments.SaveReceipt(receipt);
                pauseSaveError = null;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                pauseSaveError = error.Message;
            }
        }

        void ShowPaused()
        {
            status.Text = $"Study paused. {receipt.PauseReason}";
            if (pauseSaveError is not null)
                status.Text += $"\nCould not save the pause for the next time Participant opens: {pauseSaveError}";
            pause.IsVisible = false;
            resume.IsVisible = true;
        }

        void Continue()
        {
            if (_collection is not null || _shuttingDown || applyingUpdate || stopRequested || receipt.PauseReason is null) return;
            var resumedReceipt = receipt with { PauseReason = null };
            try { _enrollments.SaveReceipt(resumedReceipt); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                status.Text = $"Study paused. {receipt.PauseReason}\nCould not continue: {error.Message}";
                return;
            }
            receipt = resumedReceipt;
            StartCollection();
        }

        void Stop()
        {
            if (_shuttingDown || applyingUpdate) return;
            stopRequested = true;
            _pauseStudy = null;
            StudyStateChanged?.Invoke();
            questionnaire?.SetActive(false);
            pause.IsEnabled = resume.IsEnabled = stop.IsEnabled = false;
            status.Text = "Stopping study…";
            // Clear auto-resume immediately, and retry after cleanup if necessary.
            if (_collection is null)
                Finish("Study stopped. No activity is being recorded.");
            else
            {
                _collection.RequestStop();
                try { _enrollments.Clear(); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
        }

        async Task ObserveCollectionAsync(StudyCollection collection)
        {
            var (end, message) = await collection.Completion;
            collection.Dispose();
            questionnaire?.SetActive(false);
            _collection = null;
            _pauseStudy = null;
            IsRecording = false;
            if (applyingUpdate)
                StudyStateChanged?.Invoke();
            else if (stopRequested)
                Finish("Study stopped. No activity is being recorded.");
            else if (end == StudyEnd.Completed)
                Finish(message);
            else if (end == StudyEnd.Failed || receipt.PauseReason is not null)
            {
                if (end == StudyEnd.Failed)
                    SavePause(message);
                ShowPaused();
                StudyStateChanged?.Invoke();
            }
        }

        void Finish(string message)
        {
            collectionEnded = true;
            pause.IsVisible = resume.IsVisible = false;
            update.IsEnabled = false;
            try { _enrollments.Clear(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                status.Text = $"Recording has stopped, but the active study could not be cleared: {error.Message}";
                stop.IsEnabled = true;
                StudyStateChanged?.Invoke();
                return;
            }

            status.Text = message;
            _stopStudy = null;
            stop.IsEnabled = false;
            back.IsEnabled = true;
            StudyStateChanged?.Invoke();
            if (plan.HasWork)
                ShowSavedFiles(files, directory, plan.Destination);
        }
    }

    private void ShowSavedFiles(StackPanel files, string directory, string destination)
    {
        var fileStatus = new TextBlock { TextWrapping = TextWrapping.Wrap };
        try
        {
            var pattern = destination == "Sqlite" ? "*.sqlite" : "*.csv";
            var responses = Path.Combine(directory, "questionnaires");
            var paths = (Directory.Exists(directory) ? Directory.GetFiles(directory, pattern) : [])
                .Concat(Directory.Exists(responses) ? Directory.GetFiles(responses, "*.json") : []).ToArray();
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

    public void RequestStudyPause() => _pauseStudy?.Invoke();

    private async Task ConfirmStudyStopAsync(Button stop)
    {
        var stopStudy = _stopStudy;
        if (stopStudy is null || _shuttingDown) return;

        var cancel = new Button { Content = "Cancel", IsCancel = true };
        var confirm = new Button { Content = "Stop study", Background = Brushes.Firebrick, Foreground = Brushes.White };
        var dialog = new Window
        {
            Title = "Stop study permanently?",
            Width = 440,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(24),
                Spacing = 16,
                Children =
                {
                    new TextBlock
                    {
                        Text = "Stopping permanently ends your participation in this study. You cannot resume it after stopping. If you want to continue later, choose Cancel, then Pause study.",
                        TextWrapping = TextWrapping.Wrap
                    },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { cancel, confirm } }
                }
            }
        };
        cancel.Click += (_, _) => dialog.Close(false);
        confirm.Click += (_, _) => dialog.Close(true);
        dialog.Opened += (_, _) => cancel.Focus();
        stop.IsEnabled = false;
        try
        {
            if (await dialog.ShowDialog<bool>(this) && ReferenceEquals(_stopStudy, stopStudy) && !_shuttingDown)
                stopStudy();
            else if (ReferenceEquals(_stopStudy, stopStudy) && !_shuttingDown)
                stop.IsEnabled = true;
        }
        finally
        {
            if (dialog.IsVisible) dialog.Close();
        }
    }

    public void RequestShutdown()
    {
        _shuttingDown = true;
        _questionnaire?.SetActive(false);
        _collection?.RequestStop();
    }

    public Task ShutdownAsync()
    {
        RequestShutdown();
        return _collectionSettled;
    }

    public Task WaitForCollectionAsync() => _collection?.Completion ?? Task.CompletedTask;
}

