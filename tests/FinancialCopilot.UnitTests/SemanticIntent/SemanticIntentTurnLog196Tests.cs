using FinancialCopilot.Application.AI.SemanticIntent;
using FinancialCopilot.Infrastructure.AI.SemanticIntent;

namespace FinancialCopilot.UnitTests.SemanticIntent;

/// <summary>Feature 196 task 10.1: the turn-log record (no text, sums, failed calls) and its bounded queue.</summary>
public sealed class SemanticIntentTurnLog196Tests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 6, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_record_keeps_ids_codes_and_sums_but_never_the_question()
    {
        var conversation = Guid.NewGuid();
        var telemetry = Telemetry(Guid.NewGuid(), conversation,
        [
            new IntentCallUsage("OpenAI", "gpt", 400, 120, 100, TimeSpan.FromMilliseconds(700)),
            new IntentCallUsage("OpenAI", "gpt", 300, 80, 0, TimeSpan.FromMilliseconds(900), FailureCode: "timeout")
        ]);

        var entry = SemanticIntentTurnEntry.From(telemetry, 0.004m, Now)!;

        Assert.Equal(conversation, entry.ConversationId);
        Assert.Equal(Now.AddSeconds(-3), entry.TurnStartedAt);
        Assert.Equal(700, entry.InputTokens);
        Assert.Equal(200, entry.OutputTokens);
        Assert.Equal(1, entry.FailedCalls);
        Assert.Equal(0.004m, entry.EstimatedCostUsd);
        Assert.Equal("abc123", entry.QueryHash);
        Assert.DoesNotContain(typeof(SemanticIntentTurnEntry).GetProperties(), property => property.Name is "Message" or "Question" or "Text");
    }

    [Fact]
    public void A_record_without_a_tenant_is_not_stored_and_unknown_usage_stays_unknown()
    {
        Assert.Null(SemanticIntentTurnEntry.From(Telemetry(Guid.Empty, null, []), 0m, Now));
        var unknown = SemanticIntentTurnEntry.From(
            Telemetry(Guid.NewGuid(), null, [new IntentCallUsage("OpenAI", "gpt", null, 10, 0, TimeSpan.Zero)]), null, Now)!;
        Assert.Null(unknown.InputTokens);
        Assert.Null(unknown.EstimatedCostUsd);
    }

    [Fact]
    public void A_full_queue_drops_and_counts_instead_of_waiting()
    {
        var queue = new SemanticIntentTurnQueue(new SemanticIntentOptions { TurnLogQueueCapacity = 10 });
        var entry = SemanticIntentTurnEntry.From(Telemetry(Guid.NewGuid(), null, []), 0m, Now)!;
        for (var i = 0; i < 10; i++) Assert.True(queue.TryEnqueue(entry));
        Assert.False(queue.TryEnqueue(entry));
        Assert.Equal(1, queue.Dropped);
    }

    [Theory]
    [InlineData(5, 90)]
    [InlineData(2000, 0)]
    [InlineData(2000, 400)]
    public void Turn_log_settings_are_bounded(int capacity, int days) =>
        Assert.False(new SemanticIntentOptions { TurnLogQueueCapacity = capacity, TurnLogRetentionDays = days }.IsValid(out _));

    [Theory]
    [InlineData("any", SemanticIntentLogFilter.Any)]
    [InlineData("LLM", SemanticIntentLogFilter.Llm)]
    [InlineData("fallback", SemanticIntentLogFilter.Fallback)]
    public void Log_filters_parse(string text, SemanticIntentLogFilter expected) =>
        Assert.Equal(expected, SemanticIntentLogFilters.Parse(text));

    [Fact]
    public void Summary_and_turn_queries_are_bounded()
    {
        var day = new DateOnly(2026, 12, 9);
        Assert.NotEmpty(SemanticIntentTurnQueryRules.Validate(new SemanticIntentSummaryQuery(day.AddDays(-90), day)));
        Assert.Empty(SemanticIntentTurnQueryRules.Validate(new SemanticIntentSummaryQuery(day.AddDays(-89), day)));
        Assert.NotEmpty(SemanticIntentTurnQueryRules.Validate(new SemanticIntentTurnsQuery(PageSize: 101)));
        Assert.Null(SemanticIntentLogFilters.Parse("everything"));
    }

    private static SemanticIntentTelemetry Telemetry(Guid tenant, Guid? conversation, IReadOnlyList<IntentCallUsage> calls) =>
        new("corr-1", "abc123", SemanticIntentMode.Primary, false, "options", IntentEntry.Detector, SemanticIntentOutcome.Planned,
            IntentExtractionPath.Llm, calls.Count, 1, calls, true, 0, 0, 1, 1, "contract_selection", "option_selection",
            null, "Closed", 1600, [], false, 0, tenant, conversation, Now.AddSeconds(-3));
}
