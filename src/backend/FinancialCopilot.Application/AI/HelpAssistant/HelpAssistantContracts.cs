using System.Globalization;
using System.Text;

namespace FinancialCopilot.Application.AI.HelpAssistant;

/// <summary>What the model says the question was (Feature 194 FR-4).</summary>
public enum HelpDisposition
{
    Answered,
    NotInGuide,
    AskMainChat,
    OffTopic
}

/// <summary>How a request ended; stored with the interaction and logged.</summary>
public static class HelpOutcomes
{
    public const string Answered = "answered";
    public const string DailyLimit = "daily_limit";
    public const string GlobalLimit = "global_limit";
    public const string BreakerOpen = "breaker_open";
    public const string Timeout = "timeout";
    public const string ModelFailed = "model_failed";
    public const string InvalidOutput = "invalid_output";

    /// <summary>A starter question answered with its curated text, without the model (change fixed-starter-answers).</summary>
    public const string FixedAnswer = "fixed_answer";

    /// <summary>Outcomes that gave the asker a real answer: kept as conversation history and counted as answers.</summary>
    public static readonly string[] Answers = [Answered, FixedAnswer];
}

public enum HelpRole
{
    User,
    Assistant
}

/// <summary>One earlier message of the helper conversation, as the browser sent it back.</summary>
public sealed record HelpTurn(HelpRole Role, string Text);

/// <summary>
/// The user's question after input hygiene (FR-6): control and zero-width characters removed, trimmed, length capped.
/// </summary>
public sealed record HelpQuestion
{
    private HelpQuestion(string text) => Text = text;

    public string Text { get; }

    /// <summary>Null when the question is empty or longer than <paramref name="maxLength"/> after cleaning.</summary>
    public static HelpQuestion? TryCreate(string? raw, int maxLength)
    {
        var text = HelpText.Clean(raw);
        return text.Length == 0 || text.Length > maxLength ? null : new HelpQuestion(text);
    }
}

/// <summary>The conversation so far, capped by count and characters; the newest turns are kept.</summary>
public sealed record HelpHistory(IReadOnlyList<HelpTurn> Turns)
{
    public static HelpHistory Empty { get; } = new([]);

    public static HelpHistory From(IEnumerable<HelpTurn>? turns, int maxMessages, int maxChars)
    {
        if (turns is null || maxMessages <= 0 || maxChars <= 0)
            return Empty;
        var cleaned = turns
            .Where(turn => turn is not null && Enum.IsDefined(turn.Role))
            .Select(turn => turn with { Text = HelpText.Clean(turn.Text) })
            .Where(turn => turn.Text.Length > 0)
            .ToList();
        var kept = new List<HelpTurn>();
        var chars = 0;
        for (var index = cleaned.Count - 1; index >= 0 && kept.Count < maxMessages; index--)
        {
            var turn = cleaned[index];
            if (chars + turn.Text.Length > maxChars)
                break;
            chars += turn.Text.Length;
            kept.Add(turn);
        }

        kept.Reverse();
        // A conversation the model reads starts with the user.
        while (kept.Count > 0 && kept[0].Role != HelpRole.User)
            kept.RemoveAt(0);
        return new HelpHistory(kept);
    }
}

internal static class HelpText
{
    public static string Clean(string? raw)
    {
        if (string.IsNullOrEmpty(raw))
            return string.Empty;
        var text = new StringBuilder(raw.Length);
        foreach (var character in raw)
        {
            if (character is '\n' or '\t')
            {
                text.Append(character == '\t' ? ' ' : '\n');
                continue;
            }

            var category = CharUnicodeInfo.GetUnicodeCategory(character);
            // ZWNJ (U+200C) is part of Persian spelling and stays; other format characters (zero-width, bidi) go.
            if (category == UnicodeCategory.Control || (category == UnicodeCategory.Format && character != '‌'))
                continue;
            text.Append(character);
        }

        return text.ToString().Trim();
    }
}

/// <summary>A page the answer may link to.</summary>
public sealed record HelpLink(string Label, string Path);

/// <summary>The validated answer of the model.</summary>
public sealed record HelpAnswer(HelpDisposition Disposition, string Text, IReadOnlyList<string> PagePaths);

/// <summary>The documentation the helper answers from (FR-9): plain text, the routes it names, and a version hash.</summary>
public sealed record HelpCorpusView(string Text, IReadOnlyDictionary<string, string> RouteLabels, string Hash)
{
    public bool IsKnownRoute(string path) => RouteLabels.ContainsKey(path);
}

public interface IHelpCorpus
{
    HelpCorpusView Read();
}

/// <summary>Which configured model a call goes to.</summary>
public enum HelpModelTarget
{
    Primary,
    Fallback
}

public sealed record HelpPromptMessage(HelpRole? Role, string Text)
{
    /// <summary>Null role = the system message.</summary>
    public bool IsSystem => Role is null;
}

public sealed record HelpModelUsage(int InputTokens, int CachedInputTokens, int OutputTokens);

/// <summary>The raw model output plus who answered and what it cost.</summary>
public sealed record HelpModelReply(string Provider, string Model, string Content, HelpModelUsage Usage);

/// <summary>
/// Port of the help assistant's model (Feature 194): one Chat Completions call, no tools. Implementations throw
/// <see cref="HelpModelException"/> for every failure.
/// </summary>
public interface IHelpAssistantModel
{
    Task<HelpModelReply> CompleteAsync(HelpModelTarget target, IReadOnlyList<HelpPromptMessage> messages, CancellationToken cancellationToken);
}

/// <summary>
/// A failed model call. <see cref="Retryable"/> (timeout, 429, 5xx, network) lets the use case try the fallback once;
/// a 4xx or an unreadable answer does not.
/// </summary>
public sealed class HelpModelException(string reason, bool retryable, Exception? inner = null, bool quickRefusal = false)
    : Exception($"Help assistant model call failed: {reason}", inner)
{
    public string Reason { get; } = reason;
    public bool Retryable { get; } = retryable;

    /// <summary>
    /// A fast refusal that a repeat of the same call often passes (BUG-136: OpenAI answers some calls from the
    /// production IP with 403 unsupported_country_region_territory and the same call moments later with 200). The same
    /// target is asked again up to <see cref="HelpAssistantOptions.QuickRefusalRetries"/> times before any fallback.
    /// </summary>
    public bool QuickRefusal { get; } = quickRefusal;
}

/// <summary>
/// BUG-171: the limits of one <see cref="HelpModelCalls"/> run. <paramref name="Total"/> covers every attempt; a
/// first-byte timeout is repeated only while a full <paramref name="FirstByte"/> wait still fits in what is left.
/// </summary>
public sealed record HelpCallLimits(TimeSpan Total, TimeSpan FirstByte, int QuickRefusalRetries, int SilentRetries);

/// <summary>Failure reasons of a model call that ran out of time (BUG-171 splits the old single "timeout").</summary>
public static class HelpTimeoutReasons
{
    /// <summary>No event of the answer arrived in time: the path (tunnel, network) or the provider is stuck.</summary>
    public const string FirstByte = "timeout_first_byte";

    /// <summary>The answer started and then stopped for too long.</summary>
    public const string Idle = "timeout_idle";

    /// <summary>The question's whole time budget ran out.</summary>
    public const string Total = "timeout_total";

    public static bool IsTimeout(string? reason) =>
        reason is not null && (reason == "timeout" || reason.StartsWith("timeout_", StringComparison.Ordinal));
}

/// <summary>
/// One model call, repeated on a quick refusal (bounded, short jittered pause) and, once, on a first-byte timeout
/// (BUG-171), all inside <see cref="HelpCallLimits.Total"/>; other failures pass through. The only owner of help-model
/// retries (Release It: retries in one layer).
/// </summary>
public static class HelpModelCalls
{
    public static async Task<HelpModelReply> CompleteAsync(
        IHelpAssistantModel model,
        HelpModelTarget target,
        IReadOnlyList<HelpPromptMessage> messages,
        HelpCallLimits limits,
        CancellationToken cancellationToken,
        HelpCallCounter? counter = null,
        TimeProvider? time = null)
    {
        time ??= TimeProvider.System;
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(limits.Total);
        var started = time.GetTimestamp();
        var quickRefusals = 0;
        var silences = 0;
        while (true)
        {
            try
            {
                counter?.Add();
                return await model.CompleteAsync(target, messages, budget.Token);
            }
            catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                throw new HelpModelException(HelpTimeoutReasons.Total, retryable: true, exception);
            }
            catch (HelpModelException exception) when (exception.QuickRefusal && quickRefusals < limits.QuickRefusalRetries)
            {
                quickRefusals++;
                await PauseAsync(budget.Token, cancellationToken);
            }
            catch (HelpModelException exception) when (exception.Reason == HelpTimeoutReasons.FirstByte &&
                                                        silences < limits.SilentRetries &&
                                                        limits.Total - time.GetElapsedTime(started) >= limits.FirstByte)
            {
                silences++;
            }
        }
    }

    private static async Task PauseAsync(CancellationToken budget, CancellationToken caller)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(200 + Random.Shared.Next(0, 300)), budget);
        }
        catch (OperationCanceledException exception) when (!caller.IsCancellationRequested)
        {
            throw new HelpModelException(HelpTimeoutReasons.Total, retryable: true, exception);
        }
    }
}

/// <summary>Counts the model calls made for one exchange (primary, retries and fallback), for the admin review page.</summary>
public sealed class HelpCallCounter
{
    public int Calls { get; private set; }

    internal void Add() => Calls++;
}

/// <summary>A stored helper exchange (FR-10; review columns from change 194/admin-review).</summary>
public sealed record HelpAssistantInteraction(
    Guid Id,
    DateTimeOffset CreatedAt,
    string Channel,
    string UserKeyHash,
    string Question,
    int HistoryCount,
    string Answer,
    HelpDisposition? Disposition,
    string Outcome,
    string? Provider,
    string? Model,
    bool UsedFallback,
    string CorpusHash,
    int InputTokens,
    int CachedInputTokens,
    int OutputTokens,
    long LatencyMilliseconds,
    Guid? UserId = null,
    IReadOnlyList<string>? PagePaths = null,
    int Attempts = 0,
    string? FailureReason = null,
    string? ConversationKey = null,
    long? SourceMessageId = null);

public interface IHelpAssistantInteractionLog
{
    Task AddAsync(HelpAssistantInteraction interaction, CancellationToken cancellationToken);

    /// <summary>False when the row does not exist or belongs to someone else.</summary>
    Task<bool> SetFeedbackAsync(Guid interactionId, string userKeyHash, bool helpful, CancellationToken cancellationToken);

    Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);

    /// <summary>Feature 197 FR-7: the stored exchange of a channel message, or null when it was never answered.</summary>
    Task<HelpAssistantInteraction?> FindBySourceAsync(string conversationKey, long sourceMessageId, CancellationToken cancellationToken);

    /// <summary>
    /// Feature 197 FR-8: answered exchanges of one conversation since <paramref name="since"/>, oldest first, at most
    /// <paramref name="maxExchanges"/> (the newest ones).
    /// </summary>
    Task<IReadOnlyList<HelpAssistantInteraction>> RecentAnsweredAsync(
        string conversationKey, DateTimeOffset since, int maxExchanges, CancellationToken cancellationToken);
}

/// <summary>Thrown by the log when the same channel message was stored by a concurrent request (unique index).</summary>
public sealed class HelpInteractionDuplicateException(Exception? inner = null)
    : Exception("The channel message already has a stored help exchange.", inner);

public static class HelpChannels
{
    public const string Web = "web";
    public const string Mobile = "mobile";

    /// <summary>Feature 197: the official support account on Telegram (Business bot).</summary>
    public const string TelegramSupport = "telegram-support";

    public static IReadOnlyList<string> All { get; } = [Web, Mobile, TelegramSupport];

    /// <summary>Website channels only; anything else is web. Telegram support is set by the use case, never by a body.</summary>
    public static string Normalize(string? channel) => channel == Mobile ? Mobile : Web;
}
