using System.Diagnostics;
using FinancialCopilot.Application.AI.ModelProviders;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.DataTools;
using FinancialCopilot.Domain.Financial.MarketFilters;
using FinancialCopilot.Domain.Financial.Metrics;

namespace FinancialCopilot.Application.Scanner.Evaluation;

/// <summary>One eval question; <c>Gold</c> is the expression an analyst would write, null when the question has none.</summary>
public sealed record ChatScreenerEvalQuestion(string Id, string Question, string? Gold = null);

public sealed record ChatScreenerEvalRequest(IReadOnlyList<ChatScreenerEvalQuestion>? Questions = null, DateOnly? AsOf = null);

public enum ChatScreenerEvalOutcome
{
    /// <summary>The plan has a valid expression condition.</summary>
    Expression,
    /// <summary>The plan has metric conditions only (no expression was needed or proposed).</summary>
    MetricsOnly,
    /// <summary>The parser asked a clarification (an invalid expression after repair, or an unclear question).</summary>
    Clarification,
    /// <summary>The parse failed or timed out.</summary>
    Failed
}

/// <summary>
/// Route: <c>market-screen</c> (feature 204 wording rule), <c>technical-rules</c> (F199 fixed rules, which run first) or
/// <c>model-router</c> (left to the semantic router). The parse runs in every case so the expression can be judged.
/// </summary>
public sealed record ChatScreenerEvalItem(
    string Id,
    string Question,
    string Route,
    ChatScreenerEvalOutcome Outcome,
    string? Expression,
    string? Universe,
    DateOnly? AsOf,
    string? PriceBasis,
    IReadOnlyList<string> MetricTerms,
    string? Gold,
    bool? SameAsGold,
    int ModelCalls,
    long LatencyMs,
    string? Note);

public sealed record ChatScreenerEvalReport(
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    int Requested,
    int Done,
    int ModelCalls,
    int WithExpression,
    double ValidPercent,
    int SameAsGold,
    long P50Ms,
    long P95Ms,
    bool StoppedAtCallLimit,
    bool Cancelled,
    IReadOnlyList<ChatScreenerEvalItem> Items);

public sealed record ChatScreenerEvalStatus(bool Running, ChatScreenerEvalReport? Report, string? Error);

public enum ChatScreenerEvalStartOutcome { Started, AlreadyRunning, Invalid }

public interface IChatScreenerEvalRunner
{
    ChatScreenerEvalStatus Status { get; }
    (ChatScreenerEvalStartOutcome Outcome, string? Reason) Start(ChatScreenerEvalRequest request, Guid tenantId, string actor);
    bool Cancel();
}

/// <summary>
/// Feature 204 phase 4 task 11 (AC-3, AC-8): the live eval. Each question goes through the real scanner parser with
/// expressions on, whatever the switch says, and nothing is executed against market data or billed to a user. The run
/// stops before it could pass <see cref="ChatScreenerOptions.LiveEvalLimit"/> model calls (repairs count).
/// </summary>
public sealed class ChatScreenerEvaluation(
    IAiModelExecutionService executionService,
    IMetricAliasResolver aliasResolver,
    IScannerQueryPlanValidator validator,
    TimeProvider timeProvider,
    ChatScreenerOptions screenerOptions,
    DataToolsOptions dataToolsOptions)
{
    public const int MaxQuestionLength = 500;
    private static readonly TimeSpan QuestionTimeout = TimeSpan.FromSeconds(45);

    public static string? Validate(ChatScreenerEvalRequest request, ChatScreenerOptions options)
    {
        var questions = request.Questions ?? [];
        if (questions.Count == 0)
            return "questions is required.";
        if (questions.Count > options.LiveEvalLimit)
            return $"At most {options.LiveEvalLimit} questions (ChatScreener:LiveEvalLimit).";
        if (questions.Any(item => string.IsNullOrWhiteSpace(item.Id) || string.IsNullOrWhiteSpace(item.Question)))
            return "Every question needs an id and a question.";
        if (questions.Any(item => item.Question.Length > MaxQuestionLength))
            return $"A question is longer than {MaxQuestionLength} characters.";
        if (questions.Select(item => item.Id).Distinct(StringComparer.Ordinal).Count() != questions.Count)
            return "Question ids must be unique.";
        return null;
    }

    public async Task<ChatScreenerEvalReport> RunAsync(
        ChatScreenerEvalRequest request, Guid tenantId, Action<ChatScreenerEvalReport> publish, CancellationToken cancellationToken)
    {
        var questions = request.Questions ?? [];
        var started = timeProvider.GetUtcNow();
        var asOf = request.AsOf ?? DateOnly.FromDateTime(started.UtcDateTime);
        var counting = new CountingModel(executionService);
        var options = new ChatScreenerOptions
        {
            ExpressionsEnabled = true,
            RepairAttempts = screenerOptions.RepairAttempts,
            LiveEvalLimit = screenerOptions.LiveEvalLimit
        };
        var parser = new LlmScannerQueryParser(counting, aliasResolver, validator, timeProvider,
            screenerOptions: options, dataToolsOptions: dataToolsOptions);
        var items = new List<ChatScreenerEvalItem>();
        var stoppedAtLimit = false;
        var cancelled = false;

        foreach (var question in questions)
        {
            if (cancellationToken.IsCancellationRequested) { cancelled = true; break; }
            if (counting.Calls + 1 + options.RepairAttempts > options.LiveEvalLimit) { stoppedAtLimit = true; break; }

            var before = counting.Calls;
            var stopwatch = Stopwatch.StartNew();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(QuestionTimeout);
            ScannerParseResult? result = null;
            string? failure = null;
            try
            {
                result = await parser.ParseAsync(new ScannerParseRequest(question.Question, "fa",
                    $"chat-screener-eval:{question.Id}", tenantId, asOf), timeout.Token);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                cancelled = true;
                break;
            }
            catch (OperationCanceledException)
            {
                failure = $"Timed out after {QuestionTimeout.TotalSeconds:0} s.";
            }
            catch (Exception ex)
            {
                failure = $"{ex.GetType().Name}: {ex.Message}";
            }

            stopwatch.Stop();
            items.Add(Judge(question, result, failure, counting.Calls - before, stopwatch.ElapsedMilliseconds));
            publish(Summarize(started, null, questions.Count, items, counting.Calls, false, false));
        }

        var report = Summarize(started, timeProvider.GetUtcNow(), questions.Count, items, counting.Calls, stoppedAtLimit, cancelled);
        publish(report);
        return report;
    }

    /// <summary>Route of a question in chat with the switch on (deterministic part only).</summary>
    public static string RouteOf(string question) =>
        TechnicalScreenIntentRules.TryMatch(question) is not null ? "technical-rules"
        : MarketScreenPhrasing.Matches(question) ? "market-screen"
        : "model-router";

    public static ChatScreenerEvalItem Judge(
        ChatScreenerEvalQuestion question, ScannerParseResult? result, string? failure, int modelCalls, long latencyMs)
    {
        var route = RouteOf(question.Question);
        if (result is null || !result.Succeeded)
            return new(question.Id, question.Question, route, ChatScreenerEvalOutcome.Failed, null, null, null, null, [],
                question.Gold, question.Gold is null ? null : false, modelCalls, latencyMs, failure ?? result?.FailureReason);

        var plan = result.Plan;
        var terms = plan.Conditions.Select(condition => condition.MetricReference.MetricCode.Value).ToArray();
        var condition = plan.ExpressionConditions?.FirstOrDefault();
        var outcome = condition is not null ? ChatScreenerEvalOutcome.Expression
            : plan.ClarificationRequired ? ChatScreenerEvalOutcome.Clarification
            : ChatScreenerEvalOutcome.MetricsOnly;
        var note = plan.ClarificationRequired
            ? string.Join(" | ", plan.ClarificationItems.Select(item => item.Reason).Prepend(plan.ClarificationMessage ?? "")
                .Where(text => !string.IsNullOrWhiteSpace(text)))
            : null;
        return new(question.Id, question.Question, route, outcome, condition?.Expression, condition?.Universe, condition?.AsOf,
            condition?.PriceBasis.ToString(), terms, question.Gold, SameAsGold(question.Gold, condition?.Expression),
            modelCalls, latencyMs, note);
    }

    /// <summary>Compares normalized forms; a different but equivalent expression counts as not the same (read by hand).</summary>
    public static bool? SameAsGold(string? gold, string? expression)
    {
        if (gold is null) return expression is null ? null : false;
        if (expression is null) return false;
        var parsedGold = FilterExpression.Parse(gold, FilterLanguageLimits.Default);
        var parsed = FilterExpression.Parse(expression, FilterLanguageLimits.Default);
        return parsedGold.Succeeded && parsed.Succeeded &&
               string.Equals(parsedGold.Expression!.Normalized, parsed.Expression!.Normalized, StringComparison.Ordinal);
    }

    public static ChatScreenerEvalReport Summarize(
        DateTimeOffset started, DateTimeOffset? finished, int requested, IReadOnlyList<ChatScreenerEvalItem> items,
        int modelCalls, bool stoppedAtLimit, bool cancelled)
    {
        var expected = items.Where(item => item.Gold is not null).ToArray();
        var valid = expected.Count(item => item.Outcome == ChatScreenerEvalOutcome.Expression);
        var latencies = items.Select(item => item.LatencyMs).Order().ToArray();
        return new ChatScreenerEvalReport(started, finished, requested, items.Count, modelCalls,
            items.Count(item => item.Outcome == ChatScreenerEvalOutcome.Expression),
            expected.Length == 0 ? 0 : Math.Round(100.0 * valid / expected.Length, 1),
            items.Count(item => item.SameAsGold == true),
            Percentile(latencies, 0.50), Percentile(latencies, 0.95), stoppedAtLimit, cancelled, [.. items]);
    }

    private static long Percentile(long[] sorted, double p) =>
        sorted.Length == 0 ? 0 : sorted[Math.Clamp((int)Math.Ceiling(p * sorted.Length) - 1, 0, sorted.Length - 1)];

    private sealed class CountingModel(IAiModelExecutionService inner) : IAiModelExecutionService
    {
        private int _calls;
        public int Calls => Volatile.Read(ref _calls);

        public Task<AiModelResult> ExecuteAsync(AiModelSelectionRequest selection, AiModelRequest request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            return inner.ExecuteAsync(selection, request, cancellationToken);
        }
    }
}
