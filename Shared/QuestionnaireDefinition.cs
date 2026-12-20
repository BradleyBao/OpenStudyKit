using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenStudyKit;

public sealed record QuestionnaireDefinition(string Title, bool RandomOrder, int IntervalMinutes, string ForegroundApp,
    int ForegroundMinutes, int SnoozeMinutes, IReadOnlyList<QuestionnaireQuestion> Questions)
{
    public QuestionnairePresentation Presentation { get; init; } = QuestionnairePresentation.AppNotification;
    public string? ExternalUrl { get; init; }
    public int ActionDelaySeconds { get; init; } = 5;

    public static bool TryGetExternalUri(string? url, out Uri? uri) =>
        Uri.TryCreate(url, UriKind.Absolute, out uri) && uri.Scheme == Uri.UriSchemeHttps &&
        uri.Host.Length > 0 && uri.UserInfo.Length == 0;

    public void Validate()
    {
        if (!Enum.IsDefined(Presentation))
            throw new InvalidDataException("Unknown questionnaire presentation.");
        if (string.IsNullOrWhiteSpace(Title) || Title.Length > 120)
            throw new InvalidDataException("Enter a questionnaire title of up to 120 characters.");
        if (IntervalMinutes is < 0 or > 10080 || ForegroundMinutes is < 0 or > 10080 || SnoozeMinutes is < 0 or > 120)
            throw new InvalidDataException("Enter reminder times from 0 to 10,080 minutes and a snooze from 0 to 120 minutes.");
        if (ForegroundApp is null || ForegroundApp.Length > 120 ||
            ((ForegroundMinutes > 0) != !string.IsNullOrWhiteSpace(ForegroundApp)))
            throw new InvalidDataException("Enter both an application name and its foreground reminder time, or leave both off.");
        if (IntervalMinutes == 0 && ForegroundMinutes == 0)
            throw new InvalidDataException("Enable at least one questionnaire reminder.");
        if (ActionDelaySeconds is < 1 or > 30)
            throw new InvalidDataException("Set the questionnaire countdown to 1–30 seconds.");
        if (ExternalUrl is not null)
        {
            if (ExternalUrl.Length > 2048 || !TryGetExternalUri(ExternalUrl, out _))
                throw new InvalidDataException("Enter a valid HTTPS questionnaire link without credentials.");
            if (Questions is null || Questions.Count != 0)
                throw new InvalidDataException("A linked questionnaire cannot contain built-in questions.");
            return;
        }
        if (Questions is null || Questions.Count is < 1 or > 50 ||
            Questions.Any(question => question is null || question.Id == Guid.Empty) ||
            Questions.Select(question => question.Id).Distinct().Count() != Questions.Count)
            throw new InvalidDataException("Add 1 to 50 distinct questionnaire questions.");

        foreach (var question in Questions)
        {
            if (string.IsNullOrWhiteSpace(question.Prompt) || question.Prompt.Length > 500)
                throw new InvalidDataException("Each question needs a prompt of up to 500 characters.");
            if (question.Choices is null || question.Choices.Count is 1 or > 12 ||
                question.Choices.Any(choice => string.IsNullOrWhiteSpace(choice) || choice.Length > 160) ||
                question.Choices.Distinct(StringComparer.OrdinalIgnoreCase).Count() != question.Choices.Count)
                throw new InvalidDataException("A multiple-choice question needs 2 to 12 distinct options, up to 160 characters each.");
            if (question.AttentionAnswer < 0 || question.AttentionAnswer > question.Choices.Count ||
                (question.AttentionAnswer > 0 && !question.Required))
                throw new InvalidDataException("An attention check must be required and use the number of an existing answer option.");
        }
    }
}

public enum QuestionnairePresentation
{
    AppNotification,
    SystemNotification,
    Window,
    FullScreen
}

public sealed record QuestionnaireQuestion(Guid Id, string Prompt, bool Required, IReadOnlyList<string> Choices, int AttentionAnswer);
