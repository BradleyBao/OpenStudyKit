using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenStudyKit;

namespace Studio.ViewModels;

public partial class MainViewModel
{
    public ObservableCollection<QuestionnaireQuestionEditor> QuestionnaireQuestions { get; } = [];
    [ObservableProperty] public partial bool QuestionnaireEnabled { get; set; }
    [ObservableProperty] public partial string QuestionnaireTitle { get; set; } = "";
    [ObservableProperty] public partial bool QuestionnaireRandomOrder { get; set; }
    [ObservableProperty] public partial decimal QuestionnaireInterval { get; set; } = 30;
    [ObservableProperty] public partial string QuestionnaireApp { get; set; } = "";
    [ObservableProperty] public partial decimal QuestionnaireAppMinutes { get; set; }
    [ObservableProperty] public partial decimal QuestionnaireSnooze { get; set; } = 5;
    [ObservableProperty] public partial int QuestionnairePresentationIndex { get; set; }
    [ObservableProperty] public partial bool QuestionnaireUsesLink { get; set; }
    [ObservableProperty] public partial string QuestionnaireLink { get; set; } = "";
    [ObservableProperty] public partial decimal QuestionnaireActionDelay { get; set; } = 5;

    [RelayCommand]
    private void AddQuestion() => QuestionnaireQuestions.Add(new QuestionnaireQuestionEditor());

    [RelayCommand]
    private void RemoveQuestion(QuestionnaireQuestionEditor? question)
    {
        if (question is not null) QuestionnaireQuestions.Remove(question);
    }

    [RelayCommand]
    private void MoveQuestionUp(QuestionnaireQuestionEditor? question)
    {
        if (question is null) return;
        var index = QuestionnaireQuestions.IndexOf(question);
        if (index > 0) QuestionnaireQuestions.Move(index, index - 1);
    }

    private QuestionnaireDefinition? BuildQuestionnaire() => !QuestionnaireEnabled ? null : new QuestionnaireDefinition(
        (QuestionnaireTitle ?? "").Trim(), QuestionnaireRandomOrder, (int)QuestionnaireInterval, (QuestionnaireApp ?? "").Trim(),
        (int)QuestionnaireAppMinutes, (int)QuestionnaireSnooze,
        QuestionnaireUsesLink ? [] : QuestionnaireQuestions.Select(question => question.ToQuestion()).ToArray())
        {
            Presentation = (QuestionnairePresentation)QuestionnairePresentationIndex,
            ExternalUrl = QuestionnaireUsesLink ? (QuestionnaireLink ?? "").Trim() : null,
            ActionDelaySeconds = (int)QuestionnaireActionDelay
        };

    private string QuestionnaireValidationError()
    {
        if (!QuestionnaireEnabled) return "";
        if (QuestionnaireActionDelay != decimal.Truncate(QuestionnaireActionDelay))
            return "Enter a whole number of countdown seconds.";
        if (QuestionnaireInterval != decimal.Truncate(QuestionnaireInterval) ||
            QuestionnaireAppMinutes != decimal.Truncate(QuestionnaireAppMinutes) ||
            QuestionnaireSnooze != decimal.Truncate(QuestionnaireSnooze) ||
            (!QuestionnaireUsesLink && QuestionnaireQuestions.Any(question => question.AttentionAnswer != decimal.Truncate(question.AttentionAnswer))))
            return "Enter whole minutes and whole answer option numbers.";
        try
        {
            BuildQuestionnaire()!.Validate();
            return "";
        }
        catch (InvalidDataException error) { return error.Message; }
    }

    private void LoadQuestionnaire(QuestionnaireDefinition? questionnaire)
    {
        QuestionnaireEnabled = questionnaire is not null;
        QuestionnaireTitle = questionnaire?.Title ?? "";
        QuestionnaireRandomOrder = questionnaire?.RandomOrder ?? false;
        QuestionnaireInterval = questionnaire?.IntervalMinutes ?? 30;
        QuestionnaireApp = questionnaire?.ForegroundApp ?? "";
        QuestionnaireAppMinutes = questionnaire?.ForegroundMinutes ?? 0;
        QuestionnaireSnooze = questionnaire?.SnoozeMinutes ?? 5;
        QuestionnaireUsesLink = questionnaire?.ExternalUrl is not null;
        QuestionnaireLink = questionnaire?.ExternalUrl ?? "";
        QuestionnaireActionDelay = questionnaire?.ActionDelaySeconds ?? 5;
        QuestionnairePresentationIndex = (int)(questionnaire?.Presentation ?? QuestionnairePresentation.AppNotification);
        QuestionnaireQuestions.Clear();
        foreach (var question in questionnaire?.Questions ?? [])
            QuestionnaireQuestions.Add(new QuestionnaireQuestionEditor(question));
    }
}

public partial class QuestionnaireQuestionEditor : ObservableObject
{
    private readonly Guid _id = Guid.NewGuid();

    public QuestionnaireQuestionEditor() { }

    public QuestionnaireQuestionEditor(QuestionnaireQuestion question)
    {
        _id = question.Id;
        Prompt = question.Prompt;
        IsRequired = question.Required;
        Choices = string.Join("\n", question.Choices);
        AttentionAnswer = question.AttentionAnswer;
    }

    [ObservableProperty] public partial string Prompt { get; set; } = "";
    [ObservableProperty] public partial bool IsRequired { get; set; } = true;
    [ObservableProperty] public partial string Choices { get; set; } = "";
    [ObservableProperty] public partial decimal AttentionAnswer { get; set; }

    public QuestionnaireQuestion ToQuestion() => new(_id, (Prompt ?? "").Trim(), IsRequired,
        (Choices ?? "").Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        (int)AttentionAnswer);
}
