using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using OpenStudyKit;
using OpenStudyKit.Collectors;

namespace Participant;

internal sealed class StudyQuestionnaire
{
    private readonly QuestionnaireDefinition _definition;
    private readonly string? _directory;
    private readonly Guid _sessionId;
    private readonly Func<bool> _canPrompt;
    private readonly Action<string> _report;
    private readonly QuestionnaireReminder _reminder;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Stopwatch _clock = new();
    private Window? _prompt;
    private DateTimeOffset? _snoozedUntil;
    private Action? _openPending;

    public StudyQuestionnaire(QuestionnaireDefinition definition, string? directory, Guid sessionId, Window owner,
        Button pendingButton, Func<bool> canPrompt, Action<string> report)
    {
        _definition = definition;
        _directory = directory is null ? null : Path.Combine(directory, "questionnaires");
        _sessionId = sessionId;
        _canPrompt = canPrompt;
        _report = report;
        _owner = owner;
        _pendingButton = pendingButton;
        _reminder = new QuestionnaireReminder(definition);
        _timer.Tick += (_, _) => Tick();
    }

    private readonly Window _owner;
    private readonly Button _pendingButton;

    private void OpenPendingClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs args) => _openPending?.Invoke();

    public void PushPreview()
    {
        if (_directory is not null) throw new InvalidOperationException("Preview requires a simulated study.");
        SetActive(false);
        SetActive(true);
        ShowPrompt("preview");
    }

    public void SetActive(bool active)
    {
        if (active)
        {
            if (_timer.IsEnabled) return;
            _clock.Restart();
            _timer.Start();
            return;
        }

        _timer.Stop();
        _reminder.Reset();
        _snoozedUntil = null;
        _prompt?.Close();
    }

    private void Tick()
    {
        var elapsed = _clock.Elapsed;
        _clock.Restart();
        if (!_canPrompt())
        {
            _reminder.Reset();
            _prompt?.Close();
            return;
        }
        if (_prompt is not null)
        {
            if (_snoozedUntil is { } due && DateTimeOffset.UtcNow >= due)
            {
                _snoozedUntil = null;
                _presentPending?.Invoke();
            }
            return;
        }

        if (_directory is null) return;

        var inApp = false;
        if (_definition.ForegroundMinutes > 0)
        {
            try { inApp = ForegroundActivity.IsUsingApplication(_definition.ForegroundApp); }
            catch (Exception error) { _report($"Application reminder unavailable: {error.Message}"); }
        }
        if (_reminder.Advance(elapsed, inApp) is { } trigger)
            ShowPrompt(trigger);
    }

    private Action? _presentPending;

    private void ShowPrompt(string trigger)
    {
        var promptedAt = DateTimeOffset.UtcNow;
        var responseId = Guid.NewGuid();
        var questions = _definition.Questions.ToArray();
        if (_definition.RandomOrder)
            Random.Shared.Shuffle(questions);
        var panel = new StackPanel { Spacing = 12, Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = _definition.Title, FontSize = 20, TextWrapping = TextWrapping.Wrap });
        var answers = questions.Select(question => AddQuestion(panel, question)).ToArray();
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        panel.Children.Add(status);
        var actions = new WrapPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(actions);
        var delayClock = new Stopwatch();
        var countdown = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        var delayedButtons = new System.Collections.Generic.List<(Button Button, string Label, Func<bool> Ready)>();
        var linkOpened = false;
        var formOpened = false;
        var prompt = new Window
        {
            Title = _directory is null ? "OpenStudyKit — Questionnaire preview" : "OpenStudyKit Participant — Questionnaire reminder",
            MinWidth = 300, MinHeight = 135,
            ShowActivated = false, Topmost = true, WindowStartupLocation = WindowStartupLocation.Manual,
        };
        var form = new ScrollViewer { Content = panel };
        var systemNotice = new QuestionnaireSystemNotification(_owner);
        var noticeActions = new WrapPanel { Orientation = Orientation.Horizontal };
        var notice = new StackPanel
        {
            Spacing = 10, Margin = new Thickness(16),
            Children =
            {
                new TextBlock { Text = _definition.Title, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                noticeActions
            }
        };
        _prompt = prompt;
        _pendingButton.Click += OpenPendingClicked;
        prompt.Closed += (_, _) =>
        {
            countdown.Stop();
            systemNotice.Dispose();
            _pendingButton.Click -= OpenPendingClicked;
            _openPending = null;
            _presentPending = null;
            _pendingButton.IsVisible = false;
            _prompt = null;
            _snoozedUntil = null;
            _reminder.ResetForeground();
            if (_directory is null) _timer.Stop();
        };

        var answerNow = new Button { Content = "Answer now", Margin = new Thickness(0, 0, 8, 0) };
        void OpenForm()
        {
            if (_prompt != prompt || _snoozedUntil is not null || !_canPrompt()) return;
            systemNotice.Dispose();
            if (!formOpened)
            {
                formOpened = true;
                StartCountdown();
            }
            _pendingButton.IsVisible = false;
            prompt.Topmost = false;
            prompt.WindowDecorations = WindowDecorations.Full;
            prompt.Width = 485;
            prompt.Height = 540;
            prompt.Content = form;
            prompt.ShowActivated = true;
            prompt.WindowState = WindowState.Normal;
            PositionPrompt(bottomRight: false);
            prompt.WindowState = _definition.Presentation == QuestionnairePresentation.FullScreen
                ? WindowState.FullScreen : WindowState.Normal;
            prompt.Show();
            prompt.Activate();
        }
        answerNow.Click += (_, _) => OpenForm();
        noticeActions.Children.Add(answerNow);
        var external = _definition.ExternalUrl is not null;
        if (external)
        {
            panel.Children.Insert(1, new TextBlock
            {
                Text = $"This questionnaire opens in your browser. External site: {_definition.ExternalUrl}",
                TextWrapping = TextWrapping.Wrap
            });
            var openLink = new Button { Content = "Open questionnaire link", Margin = new Thickness(0, 0, 8, 0) };
            actions.Children.Add(openLink);
            openLink.Click += (_, _) =>
            {
                if (!_canPrompt() || !QuestionnaireDefinition.TryGetExternalUri(_definition.ExternalUrl, out var uri)) return;
                try
                {
                    using var browser = Process.Start(new ProcessStartInfo(uri!.AbsoluteUri) { UseShellExecute = true });
                    if (!linkOpened)
                    {
                        linkOpened = true;
                        StartCountdown();
                    }
                    status.Text = "Return here after answering in your browser.";
                }
                catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    status.Text = $"Could not open the questionnaire: {error.Message}";
                }
            };
        }
        var submit = new Button { Content = external ? "Already answered" : "Submit answers", Margin = new Thickness(0, 0, 8, 0) };
        if (external) delayedButtons.Add((submit, "Already answered", () => linkOpened));
        actions.Children.Add(submit);
        submit.Click += (_, _) =>
        {
            if (external && (!linkOpened || RemainingSeconds() > 0)) return;
            if (!_canPrompt())
            {
                prompt.Close();
                return;
            }
            var responses = answers.Select(answer => answer()).ToArray();
            if (questions.Where((question, index) => question.Required && responses[index].Answer is null).Any())
            {
                status.Text = "Answer all required questions before submitting.";
                return;
            }
            if (_directory is null)
            {
                _report("Preview completed. Nothing was saved.");
                prompt.Close();
                return;
            }
            try
            {
                Directory.CreateDirectory(_directory);
                var path = Path.Combine(_directory, $"{responseId:N}.json");
                var pending = path + ".tmp";
                try
                {
                    File.WriteAllText(pending, JsonSerializer.Serialize(new
                    {
                        ResponseId = responseId, SessionId = _sessionId, Title = _definition.Title,
                        Trigger = trigger, PromptedAtUtc = promptedAt, SubmittedAtUtc = DateTimeOffset.UtcNow,
                        Answers = responses,
                        ExternalCompletionSelfReported = external
                    }));
                    File.Move(pending, path);
                }
                finally { File.Delete(pending); }
                _report(external ? "Your completion confirmation was saved locally." : "Questionnaire response saved locally.");
                prompt.Close();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                status.Text = $"Could not save the response: {error.Message}";
            }
        };

        AddDismissButtons(noticeActions);
        AddDismissButtons(actions);
        countdown.Tick += (_, _) => UpdateCountdown();
        _openPending = OpenForm;
        _presentPending = Present;
        Present();

        void Present()
        {
            formOpened = false;
            StartCountdown();
            if (_definition.Presentation is QuestionnairePresentation.Window or QuestionnairePresentation.FullScreen)
            {
                OpenForm();
                return;
            }

            _pendingButton.IsVisible = true;
            if (_definition.Presentation == QuestionnairePresentation.SystemNotification && systemNotice.Show(OpenForm))
                return;

            prompt.Topmost = true;
            prompt.WindowDecorations = WindowDecorations.None;
            prompt.ShowActivated = false;
            prompt.WindowState = WindowState.Normal;
            prompt.Width = 385;
            prompt.Height = 170;
            prompt.Content = notice;
            PositionPrompt(bottomRight: true);
            prompt.Show();
        }

        void PositionPrompt(bool bottomRight)
        {
            var screen = _owner.Screens.ScreenFromWindow(_owner) ?? _owner.Screens.Primary;
            if (screen is null) return;

            var area = screen.WorkingArea;
            var scale = screen.Scaling;
            var width = (int)Math.Ceiling(prompt.Width * scale);
            var height = (int)Math.Ceiling(prompt.Height * scale);
            var margin = (int)Math.Ceiling(16 * scale);
            var offsetX = bottomRight ? area.Width - width - margin : (area.Width - width) / 2;
            var offsetY = bottomRight ? area.Height - height - margin : (area.Height - height) / 2;
            prompt.Position = new PixelPoint(area.X + Math.Max(0, offsetX), area.Y + Math.Max(0, offsetY));
        }

        void AddDismissButtons(Panel target)
        {
            if (_definition.SnoozeMinutes > 0)
            {
                var snooze = new Button { Content = $"Snooze {_definition.SnoozeMinutes} min", Margin = new Thickness(0, 0, 8, 0) };
                snooze.Click += (_, _) =>
                {
                    _snoozedUntil = DateTimeOffset.UtcNow.AddMinutes(_definition.SnoozeMinutes);
                    _pendingButton.IsVisible = false;
                    countdown.Stop();
                    prompt.Hide();
                };
                target.Children.Add(snooze);
            }
            var skip = new Button { Content = "Skip" };
            delayedButtons.Add((skip, "Skip", () => true));
            skip.Click += (_, _) =>
            {
                if (RemainingSeconds() == 0) prompt.Close();
            };
            target.Children.Add(skip);
        }

        int RemainingSeconds() => Math.Max(0, (int)Math.Ceiling(_definition.ActionDelaySeconds - delayClock.Elapsed.TotalSeconds));

        void StartCountdown()
        {
            delayClock.Restart();
            UpdateCountdown();
            countdown.Start();
        }

        void UpdateCountdown()
        {
            var remaining = RemainingSeconds();
            foreach (var (button, label, ready) in delayedButtons)
            {
                var available = ready();
                button.IsEnabled = available && remaining == 0;
                button.Content = available && remaining > 0 ? $"{label} ({remaining}s)" : label;
            }
            if (remaining == 0) countdown.Stop();
        }
    }

    private static Func<QuestionnaireAnswer> AddQuestion(StackPanel panel, QuestionnaireQuestion question)
    {
        panel.Children.Add(new TextBlock
        {
            Text = question.Required ? $"{question.Prompt} *" : question.Prompt,
            TextWrapping = TextWrapping.Wrap
        });
        if (question.Choices.Count == 0)
        {
            var input = new TextBox { MaxLength = 2000, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap };
            panel.Children.Add(input);
            return () => new QuestionnaireAnswer(question.Id, question.Prompt, input.Text?.Trim() is { Length: > 0 } text ? text : null, null, null);
        }

        var select = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, PlaceholderText = "Choose an answer" };
        var numberedChoices = question.Choices.Select((choice, index) => $"{index + 1}. {choice}");
        select.ItemsSource = question.Required ? numberedChoices : new[] { "No answer" }.Concat(numberedChoices);
        panel.Children.Add(select);
        return () =>
        {
            var index = select.SelectedIndex - (question.Required ? 0 : 1);
            var choice = index >= 0 ? question.Choices[index] : null;
            int? number = index >= 0 ? index + 1 : null;
            return new QuestionnaireAnswer(question.Id, question.Prompt, choice, number,
                question.AttentionAnswer > 0 ? number == question.AttentionAnswer : null);
        };
    }

    private sealed record QuestionnaireAnswer(Guid QuestionId, string Prompt, string? Answer, int? ChoiceNumber, bool? AttentionCheckPassed);
}
