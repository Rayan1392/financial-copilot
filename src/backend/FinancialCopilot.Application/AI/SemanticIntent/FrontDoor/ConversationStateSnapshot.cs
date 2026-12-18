namespace FinancialCopilot.Application.AI.SemanticIntent.FrontDoor;

/// <summary>One earlier turn of the conversation: the question, the route that answered it and a short answer summary.</summary>
public sealed record EarlierTurn(string Question, string? Route, string? AnswerSummary);

/// <summary>
/// Feature 217 FR-5: what the reader knows about the conversation before this message. It holds <b>earlier</b> turns
/// only; the current turn's route and answer never enter it (safeguard S1). <see cref="AsOf"/> is the date the question
/// was asked, so relative dates resolve against that day, not the evaluation day.
/// </summary>
public sealed record ConversationStateSnapshot(
    DateOnly AsOf,
    IReadOnlyList<EarlierTurn> EarlierTurns,
    string? ActiveTask = null,
    IReadOnlyList<string>? ActiveSubjects = null,
    string? PendingClarification = null,
    bool IncompleteContext = false)
{
    public const int MaxEarlierTurns = 5;
    public const int MaxQuestionCharacters = 500;
    public const int MaxAnswerCharacters = 400;

    public static ConversationStateSnapshot Empty(DateOnly asOf) => new(asOf, []);

    /// <summary>The snapshot cut to its limits: the newest <see cref="MaxEarlierTurns"/> turns, long texts shortened.</summary>
    public ConversationStateSnapshot Bounded() => this with
    {
        EarlierTurns = EarlierTurns
            .TakeLast(MaxEarlierTurns)
            .Select(turn => new EarlierTurn(Cut(turn.Question, MaxQuestionCharacters)!, Cut(turn.Route, 80), Cut(turn.AnswerSummary, MaxAnswerCharacters)))
            .ToArray(),
        ActiveSubjects = ActiveSubjects?.Take(10).ToArray(),
        PendingClarification = Cut(PendingClarification, MaxAnswerCharacters)
    };

    /// <summary>The texts the reader may take evidence from besides the question (S2).</summary>
    public IEnumerable<string> EvidenceSources()
    {
        foreach (var turn in EarlierTurns)
        {
            yield return turn.Question;
            if (turn.AnswerSummary is { Length: > 0 } answer)
                yield return answer;
        }

        if (PendingClarification is { Length: > 0 } pending)
            yield return pending;
        foreach (var subject in ActiveSubjects ?? [])
            yield return subject;
    }

    private static string? Cut(string? text, int length) =>
        text is null ? null : text.Length <= length ? text : text[..length];
}
