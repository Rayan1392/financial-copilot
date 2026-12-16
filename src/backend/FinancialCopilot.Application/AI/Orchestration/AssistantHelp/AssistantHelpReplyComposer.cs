namespace FinancialCopilot.Application.AI.Orchestration;

public sealed record AssistantHelpReply(string Text, IReadOnlyCollection<SuggestedAction> Actions);

public interface IAssistantHelpReplyComposer
{
    /// <summary>The greeting and introduction reply.</summary>
    AssistantHelpReply Compose(string replyLanguage);

    /// <summary>
    /// Change «capability-questions»: a Persian "what can I ask" question gets the whole visible catalog by topic;
    /// every other intent, and English, gets <see cref="Compose(string)"/>.
    /// </summary>
    AssistantHelpReply Compose(string replyLanguage, AssistantHelpIntent intent);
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

    /// <summary>The action that opens the question catalog on the web (change «capability-questions»).</summary>
    public const string OpenCatalogActionId = ActionIdPrefix + "open-catalog";

    public const string OpenCatalogLabel = "همهٔ پرسش‌ها";

    private const string CatalogClosingFa = "برای پرسیدن، روی یکی از نمونه‌ها بزنید یا نام نماد را جای «نماد» بنویسید.";

    private const string ExperimentalMarkFa = " (آزمایشی)";

    private const string IntroductionEn =
        "Hello! I am Sapio, your market assistant. I can show monthly sales, quarterly reports, balance sheets and product sales mix for listed companies. For example, ask:";

    private const string EmptyCatalogFa =
        "سلام! من ساپیو، دستیار هوشمند بازار سرمایه هستم. پرسش خود را دربارهٔ نمادهای بورسی بنویسید.";

    private sealed record Sample(AskableQuestion Question, string Label, string Message);

    public AssistantHelpReply Compose(string replyLanguage, AssistantHelpIntent intent)
    {
        if (intent != AssistantHelpIntent.CapabilityQuestion ||
            !string.Equals(replyLanguage, "fa", StringComparison.OrdinalIgnoreCase))
            return Compose(replyLanguage);

        var view = catalog.Read();
        var samples = PersianSamples(view);
        if (samples.Count == 0)
            return Compose(replyLanguage);

        var lines = new List<string>
        {
            $"الان به {AskableQuestionRules.PersianDigits(view.QuestionCount)} پرسش در {AskableQuestionRules.PersianDigits(view.TopicCount)} موضوع پاسخ می‌دهم:"
        };
        foreach (var topic in view.Topics)
        {
            lines.Add(string.Empty);
            lines.Add(topic.Topic.Title + (topic.Topic.ExperimentalNote is null ? string.Empty : ExperimentalMarkFa));
            lines.AddRange(topic.Questions.Select(item => $"• {CatalogRow(item.Question)}"));
        }

        lines.Add(string.Empty);
        lines.Add(CatalogClosingFa);
        var actions = SampleActions(samples)
            .Prepend(new SuggestedAction(
                OpenCatalogActionId,
                SuggestedActionKind.OpenQuestionCatalog,
                OpenCatalogLabel,
                OpenCatalogLabel,
                AssistantHelpCapability.Code,
                new Dictionary<string, string>(StringComparer.Ordinal),
                AssistantHelpCapability.RelevanceReason,
                registry.Version))
            .ToArray();
        return new AssistantHelpReply(string.Join("\n", lines), actions);
    }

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
        return new AssistantHelpReply(text, SampleActions(samples));
    }

    private SuggestedAction[] SampleActions(IReadOnlyList<Sample> samples) =>
        samples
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

    /// <summary>A catalog row as the web catalog shows it: the slot named by its kind, in guillemets.</summary>
    private static string CatalogRow(AskableQuestion question)
    {
        var label = question.Slot switch
        {
            AskableQuestionSlot.Symbol or AskableQuestionSlot.Hedge => "«نماد»",
            AskableQuestionSlot.Fund => "«صندوق»",
            AskableQuestionSlot.Contract => "«قرارداد»",
            _ => string.Empty
        };
        return question.Display.Replace(AskableQuestionRules.SlotToken, label, StringComparison.Ordinal);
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
