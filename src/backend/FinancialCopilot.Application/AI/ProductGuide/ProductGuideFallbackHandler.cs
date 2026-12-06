using System.Collections.Concurrent;
using System.Diagnostics;
using FinancialCopilot.Application.AI.Orchestration;

namespace FinancialCopilot.Application.AI.ProductGuide;

/// <summary>
/// Feature 186 use case: on an eligible generic non-answer, asks the guide model and returns the reply text that
/// replaces the generic text. It changes nothing else of the turn. It never throws for an expected failure: a model
/// failure or a used-up allowance gives today's text plus the guide link. The caller logs the result (requirement 10).
/// </summary>
public sealed class ProductGuideFallbackHandler(
    ProductGuideOptions options,
    IProductGuideDocument document,
    IProductGuideAnswerModel model,
    IProductGuideUsageCounter usage)
{
    public bool Enabled => options.Enabled;

    public async Task<ProductGuideFallbackResult> TryAnswerAsync(ProductGuideFallbackRequest turn, CancellationToken cancellationToken)
    {
        if (ProductGuideFallbackEligibility.IneligibleReason(turn, options) is { } reason)
            return ProductGuideFallbackResult.Unchanged(reason);

        var request = turn.Request;
        var started = Stopwatch.GetTimestamp();
        // R3: a where-question keeps its own reply on every path but a model answer about Sapio.
        var whereQuestion = turn.Kind == ProductGuideTurnKind.WhereQuestion;
        if (!usage.TryTake(UserKey(request), options.DailyLimitPerUser))
            return Timed(whereQuestion
                ? ProductGuideFallbackResult.Unchanged("daily_limit")
                : new ProductGuideFallbackResult(ProductGuideReplyComposer.Fallback(options.GuideUrl), "daily_limit"), started);

        try
        {
            var guide = document.Read();
            var reply = await model.AnswerAsync(
                ProductGuideFallbackEligibility.QuestionOf(request), guide, request.TenantId, request.CorrelationId, cancellationToken);
            if (whereQuestion && reply.Disposition == ProductGuideDisposition.NotAboutSapio)
                return Timed(ProductGuideFallbackResult.Unchanged("not_about_sapio") with { Disposition = reply.Disposition }, started);
            return Timed(new ProductGuideFallbackResult(
                ProductGuideReplyComposer.Compose(reply, options.GuideUrl), "answered", reply.Disposition), started);
        }
        catch (ProductGuideModelUnavailableException exception)
        {
            return Timed(whereQuestion
                ? ProductGuideFallbackResult.Unchanged($"model_unavailable:{exception.Reason}")
                : new ProductGuideFallbackResult(
                    ProductGuideReplyComposer.Fallback(options.GuideUrl), $"model_unavailable:{exception.Reason}"), started);
        }
    }

    /// <summary>The allowance key: the signed-in user, else the Telegram or API identity, else the actor.</summary>
    internal static string UserKey(AiQueryRequest request) =>
        request.UserId is { } userId ? $"user:{userId:N}"
        : !string.IsNullOrWhiteSpace(request.ExternalUserId) ? $"external:{request.ExternalUserId}"
        : $"actor:{request.ActorId:N}";

    private static ProductGuideFallbackResult Timed(ProductGuideFallbackResult result, long started) =>
        result with { ElapsedMilliseconds = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds };
}

/// <summary>
/// Requirement 9: free guide answers per user and Tehran day, in process memory (task 2.4: no schema change). Entries of
/// past days are dropped on the first call of a new day, so the dictionary holds at most one day of users.
/// </summary>
public sealed class InMemoryProductGuideUsageCounter(TimeProvider? timeProvider = null) : IProductGuideUsageCounter
{
    private static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);

    private readonly TimeProvider time = timeProvider ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, int> counts = new(StringComparer.Ordinal);
    private readonly object dayLock = new();
    private DateOnly day;

    public bool TryTake(string userKey, int dailyLimit)
    {
        if (dailyLimit <= 0)
            return false;

        var today = DateOnly.FromDateTime(time.GetUtcNow().ToOffset(TehranOffset).DateTime);
        lock (dayLock)
        {
            if (today != day)
            {
                counts.Clear();
                day = today;
            }
        }

        var taken = false;
        counts.AddOrUpdate(
            userKey,
            _ => { taken = true; return 1; },
            (_, current) =>
            {
                taken = current < dailyLimit;
                return taken ? current + 1 : current;
            });
        return taken;
    }
}
