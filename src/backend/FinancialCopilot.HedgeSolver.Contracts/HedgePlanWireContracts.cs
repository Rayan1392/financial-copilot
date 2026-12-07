using System.Text.Json;
using System.Text.Json.Serialization;

namespace FinancialCopilot.HedgeSolver.Contracts;

/// <summary>Wire contract version; the service refuses another and the API falls back to its own planner.</summary>
public static class HedgePlanWire
{
    public const int Version = 1;

    /// <summary>The path of the plan endpoint (POST; the inputs travel only in the body, never in the URL).</summary>
    public const string PlanPath = "/v1/hedge-plans";

    /// <summary>The service's health path.</summary>
    public const string HealthPath = "/health";

    /// <summary>JSON options shared by both sides: web defaults, enums as names.</summary>
    public static JsonSerializerOptions JsonOptions { get; } = CreateJsonOptions();

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}

/// <summary>One plan request. Redacted in <see cref="ToString"/>: it holds the user's holding.</summary>
public sealed record HedgePlanRequestDto(
    int Version,
    long HoldingShares,
    long CurrentPriceRial,
    long? EntryPriceRial,
    long? BudgetRial,
    HedgeLossLimitDto? LossLimit,
    HedgeCostsDto Costs,
    long? PositionLimitContracts,
    IReadOnlyList<HedgeExpiryQuotesDto> Expiries,
    HedgeServiceBudgetDto Budget)
{
    public override string ToString() => nameof(HedgePlanRequestDto) + " { redacted }";
}

public sealed record HedgeLossLimitDto(string Baseline, int? BasisPoints, long? AmountRial)
{
    public override string ToString() => nameof(HedgeLossLimitDto) + " { redacted }";
}

public sealed record HedgeCostsDto(decimal TradeRate, decimal ExerciseRate, decimal TransferTaxAtExercise);

public sealed record HedgeExpiryQuotesDto(DateOnly Expiry, int DaysToExpiry, IReadOnlyList<HedgePutQuoteDto> Quotes);

public sealed record HedgePutQuoteDto(string ContractSymbol, long StrikeRial, long ContractSize, IReadOnlyList<HedgeAskLevelDto> Asks);

public sealed record HedgeAskLevelDto(long PriceRial, long Contracts);

/// <summary>The time budget of the whole plan in the service, in milliseconds.</summary>
public sealed record HedgeServiceBudgetDto(int TimeMilliseconds);

/// <summary>One plan. Counts are per item in the fixed item order; big integers travel as decimal strings.</summary>
public sealed record HedgePlanResponseDto(int Version, long NodesUsed, bool GuardFired, IReadOnlyList<HedgeExpiryPlanDto> Expiries)
{
    public override string ToString() => nameof(HedgePlanResponseDto) + " { redacted }";
}

public sealed record HedgeExpiryPlanDto(
    DateOnly Expiry,
    string ItemsFingerprint,
    HedgeSolveDto MaximumProtection,
    IReadOnlyList<HedgeZeroLossDto> ZeroLoss,
    IReadOnlyList<HedgeFrontierPointDto> Frontier,
    int UndeterminedSamples,
    HedgeSolveDto? Budget,
    HedgeSolveDto? LossLimit);

public sealed record HedgeSolveDto(string Status, IReadOnlyList<long>? Contracts, string Gap, string? Bound, long Nodes);

public sealed record HedgeZeroLossDto(string Baseline, HedgeSolveDto Result);

public sealed record HedgeFrontierPointDto(
    int SamplePercent,
    bool IsMaximumProtectionSample,
    IReadOnlyList<long> Contracts,
    bool Certified,
    string CostGap,
    string BenefitGap);
