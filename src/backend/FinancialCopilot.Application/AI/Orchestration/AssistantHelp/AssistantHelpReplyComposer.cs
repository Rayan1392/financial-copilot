namespace FinancialCopilot.Application.AI.Orchestration;

public sealed record AssistantHelpReply(string Text, IReadOnlyCollection<SuggestedAction> Actions);

public interface IAssistantHelpReplyComposer
{
    AssistantHelpReply Compose(string replyLanguage);
}

/// <summary>
/// The assistant help text and its suggested actions. The sample questions come from the askable question catalog
/// (Feature 183): one per listed topic in Persian, and the questions that have an English wording in English.
/// </summary>
public sealed class AssistantHelpReplyComposer(
    IAskableQuestionCatalog catalog,
    IConversationalCapabilityRegistry registry) : IAssistantHelpReplyComposer
{
    public const string ActionIdPrefix = "assistant_help:";

    private const string IntroductionEn =
        "Hello! I am Sapio, your market assistant. I can show monthly sales, quarterly reports, balance sheets and product sales mix for listed companies. For example, ask:";

    private const string EmptyCatalogFa =
        "سلام! من ساپیو، دستیار هوشمند بازار سرمایه هستم. پرسش خود را دربارهٔ نمادهای بورسی بنویسید.";

    private sealed record Sample(AskableQuestion Question, string Label, string Message);

    public AssistantHelpReply Compose(string replyLanguage)
    {
        var persian = string.Equals(replyLanguage, "fa", StringComparison.OrdinalIgnoreCase);
        var view = catalog.Read();
        var samples = persian ? PersianSamples(view) : EnglishSamples(view);
        var introduction = !persian
            ? IntroductionEn
            : samples.Count == 0
                ? EmptyCatalogFa
                : $"سلام! من ساپیو، دستیار هوشمند بازار سرمایه هستم. الان به {AskableQuestionRules.PersianDigits(view.QuestionCount)} پرسش در {AskableQuestionRules.PersianDigits(view.TopicCount)} موضوع پاسخ می‌دهم. برای نمونه بپرسید:";
        var text = string.Join("\n", new[] { introduction }.Concat(samples.Select(sample => $"• {sample.Message}")));
        var actions = samples
            .Select(sample => new SuggestedAction(
                ActionIdPrefix + sample.Question.Id,
                SuggestedActionKind.ShowCapabilityHelp,
                sample.Label,
                sample.Message,
                sample.Question.CapabilityCode,
                new Dictionary<string, string>(StringComparer.Ordinal),
                AssistantHelpCapability.RelevanceReason,
                registry.Version))
            .ToArray();
        return new AssistantHelpReply(text, actions);
    }

    /// <summary>The first listed question of each topic, asked with its example.</summary>
    private static IReadOnlyList<Sample> PersianSamples(AskableQuestionCatalogView view) =>
        view.Topics
            .Select(topic => topic.Questions[0].Question)
            .Select(question => new Sample(question, question.DisplayExample(), question.AskExample()))
            .ToArray();

    private static IReadOnlyList<Sample> EnglishSamples(AskableQuestionCatalogView view) =>
        view.Topics
            .SelectMany(topic => topic.Questions)
            .Select(item => item.Question)
            .Where(question => question.EnglishQuestion is not null)
            .Select(question => new Sample(question, question.EnglishLabel!, question.AskExampleInEnglish()!))
            .ToArray();
}
