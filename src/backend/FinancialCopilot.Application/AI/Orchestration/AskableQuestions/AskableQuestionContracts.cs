namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>What a catalog question needs from the user before it can be asked (Feature 183).</summary>
public enum AskableQuestionSlot
{
    None,
    Symbol,
    Fund,
    Contract,
    /// <summary>
    /// A symbol slot for the protective put hedge (change hedge-input-form): the web and phone clients open the hedge
    /// form (underlying with puts + share count or amount) instead of the symbol picker. Telegram and the help reply use
    /// the example like any slot.
    /// </summary>
    Hedge
}

/// <summary>A switch a question follows on top of its capability's availability.</summary>
public enum AskableQuestionGate
{
    None,
    /// <summary><c>OptionAnswers:StarterCardEnabled</c>: hides option questions from discovery (OQ-350).</summary>
    OptionStarterCard,
    /// <summary>The Feature 161 cash flow routing scope.</summary>
    CashFlowScope
}

/// <summary>A group of askable questions. The id is stable and never reused.</summary>
public sealed record AskableTopic
{
    public AskableTopic(string id, string title, int order, string? experimentalNote = null)
    {
        AskableQuestionRules.RequireId(id, nameof(id));
        if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("A topic needs a title.", nameof(title));
        if (experimentalNote is not null && string.IsNullOrWhiteSpace(experimentalNote))
            throw new ArgumentException($"Topic '{id}': an experimental topic needs a note that says why.", nameof(experimentalNote));
        Id = id;
        Title = title;
        Order = order;
        ExperimentalNote = experimentalNote?.Trim();
    }

    public string Id { get; }
    public string Title { get; }
    public int Order { get; }

    /// <summary>
    /// Set while the topic's answers are still partial, shown as «آزمایشی» with this note (change
    /// funds-experimental-mark); null once the topic is complete.
    /// </summary>
    public string? ExperimentalNote { get; }

    public bool IsExperimental => ExperimentalNote is not null;
}

/// <summary>
/// One question the assistant answers, as shown and as sent. <see cref="Display"/> and <see cref="Question"/> hold
/// <see cref="AskableQuestionRules.SlotToken"/> exactly once when the question has a slot, and never otherwise.
/// </summary>
public sealed record AskableQuestion
{
    public AskableQuestion(
        string id,
        string topicId,
        string capabilityCode,
        string display,
        string? question = null,
        AskableQuestionSlot slot = AskableQuestionSlot.None,
        string? example = null,
        string? detail = null,
        bool isFixedExample = false,
        bool v2Only = false,
        AskableQuestionGate gate = AskableQuestionGate.None,
        DateOnly? addedOn = null,
        string? englishLabel = null,
        string? englishQuestion = null)
    {
        AskableQuestionRules.RequireId(id, nameof(id));
        AskableQuestionRules.RequireId(topicId, nameof(topicId));
        if (string.IsNullOrWhiteSpace(capabilityCode))
            throw new ArgumentException($"Question '{id}' needs a capability code.", nameof(capabilityCode));
        question ??= display;
        var hasSlot = slot != AskableQuestionSlot.None;
        foreach (var text in new[] { display, question, englishQuestion })
        {
            if (text is null) continue;
            if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException($"Question '{id}' has an empty text.");
            if (AskableQuestionRules.CountSlotTokens(text) != (hasSlot ? 1 : 0))
                throw new ArgumentException($"Question '{id}': the text '{text}' does not match its slot kind '{slot}'.");
        }

        if (hasSlot == string.IsNullOrWhiteSpace(example))
            throw new ArgumentException($"Question '{id}': a question has an example exactly when it has a slot.", nameof(example));
        if (isFixedExample && hasSlot)
            throw new ArgumentException($"Question '{id}': a fixed example names its symbol and has no slot.", nameof(isFixedExample));
        if ((englishLabel is null) != (englishQuestion is null))
            throw new ArgumentException($"Question '{id}': the English label and question come together.", nameof(englishLabel));

        Id = id;
        TopicId = topicId;
        CapabilityCode = capabilityCode;
        Display = display;
        Question = question;
        Slot = slot;
        Example = hasSlot ? example!.Trim() : null;
        Detail = string.IsNullOrWhiteSpace(detail) ? null : detail;
        IsFixedExample = isFixedExample;
        V2Only = v2Only;
        Gate = gate;
        AddedOn = addedOn;
        EnglishLabel = englishLabel;
        EnglishQuestion = englishQuestion;
    }

    public string Id { get; }
    public string TopicId { get; }
    /// <summary>The registry code of the capability that answers the question.</summary>
    public string CapabilityCode { get; }
    /// <summary>The short text on the row.</summary>
    public string Display { get; }
    /// <summary>The exact text sent to the assistant; the only owner of the wording.</summary>
    public string Question { get; }
    public AskableQuestionSlot Slot { get; }
    /// <summary>The slot value used wherever no picker exists (Telegram, the help reply).</summary>
    public string? Example { get; }
    public string? Detail { get; }
    /// <summary>The question works for the one symbol it names; shown as «نمونه».</summary>
    public bool IsFixedExample { get; }
    /// <summary>Answered on the V2 path only, so it is listed only while that path is active.</summary>
    public bool V2Only { get; }
    public AskableQuestionGate Gate { get; }
    /// <summary>Release date; the question is «تازه» for <see cref="AskableQuestionRules.NewForDays"/> days from it.</summary>
    public DateOnly? AddedOn { get; }
    public string? EnglishLabel { get; }
    public string? EnglishQuestion { get; }

    /// <summary>The question for a slot value; the value is ignored when the question has no slot.</summary>
    public string Ask(string value) => Fill(Question, value);

    public string AskExample() => Fill(Question, Example);

    public string DisplayExample() => Fill(Display, Example);

    public string? AskExampleInEnglish() => EnglishQuestion is null ? null : Fill(EnglishQuestion, Example);

    private static string Fill(string text, string? value) =>
        text.Replace(AskableQuestionRules.SlotToken, value?.Trim() ?? string.Empty, StringComparison.Ordinal);
}

public static class AskableQuestionRules
{
    /// <summary>Marks the slot in a question text. Clients replace it with the chosen value.</summary>
    public const string SlotToken = "{slot}";

    public const int MaxIdLength = 40;

    /// <summary>Feature 213 (OQ-577): «تازه» lasts 14 days (was 30, OQ-349).</summary>
    public const int NewForDays = 14;

    /// <summary>Feature 213 (OQ-577): at most this many topics carry «تازه», so the mark still singles something out.</summary>
    public const int MaxNewTopics = 2;

    public static bool IsValidId(string? id) =>
        !string.IsNullOrEmpty(id) &&
        id.Length <= MaxIdLength &&
        id.All(character => character is >= 'a' and <= 'z' or >= '0' and <= '9' or '-') &&
        id[0] != '-' && id[^1] != '-';

    /// <summary>A count in Persian digits, for the Persian texts that name the catalog's size.</summary>
    public static string PersianDigits(int value) =>
        string.Concat(value.ToString(System.Globalization.CultureInfo.InvariantCulture)
            .Select(character => character is >= '0' and <= '9' ? "۰۱۲۳۴۵۶۷۸۹"[character - '0'] : character));

    internal static void RequireId(string id, string parameter)
    {
        if (!IsValidId(id))
            throw new ArgumentException(
                $"'{id}' is not a catalog id: lower-case ASCII letters, digits and '-', at most {MaxIdLength} characters.", parameter);
    }

    internal static int CountSlotTokens(string text)
    {
        var count = 0;
        for (var index = text.IndexOf(SlotToken, StringComparison.Ordinal); index >= 0;
             index = text.IndexOf(SlotToken, index + SlotToken.Length, StringComparison.Ordinal))
            count++;
        return count;
    }
}

public sealed record AskableQuestionView(AskableQuestion Question, bool IsNew);

public sealed record AskableTopicView(AskableTopic Topic, bool IsNew, IReadOnlyList<AskableQuestionView> Questions);

/// <summary>The questions that can be answered right now, in display order.</summary>
public sealed record AskableQuestionCatalogView(IReadOnlyList<AskableTopicView> Topics)
{
    public static AskableQuestionCatalogView Empty { get; } = new([]);

    public int TopicCount => Topics.Count;
    public int QuestionCount => Topics.Sum(topic => topic.Questions.Count);
    public int NewQuestionCount => Topics.Sum(topic => topic.Questions.Count(question => question.IsNew));

    public AskableTopicView? FindTopic(string? topicId) =>
        Topics.FirstOrDefault(topic => string.Equals(topic.Topic.Id, topicId, StringComparison.Ordinal));

    public AskableQuestion? FindQuestion(string? questionId) =>
        Topics.SelectMany(topic => topic.Questions)
            .FirstOrDefault(question => string.Equals(question.Question.Id, questionId, StringComparison.Ordinal))?.Question;
}

/// <summary>
/// The single owner of "what can I ask?" (Feature 183): read by the web and phone pages, the Telegram bot and the
/// assistant help reply.
/// </summary>
public interface IAskableQuestionCatalog
{
    AskableQuestionCatalogView Read();
}
