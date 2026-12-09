using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Selection;

namespace FinancialCopilot.Application.FinancialData.Options.Selection;

/// <summary>
/// Feature 196 task 8.1 (design §8.7, C4): what the card changed. Money in rial; a move is a fraction (0.1 = +10%). A
/// scenario is a move or a price, never both. Null keeps what the stored question had.
/// </summary>
public sealed record OptionSelectionRecalculationQuery(
    Guid TenantId,
    Guid ActorId,
    Guid ConversationId,
    Guid MessageId,
    decimal? AllocationRial,
    decimal? ScenarioMove,
    decimal? ScenarioPrice)
{
    public override string ToString() => nameof(OptionSelectionRecalculationQuery) + " { redacted }";
}

public enum OptionSelectionRecalculationFailure
{
    None,
    NotFound,
    NoSelectionAnswer,
    SnapshotExpired,
    InvalidInput,
    SwitchedOff
}

/// <summary>A leader or the fit line whose contract changed after the recalculation («تغییر کرد»).</summary>
public sealed record OptionSelectionChange(DateOnly? Expiry, string? Group, string Objective, string? Before, string? After);

public sealed record OptionSelectionRecalculationResult(
    OptionSelectionRecalculationFailure Failure,
    OptionSelectionAnalysis? Selection = null,
    IReadOnlyList<OptionSelectionChange>? Changes = null);

public interface IOptionSelectionRecalculationUseCase
{
    Task<OptionSelectionRecalculationResult> ExecuteAsync(OptionSelectionRecalculationQuery query, CancellationToken cancellationToken);
}

/// <summary>
/// Reruns the whole engine (eligibility, risk, leaders, fit, sizing) on the snapshot stored with the answer, with the
/// card's allocation and scenario. The snapshot is found from the message, never from the request (C4), and only for its
/// owner; a snapshot older than <see cref="OptionSelectionOptions.SnapshotFreshMinutes"/> or with an old book is a
/// simulation, never executable. Free and read-only: no message, credit or model call.
/// </summary>
public sealed class OptionSelectionRecalculationUseCase(
    IConversationRepository conversations,
    IMessageRepository messages,
    IOptionSelectionSnapshotStore store,
    OptionSelectionOptions options,
    OptionAnswersOptions answers,
    TimeProvider clock) : IOptionSelectionRecalculationUseCase
{
    /// <summary>Bounds of the card inputs: a positive allocation up to 10^15 rial, a move between −99% and +1000%.</summary>
    public const decimal MaxAllocationRial = 1_000_000_000_000_000m;
    public const decimal MinMove = -0.99m;
    public const decimal MaxMove = 10m;

    public async Task<OptionSelectionRecalculationResult> ExecuteAsync(OptionSelectionRecalculationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!answers.SelectionEnabled)
            return new(OptionSelectionRecalculationFailure.SwitchedOff);
        if (!InputsValid(query))
            return new(OptionSelectionRecalculationFailure.InvalidInput);
        if (await conversations.FindAsync(query.ConversationId, query.TenantId, query.ActorId, cancellationToken) is null)
            return new(OptionSelectionRecalculationFailure.NotFound);
        var message = await messages.FindAsync(query.ConversationId, query.MessageId, cancellationToken);
        if (message is not { Role: MessageRole.Assistant })
            return new(OptionSelectionRecalculationFailure.NotFound);
        if (message.AssistantPayload?.OptionAnalytics is not { Kind: OptionAnalyticsKind.Selection, Selection: { } saved })
            return new(OptionSelectionRecalculationFailure.NoSelectionAnswer);

        var now = clock.GetUtcNow();
        var snapshot = await store.FindAsync(saved.SnapshotId, query.TenantId, query.ActorId, cancellationToken);
        if (snapshot is null || snapshot.ExpiresAt <= now)
            return new(OptionSelectionRecalculationFailure.SnapshotExpired);

        var data = snapshot.Data;
        var stored = data.Request;
        if (query.ScenarioPrice is { } price && price > data.Market.Spot * 20m)
            return new(OptionSelectionRecalculationFailure.InvalidInput);
        var request = stored with
        {
            Limits = query.AllocationRial is { } allocation ? stored.Limits with { Allocation = allocation } : stored.Limits,
            ExpectedMove = query.ScenarioPrice is not null ? null : query.ScenarioMove ?? stored.ExpectedMove,
            TargetPrice = query.ScenarioMove is not null ? null : query.ScenarioPrice ?? stored.TargetPrice
        };

        var settlement = new SettlementTerms(data.SettlementVersions);
        var policy = options.ToPolicy();
        var before = ContractSelector.Select(data.Market, data.Contracts, stored, settlement, policy);
        var after = ContractSelector.Select(data.Market, data.Contracts, request, settlement, policy);
        var fresh = now - snapshot.CreatedAt <= TimeSpan.FromMinutes(options.SnapshotFreshMinutes) &&
                    data.Contracts.Any(contract => contract.BookCurrent);
        var run = new OptionSelectionRun(snapshot.Id, data with { Request = request }, after,
            data.OrderBookObservedAt ?? snapshot.CreatedAt, fresh, snapshot.ExpiresAt);
        var selectionQuery = new OptionSelectionQuery(query.TenantId, query.ActorId, data.Market.Underlying, request.Right,
            saved.Question.ExpiryMonths, request.Goal, request.GoalStated, request.Limits.Capital, request.Limits.Allocation,
            request.Limits.MaxLoss, request.ExpectedMove, request.TargetPrice, request.Appetite, request.SharesHeld,
            request.SharesToAcquire, saved.Expiries.Any(expiry => expiry.Asked));
        var analysis = OptionSelectionPayloadMapper.Map(run, selectionQuery, snapshot.ExpiresAt, options.AlternativesPerGroup,
            saved.Question.NotRun);
        return new(OptionSelectionRecalculationFailure.None, analysis, Changes(before, after));
    }

    private static bool InputsValid(OptionSelectionRecalculationQuery query) =>
        query.AllocationRial is null or (> 0 and <= MaxAllocationRial) &&
        query.ScenarioMove is null or (>= MinMove and <= MaxMove) &&
        query.ScenarioPrice is null or > 0 &&
        !(query.ScenarioMove is not null && query.ScenarioPrice is not null);

    /// <summary>Leaders (per expiry, group and objective) and the fit line whose contract is not the same as before.</summary>
    internal static IReadOnlyList<OptionSelectionChange> Changes(ContractSelectionResult before, ContractSelectionResult after)
    {
        var changes = new List<OptionSelectionChange>();
        var keys = before.Leaders.Select(Key).Union(after.Leaders.Select(Key)).Distinct()
            .OrderBy(key => key.Expiry).ThenBy(key => key.Group).ThenBy(key => key.Objective);
        foreach (var key in keys)
        {
            var old = before.Leaders.FirstOrDefault(leader => Key(leader) == key)?.Symbol;
            var now = after.Leaders.FirstOrDefault(leader => Key(leader) == key)?.Symbol;
            if (!string.Equals(old, now, StringComparison.Ordinal))
                changes.Add(new OptionSelectionChange(key.Expiry, OptionSelectionPayloadMapper.Snake(key.Group),
                    OptionSelectionPayloadMapper.Snake(key.Objective), old, now));
        }

        if (!string.Equals(before.Fit.Symbol, after.Fit.Symbol, StringComparison.Ordinal))
            changes.Add(new OptionSelectionChange(null, null, "fit", before.Fit.Symbol, after.Fit.Symbol));
        return changes;

        static (DateOnly Expiry, RiskGroup Group, SelectionObjective Objective) Key(SelectionLeader leader) =>
            (leader.Expiry, leader.Group, leader.Objective);
    }
}
