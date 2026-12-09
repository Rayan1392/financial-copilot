using System.Globalization;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Application.FinancialData.Options.Selection;
using FinancialCopilot.Domain.Financial.Options.Pricing;
using FinancialCopilot.Domain.Financial.Options.Selection;
using static FinancialCopilot.Application.AI.Orchestration.SemanticExecutionResultFactory;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Feature 196 S2: the inputs of a selection question as they travel in the task state (metricSet slot). Money is in
/// rial and only firm values reach it (G3); anything not stated stays null and is never assumed (OQ-449 rev 2).
/// </summary>
public sealed record OptionSelectionSpec(
    OptionRight Right = OptionRight.Call,
    IReadOnlyList<int>? ExpiryMonths = null,
    SelectionGoal Goal = SelectionGoal.TradeProfit,
    bool GoalStated = false,
    decimal? CapitalRial = null,
    decimal? AllocationRial = null,
    decimal? MaxLossRial = null,
    decimal? ExpectedMove = null,
    decimal? TargetPriceRial = null,
    RiskLevel? Appetite = null,
    long? SharesHeld = null,
    IReadOnlyList<OptionSelectionNotRunStep>? NotRun = null,
    long? SharesToAcquire = null,
    bool NextExpiryAsked = false)
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>«sr=put;sem=9|10;sg=acq;sgs=1;scap=10000000000;…»; empty parts are left out.</summary>
    public string SlotParts => string.Join(';', new[]
    {
        "sr=" + (Right == OptionRight.Put ? "put" : "call"),
        ExpiryMonths is { Count: > 0 } months ? "sem=" + string.Join('|', months.Select(month => month.ToString(Invariant))) : null,
        Goal == SelectionGoal.AcquireUnderlying ? "sg=acq" : null,
        GoalStated ? "sgs=1" : null,
        CapitalRial is { } capital ? "scap=" + capital.ToString(Invariant) : null,
        AllocationRial is { } allocation ? "salc=" + allocation.ToString(Invariant) : null,
        MaxLossRial is { } loss ? "sml=" + loss.ToString(Invariant) : null,
        ExpectedMove is { } move ? "smv=" + move.ToString(Invariant) : null,
        TargetPriceRial is { } target ? "stp=" + target.ToString(Invariant) : null,
        Appetite is { } appetite ? "sap=" + OptionSelectionPayloadMapper.Snake(appetite) : null,
        SharesHeld is { } shares ? "ssh=" + shares.ToString(Invariant) : null,
        SharesToAcquire is { } wanted ? "sta=" + wanted.ToString(Invariant) : null,
        NextExpiryAsked ? "snx=1" : null,
        NotRun is { Count: > 0 } notRun ? "snr=" + string.Join('|', notRun.Select(step => step.Intent + ":" + step.Reason)) : null
    }.Where(part => part is not null));

    /// <summary>Reads the selection parts of a slot; unknown keys and malformed or non-positive values are ignored.</summary>
    public static OptionSelectionSpec Parse(string? slot)
    {
        var spec = new OptionSelectionSpec();
        foreach (var part in (slot ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var separator = part.IndexOf('=');
            if (separator <= 0) continue;
            var (key, text) = (part[..separator], part[(separator + 1)..]);
            spec = key switch
            {
                "sr" => spec with { Right = text == "put" ? OptionRight.Put : OptionRight.Call },
                "sem" => spec with
                {
                    ExpiryMonths = text.Split('|')
                        .Select(month => int.TryParse(month, NumberStyles.None, Invariant, out var value) ? value : 0)
                        .Where(month => month is >= 1 and <= 12)
                        .Distinct()
                        .ToArray()
                },
                "sg" => spec with { Goal = text == "acq" ? SelectionGoal.AcquireUnderlying : SelectionGoal.TradeProfit },
                "sgs" => spec with { GoalStated = text == "1" },
                "scap" when Positive(text) is { } capital => spec with { CapitalRial = capital },
                "salc" when Positive(text) is { } allocation => spec with { AllocationRial = allocation },
                "sml" when Positive(text) is { } loss => spec with { MaxLossRial = loss },
                "smv" when decimal.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, Invariant, out var move) && move > -1m
                    => spec with { ExpectedMove = move },
                "stp" when Positive(text) is { } target => spec with { TargetPriceRial = target },
                "sap" => spec with
                {
                    Appetite = text switch
                    {
                        "low" => RiskLevel.Low,
                        "medium" => RiskLevel.Medium,
                        "high" => RiskLevel.High,
                        "very_high" => RiskLevel.VeryHigh,
                        _ => null
                    }
                },
                "ssh" when long.TryParse(text, NumberStyles.None, Invariant, out var shares) && shares > 0 => spec with { SharesHeld = shares },
                "snx" => spec with { NextExpiryAsked = text == "1" },
                "sta" when long.TryParse(text, NumberStyles.None, Invariant, out var wanted) && wanted > 0 => spec with { SharesToAcquire = wanted },
                "snr" => spec with
                {
                    NotRun = text.Split('|')
                        .Select(item => item.Split(':'))
                        .Where(pair => pair.Length == 2 && Code(pair[0]) && Code(pair[1]))
                        .Select(pair => new OptionSelectionNotRunStep(pair[0], pair[1]))
                        .ToArray()
                },
                _ => spec
            };
        }

        return spec;
    }

    public OptionSelectionQuery ToQuery(Guid tenantId, Guid actorId, string underlying) => new(
        tenantId, actorId, underlying, Right, ExpiryMonths ?? [], Goal, GoalStated,
        CapitalRial, AllocationRial, MaxLossRial, ExpectedMove, TargetPriceRial, Appetite, SharesHeld, SharesToAcquire,
        NextExpiryAsked && (ExpiryMonths is null || ExpiryMonths.Count == 0));

    /// <summary>Intent types and reasons are snake_case codes; anything else in the slot is ignored.</summary>
    private static bool Code(string text) => text.Length is > 0 and <= 40 && text.All(c => c is >= 'a' and <= 'z' or '_' or >= '0' and <= '9');

    private static decimal? Positive(string text) =>
        decimal.TryParse(text, NumberStyles.AllowDecimalPoint, Invariant, out var value) && value > 0 ? value : null;
}

/// <summary>An asked intent of the same question that did not run (announced in the answer, C1).</summary>
public sealed record OptionSelectionNotRunStep(string Intent, string Reason);

/// <summary>Why a selection answer has no compared contract; one sentence, not charged.</summary>
public sealed record OptionSelectionUnavailable(string Underlying, OptionSelectionFailure Failure, IReadOnlyList<DateOnly> ListedExpiries);

/// <summary>
/// Feature 196 S2 task 7.1: contract selection in chat. The use case reads stored data only and saves the snapshot the
/// recalculation reruns; the answer is the selection payload inside the option analytics envelope. Billing per §10.
/// </summary>
public sealed class OptionSelectionCapabilityExecutor(
    IOptionSelectionUseCase useCase,
    OptionSelectionOptions options,
    ICanonicalQueryEntityResolver entityResolver) : IConversationalCapabilityExecutor
{
    public string CapabilityCode => OptionAnalyticsCapability.SelectionCode;

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken)
    {
        var symbolText = frame.Value(QuerySlotType.CompanyOrSymbol);
        if (string.IsNullOrWhiteSpace(symbolText))
            return new CapabilityExecutionResult(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.ClarificationRequired,
                DialogueOutcomeReasonCodes.RequiredInputMissing, new OptionSelectionUnavailable(string.Empty, OptionSelectionFailure.InvalidInput, []));
        var entity = frame.Slots.FirstOrDefault(slot => slot.Type == QuerySlotType.CompanyOrSymbol)?.CanonicalEntity;
        if (entity is null && await entityResolver.ResolveMentionAsync(symbolText, cancellationToken) is EntityResolutionResult.Resolved resolved)
            entity = resolved.Entity;
        var underlying = entity?.DisplaySymbol ?? symbolText;

        var spec = OptionSelectionSpec.Parse(frame.Value(QuerySlotType.MetricSet));
        var query = spec.ToQuery(context.TenantId, context.ActorId, underlying);
        var outcome = await useCase.ExecuteAsync(query, cancellationToken);
        if (outcome.Run is not { } run)
            return NoData(frame, new OptionSelectionUnavailable(underlying, outcome.Failure, outcome.ListedExpiries));

        var notRun = (spec.NotRun ?? [])
            .Select(step => new OptionSelectionNotRunView(step.Intent, step.Reason, new Dictionary<string, string>()))
            .ToArray();
        var analysis = OptionSelectionPayloadMapper.Map(run, query, run.SnapshotExpiresAt, options.AlternativesPerGroup, notRun);
        var payload = new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Selection, Selection: analysis);
        return analysis.HasComparedContracts
            ? Success(frame, payload)
            : NoData(frame, new OptionSelectionUnavailable(underlying, OptionSelectionFailure.NoOptionContracts, outcome.ListedExpiries));
    }
}
