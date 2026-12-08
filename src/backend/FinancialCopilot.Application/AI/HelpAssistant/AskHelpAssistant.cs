using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace FinancialCopilot.Application.AI.HelpAssistant;

/// <summary>A signed-in user's question to the helper.</summary>
public sealed record HelpAskRequest(Guid UserId, string Channel, string? Question, IReadOnlyList<HelpTurn>? History);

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

public sealed record HelpStatus(bool Enabled, int RemainingToday);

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

    public bool Enabled => options.Enabled;

    public HelpStatus Status(Guid userId) =>
        new(options.Enabled, options.Enabled ? allowance.Remaining(UserKey(userId), options.DailyLimitPerUser) : 0);

    public async Task<HelpAskResult> AskAsync(HelpAskRequest request, CancellationToken cancellationToken)
    {
        if (!options.Enabled)
            throw new InvalidOperationException("The help assistant is switched off.");
        var question = HelpQuestion.TryCreate(request.Question, options.MaxQuestionLength)
            ?? throw new HelpQuestionRejectedException(HelpAssistantTexts.InvalidQuestion);
        var history = HelpHistory.From(request.History, options.MaxHistoryMessages, options.MaxHistoryChars);
        var userKey = UserKey(request.UserId);
        var channel = HelpChannels.Normalize(request.Channel);
        var view = corpus.Read();
        var started = Stopwatch.GetTimestamp();

        var ticket = allowance.TryTake(userKey, options.DailyLimitPerUser, options.GlobalDailyLimit, out var limit);
        if (ticket is null)
        {
            var text = limit == HelpOutcomes.GlobalLimit ? HelpAssistantTexts.GlobalLimit : HelpAssistantTexts.DailyLimit;
            return await FinishAsync(request, channel, userKey, question, history, view, text, null, [GuidePath], limit!, limit,
                null, null, false, Zero, started, null, 0, cancellationToken);
        }

        var messages = HelpAssistantPrompt.Build(view, history, question);
        var counter = new HelpCallCounter();
        var attempt = await CallAsync(messages, counter, cancellationToken);
        if (attempt.Reply is null)
        {
            allowance.Refund(ticket);
            return await FinishAsync(request, channel, userKey, question, history, view, HelpAssistantTexts.Unavailable, null,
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
    public string UserKey(Guid userId)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{options.UserKeySalt}:{userId:N}"));
        return Convert.ToHexStringLower(bytes);
    }

    private sealed record Attempt(HelpModelReply? Reply, string Outcome, string? Reason, bool UsedFallback, string? Provider, string? Model);

    private async Task<Attempt> CallAsync(
        IReadOnlyList<HelpPromptMessage> messages, HelpCallCounter counter, CancellationToken cancellationToken)
    {
        HelpModelException? primaryFailure = null;
        if (!breaker.IsOpen)
        {
            try
            {
                var reply = await HelpModelCalls.CompleteAsync(model, HelpModelTarget.Primary, messages, options.QuickRefusalRetries, cancellationToken, counter);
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
            var reply = await HelpModelCalls.CompleteAsync(model, HelpModelTarget.Fallback, messages, options.QuickRefusalRetries, cancellationToken, counter);
            return new Attempt(reply, HelpOutcomes.Answered, null, true, reply.Provider, reply.Model);
        }
        catch (HelpModelException exception)
        {
            return Failed(exception, usedFallback: true, options.Fallback);
        }
    }

    private static Attempt Failed(HelpModelException exception, bool usedFallback, HelpAssistantModelOptions target) =>
        new(null, exception.Reason == "timeout" ? HelpOutcomes.Timeout : HelpOutcomes.ModelFailed, exception.Reason, usedFallback,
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
            request.UserId, citedPaths, attempts, failureReason);
        await log.AddAsync(interaction, cancellationToken);
        return new HelpAskResult(interaction.Id, text, disposition, links,
            allowance.Remaining(userKey, options.DailyLimitPerUser), outcome, limit, provider, modelName, usedFallback, usage,
            latency, failureReason);
    }
}
