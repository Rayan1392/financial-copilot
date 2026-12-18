using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace FinancialCopilot.Application.AI.HelpAssistant;

/// <summary>
/// Who asks the helper (Feature 197 FR-2): a signed-in Sapio user (web, mobile) or an anonymous conversation of another
/// channel such as Telegram support, identified only by its conversation key. Allowance, feedback and the stored key
/// hash are scoped by it.
/// </summary>
public sealed record HelpAsker
{
    private HelpAsker(Guid? userId, string? conversationKey)
    {
        UserId = userId;
        ConversationKey = conversationKey;
    }

    public Guid? UserId { get; }
    public string? ConversationKey { get; }
    public bool IsConversation => ConversationKey is not null;

    public static HelpAsker SignedIn(Guid userId) => new(userId, null);

    public static HelpAsker Conversation(string conversationKey) =>
        string.IsNullOrWhiteSpace(conversationKey)
            ? throw new ArgumentException("A conversation key is required.", nameof(conversationKey))
            : new HelpAsker(null, conversationKey.Trim());
}

/// <summary>
/// A question to the helper. <paramref name="SourceMessageId"/> is the channel's own message id (Telegram), stored so a
/// repeated message is never answered twice.
/// </summary>
public sealed record HelpAskRequest(
    HelpAsker Asker,
    string Channel,
    string? Question,
    IReadOnlyList<HelpTurn>? History,
    long? SourceMessageId = null)
{
    /// <summary>A signed-in user's question (web, mobile).</summary>
    public HelpAskRequest(Guid userId, string channel, string? question, IReadOnlyList<HelpTurn>? history)
        : this(HelpAsker.SignedIn(userId), channel, question, history)
    {
    }

    /// <summary>The signed-in user, if any; setting it makes the asker that user.</summary>
    public Guid? UserId
    {
        get => Asker.UserId;
        init => Asker = value is { } userId ? HelpAsker.SignedIn(userId) : Asker;
    }
}

/// <summary>What the helper answers (FR-4, FR-7). <see cref="Limit"/> is set when an allowance stopped the call.</summary>
public sealed record HelpAskResult(
    Guid InteractionId,
    string Answer,
    HelpDisposition? Disposition,
    IReadOnlyList<HelpLink> Links,
    int RemainingToday,
    string Outcome,
    string? Limit,
    string? Provider,
    string? Model,
    bool UsedFallback,
    HelpModelUsage Usage,
    long LatencyMilliseconds,
    string? FailureReason);

public sealed record HelpStatus(bool Enabled, int RemainingToday, IReadOnlyList<string> Starters);

public sealed class HelpQuestionRejectedException(string message) : Exception(message);

/// <summary>
/// Feature 194 use case «پرسش از دستیار راهنما»: checks the allowances, sends the documentation, the short history and
/// the question to the helper's own model in one call (fallback model once on a retryable failure), validates the
/// answer and stores the exchange. It knows nothing of the analysis chat: no routing, no capabilities, no tools, no
/// credits. It never throws for an expected failure; the reply then is a fixed text plus a link to the guide.
/// </summary>
public sealed class AskHelpAssistant(
    HelpAssistantOptions options,
    IHelpCorpus corpus,
    IHelpAssistantModel model,
    IHelpAssistantAllowance allowance,
    HelpAssistantBreaker breaker,
    IHelpAssistantInteractionLog log,
    TimeProvider? timeProvider = null)
{
    public const string GuidePath = "/guide";
    private readonly TimeProvider time = timeProvider ?? TimeProvider.System;

    /// <summary>The website switch (web, mobile).</summary>
    public bool Enabled => options.Enabled;

    public bool IsChannelEnabled(string channel) => options.IsChannelEnabled(channel);

    public HelpStatus Status(Guid userId) =>
        new(options.Enabled, options.Enabled ? allowance.Remaining(UserKey(userId), options.DailyLimitPerUser) : 0, Starters);

    /// <summary>A guest's status: whether the helper is on and its starter questions; no allowance.</summary>
    public HelpStatus GuestStatus() => new(options.Enabled, 0, Starters);

    /// <summary>The panel's starter chips (change fixed-starter-answers); none while the helper is off.</summary>
    private IReadOnlyList<string> Starters => options.Enabled ? HelpFixedAnswers.Starters : [];

    public async Task<HelpAskResult> AskAsync(HelpAskRequest request, CancellationToken cancellationToken)
    {
        var channel = ChannelOf(request);
        if (!options.IsChannelEnabled(channel))
            throw new InvalidOperationException($"The help assistant is switched off for channel {channel}.");
        var question = HelpQuestion.TryCreate(request.Question, options.MaxQuestionLength)
            ?? throw new HelpQuestionRejectedException(HelpAssistantTexts.InvalidQuestion);
        var history = HelpHistory.From(request.History, options.MaxHistoryMessages, options.MaxHistoryChars);
        var userKey = UserKey(request.Asker);
        var dailyLimit = options.DailyLimitFor(channel);
        var view = corpus.Read();
        var started = Stopwatch.GetTimestamp();

        // Change fixed-starter-answers: a starter question gets its curated text at once, with no allowance, breaker or model.
        if (HelpFixedAnswers.Match(question) is { } fixedAnswer)
            return await FinishAsync(request, channel, userKey, question, history, view, fixedAnswer.Answer,
                HelpDisposition.Answered, fixedAnswer.PagePaths, HelpOutcomes.FixedAnswer, null, null, null, false, Zero, started,
                null, 0, cancellationToken);

        var ticket = allowance.TryTake(userKey, dailyLimit, options.GlobalDailyLimit, out var limit);
        if (ticket is null)
        {
            var text = limit == HelpOutcomes.GlobalLimit ? HelpAssistantTexts.GlobalLimit : HelpAssistantTexts.DailyLimit;
            return await FinishAsync(request, channel, userKey, question, history, view, text, null, [GuidePath], limit!, limit,
                null, null, false, Zero, started, null, 0, cancellationToken);
        }

        var messages = HelpAssistantPrompt.Build(view, history, question, HelpChannelNotes.For(channel));
        var counter = new HelpCallCounter();
        var attempt = await CallAsync(messages, counter, cancellationToken);
        if (attempt.Reply is null)
        {
            allowance.Refund(ticket);
            // BUG-171: a timeout is a slow path, not a broken helper: say so and invite a retry.
            var failureText = attempt.Outcome == HelpOutcomes.Timeout ? HelpAssistantTexts.Slow : HelpAssistantTexts.Unavailable;
            return await FinishAsync(request, channel, userKey, question, history, view, failureText, null,
                [GuidePath], attempt.Outcome, null, attempt.Provider, attempt.Model, attempt.UsedFallback, Zero, started,
                attempt.Reason, counter.Calls, cancellationToken);
        }

        try
        {
            var answer = HelpAssistantPrompt.Parse(attempt.Reply.Content, view);
            return await FinishAsync(request, channel, userKey, question, history, view, answer.Text, answer.Disposition,
                answer.PagePaths, HelpOutcomes.Answered, null, attempt.Reply.Provider, attempt.Reply.Model,
                attempt.UsedFallback, attempt.Reply.Usage, started, null, counter.Calls, cancellationToken);
        }
        catch (HelpOutputException exception)
        {
            // The call was made and paid for: the unit is not given back.
            return await FinishAsync(request, channel, userKey, question, history, view, HelpAssistantTexts.Unavailable, null,
                [GuidePath], HelpOutcomes.InvalidOutput, null, attempt.Reply.Provider, attempt.Reply.Model,
                attempt.UsedFallback, attempt.Reply.Usage, started, exception.Reason, counter.Calls, cancellationToken);
        }
    }

    public Task<bool> FeedbackAsync(Guid userId, Guid interactionId, bool helpful, CancellationToken cancellationToken) =>
        log.SetFeedbackAsync(interactionId, UserKey(userId), helpful, cancellationToken);

    /// <summary>FR-10: the stored user key; a salted hash, never the raw id.</summary>
    public string UserKey(Guid userId) => UserKey(HelpAsker.SignedIn(userId));

    /// <summary>Feature 197 FR-2: a signed-in user's key is unchanged; a conversation hashes its conversation key.</summary>
    public string UserKey(HelpAsker asker)
    {
        var identity = asker.UserId is { } userId ? userId.ToString("N") : asker.ConversationKey!;
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{options.UserKeySalt}:{identity}"));
        return Convert.ToHexStringLower(bytes);
    }

    /// <summary>
    /// The Telegram support channel is only for conversation askers; a signed-in caller cannot claim it (the web body's
    /// channel field is user input) and a conversation asker is always that channel.
    /// </summary>
    private static string ChannelOf(HelpAskRequest request) =>
        request.Asker.IsConversation ? HelpChannels.TelegramSupport : HelpChannels.Normalize(request.Channel);

    private sealed record Attempt(HelpModelReply? Reply, string Outcome, string? Reason, bool UsedFallback, string? Provider, string? Model);

    private async Task<Attempt> CallAsync(
        IReadOnlyList<HelpPromptMessage> messages, HelpCallCounter counter, CancellationToken cancellationToken)
    {
        HelpModelException? primaryFailure = null;
        if (!breaker.IsOpen)
        {
            try
            {
                var reply = await HelpModelCalls.CompleteAsync(model, HelpModelTarget.Primary, messages, options.CallLimits, cancellationToken, counter);
                breaker.Success();
                return new Attempt(reply, HelpOutcomes.Answered, null, false, reply.Provider, reply.Model);
            }
            catch (HelpModelException exception)
            {
                breaker.Failure();
                primaryFailure = exception;
                if (!exception.Retryable)
                    return Failed(exception, usedFallback: false, options.Primary);
            }
        }

        if (!options.HasFallback)
        {
            return primaryFailure is null
                ? new Attempt(null, HelpOutcomes.BreakerOpen, "breaker_open", false, options.Primary.Provider, options.Primary.Model)
                : Failed(primaryFailure, usedFallback: false, options.Primary);
        }

        try
        {
            var reply = await HelpModelCalls.CompleteAsync(model, HelpModelTarget.Fallback, messages, options.CallLimits, cancellationToken, counter);
            return new Attempt(reply, HelpOutcomes.Answered, null, true, reply.Provider, reply.Model);
        }
        catch (HelpModelException exception)
        {
            return Failed(exception, usedFallback: true, options.Fallback);
        }
    }

    private static Attempt Failed(HelpModelException exception, bool usedFallback, HelpAssistantModelOptions target) =>
        new(null, HelpTimeoutReasons.IsTimeout(exception.Reason) ? HelpOutcomes.Timeout : HelpOutcomes.ModelFailed, exception.Reason, usedFallback,
            target.Provider, target.Model);

    private static readonly HelpModelUsage Zero = new(0, 0, 0);

    private async Task<HelpAskResult> FinishAsync(
        HelpAskRequest request,
        string channel,
        string userKey,
        HelpQuestion question,
        HelpHistory history,
        HelpCorpusView view,
        string text,
        HelpDisposition? disposition,
        IReadOnlyList<string> paths,
        string outcome,
        string? limit,
        string? provider,
        string? modelName,
        bool usedFallback,
        HelpModelUsage usage,
        long started,
        string? failureReason,
        int attempts,
        CancellationToken cancellationToken)
    {
        var latency = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        var links = paths
            .Where(view.IsKnownRoute)
            .Select(path => new HelpLink(view.RouteLabels[path], path))
            .ToArray();
        // Only a model answer cites pages; the fixed texts (limits, unavailable) always point at /guide.
        var citedPaths = disposition is null ? [] : links.Select(link => link.Path).ToArray();
        var interaction = new HelpAssistantInteraction(
            Guid.NewGuid(), time.GetUtcNow(), channel, userKey, question.Text, history.Turns.Count, text, disposition, outcome,
            provider, modelName, usedFallback, view.Hash, usage.InputTokens, usage.CachedInputTokens, usage.OutputTokens, latency,
            request.UserId, citedPaths, attempts, failureReason, request.Asker.ConversationKey, request.SourceMessageId);
        await log.AddAsync(interaction, cancellationToken);
        return new HelpAskResult(interaction.Id, text, disposition, links,
            allowance.Remaining(userKey, options.DailyLimitPerUser), outcome, limit, provider, modelName, usedFallback, usage,
            latency, failureReason);
    }
}
