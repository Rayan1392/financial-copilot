using FinancialCopilot.Application.AI.Orchestration;

namespace FinancialCopilot.Application.Telegram;

/// <summary>One item of the bot's command menu. The command is Latin; the description is what the user reads.</summary>
public sealed record TelegramBotCommand(string Command, string Description);

/// <summary>
/// The command menu the gateway registers for private chats (Feature 183). Registering replaces the whole menu, so
/// this list is its only owner.
/// </summary>
public static class TelegramBotCommandMenu
{
    public const string AskCommand = "ask";

    public static IReadOnlyList<TelegramBotCommand> Commands { get; } =
    [
        new(AskCommand, "از ساپیو چه می‌توانم بپرسم؟"),
        new("credits", "اعتبار من")
    ];
}

public enum AskableQuestionCallbackKind
{
    Topic,
    Question
}

/// <summary>
/// Callback data of the askable question buttons: <c>ask.t.v1:{topicId}</c> and <c>ask.q.v1:{questionId}</c>. The ids
/// are catalog ids (ASCII, at most 40 characters), so the data stays under Telegram's 64-byte limit and names nothing
/// but a catalog entry.
/// </summary>
public static class AskableQuestionCallbacks
{
    public const string TopicPrefix = "ask.t.v1:";
    public const string QuestionPrefix = "ask.q.v1:";

    public static string ForTopic(string topicId) => TopicPrefix + topicId;

    public static string ForQuestion(string questionId) => QuestionPrefix + questionId;

    /// <summary>A question button runs a full answer, so the gateway acknowledges it before the primary call.</summary>
    public static bool IsQuestionAction(string? data) =>
        TryParse(data, out var kind, out _) && kind == AskableQuestionCallbackKind.Question;

    public static bool TryParse(string? data, out AskableQuestionCallbackKind kind, out string id)
    {
        kind = default;
        id = string.Empty;
        var value = data?.Trim();
        if (string.IsNullOrEmpty(value)) return false;

        string prefix;
        if (value.StartsWith(TopicPrefix, StringComparison.Ordinal))
        {
            kind = AskableQuestionCallbackKind.Topic;
            prefix = TopicPrefix;
        }
        else if (value.StartsWith(QuestionPrefix, StringComparison.Ordinal))
        {
            kind = AskableQuestionCallbackKind.Question;
            prefix = QuestionPrefix;
        }
        else
        {
            return false;
        }

        var candidate = value[prefix.Length..];
        if (!AskableQuestionRules.IsValidId(candidate)) return false;
        id = candidate;
        return true;
    }
}

public sealed record TelegramAskableMessage(string Text, IReadOnlyList<TelegramAssistantAction> Actions);

/// <summary>The Telegram texts and buttons of the askable question catalog (Feature 183).</summary>
public static class TelegramAskableQuestionMessages
{
    public const string TopicHint = "روی یک نمونه بزنید، یا همین پرسش را با نماد خودتان بنویسید.";
    public const string LinkLine = "برای گرفتن پاسخ، حساب تلگرام خود را از داخل ساپیو وصل کنید.";

    /// <summary>Feature 200: shown under `/start` and `/help` while Mini App sign-in is switched on.</summary>
    public const string MiniAppLine =
        "ساپیو را کامل داخل تلگرام هم باز کنید: دکمهٔ «باز کردن ساپیو» کنار کادر پیام، یا «Open App» در صفحهٔ ربات.";
    public const string NotListed = "این پرسش دیگر در فهرست نیست. برای فهرست تازه /ask را بفرستید.";
    public const string EmptyCatalog = "پرسش خود را دربارهٔ نمادهای بورسی همین‌جا بنویسید.";
    public const string NewMark = " · تازه";

    /// <summary>
    /// The answer to <c>/ask</c>, <c>/start</c> and <c>/help</c>: the size of the catalog and one button per topic.
    /// Feature 186: the Sapio guide line follows when a guide address is configured; without one the text is unchanged.
    /// Feature 192: the support channels line comes before the guide line.
    /// </summary>
    public static TelegramAskableMessage Catalog(
        AskableQuestionCatalogView view,
        bool linked,
        string? guideUrl = null,
        bool miniAppEnabled = false)
    {
        var text = view.TopicCount == 0
            ? EmptyCatalog
            : $"الان به {AskableQuestionRules.PersianDigits(view.QuestionCount)} پرسش در {AskableQuestionRules.PersianDigits(view.TopicCount)} موضوع پاسخ می‌دهم. یک موضوع را انتخاب کنید، یا پرسش‌تان را همین‌جا بنویسید.";
        var actions = view.Topics
            .Select(topic => new TelegramAssistantAction(
                topic.Topic.Title + (topic.IsNew ? NewMark : string.Empty),
                AskableQuestionCallbacks.ForTopic(topic.Topic.Id)))
            .ToArray();
        return new TelegramAskableMessage(
            FinancialCopilot.Application.AI.ProductGuide.ProductGuideReplyComposer.WithLink(
                $"{WithLinkLine(text, linked)}{(miniAppEnabled ? $"\n\n{MiniAppLine}" : string.Empty)}\n\n{FinancialCopilot.Application.AI.ProductGuide.SupportChannels.TelegramLine}",
                guideUrl),
            actions);
    }

    /// <summary>The questions of one topic, each with its example; null when the topic is not listed.</summary>
    public static TelegramAskableMessage? Topic(AskableQuestionCatalogView view, string topicId, bool linked)
    {
        if (view.FindTopic(topicId) is not { } topic) return null;
        var actions = topic.Questions
            .Select(item => new TelegramAssistantAction(
                item.Question.DisplayExample(),
                AskableQuestionCallbacks.ForQuestion(item.Question.Id)))
            .ToArray();
        return new TelegramAskableMessage(WithLinkLine($"{topic.Topic.Title}\n{TopicHint}", linked), actions);
    }

    private static string WithLinkLine(string text, bool linked) => linked ? text : $"{text}\n\n{LinkLine}";
}
