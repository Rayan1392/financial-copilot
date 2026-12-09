using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;
using FinancialCopilot.Domain.Financial.Options.Selection;

namespace FinancialCopilot.Application.FinancialData.Options.Selection;

/// <summary>
/// Feature 196 S2: the option contract selection answer's limits (C9) and the owner-approved settlement terms (task 5.4,
/// G6). The chat switch is <c>OptionAnswers:SelectionEnabled</c>; everything here is validated at startup.
/// </summary>
public sealed class OptionSelectionOptions
{
    public const string SectionName = "OptionSelection";

    /// <summary>How long a stored snapshot can be recalculated (design §8.7).</summary>
    public int SnapshotRetentionDays { get; init; } = 30;

    /// <summary>C4: a snapshot older than this (or than the latest book sync) gives a simulation, not an executable result.</summary>
    public int SnapshotFreshMinutes { get; init; } = 15;

    /// <summary>Expiries one answer reads when the question names none.</summary>
    public int MaxExpiries { get; init; } = 3;

    /// <summary>Contracts per side and expiry a snapshot may hold (a chain has about 200).</summary>
    public int MaxContractsPerSnapshot { get; init; } = 1_000;

    public decimal DeltaLow { get; init; } = 0.60m;
    public decimal DeltaMedium { get; init; } = 0.35m;
    public decimal DeltaHigh { get; init; } = 0.10m;
    public decimal BreakEvenSigmaLow { get; init; } = 0.25m;
    public decimal BreakEvenSigmaMedium { get; init; } = 0.75m;
    public decimal BreakEvenSigmaHigh { get; init; } = 1.5m;
    public int SessionsLow { get; init; } = 20;
    public int SessionsMedium { get; init; } = 10;
    public int SessionsHigh { get; init; } = 5;
    public decimal MaximumRelativeSpread { get; init; } = 0.10m;
    public decimal CapitalAtRiskLow { get; init; } = 0.10m;
    public decimal CapitalAtRiskMedium { get; init; } = 0.25m;
    public decimal CapitalAtRiskHigh { get; init; } = 0.50m;
    public decimal[] HypotheticalAllocations { get; init; } = [0.10m, 0.25m, 0.50m, 1.00m];
    public int AlternativesPerGroup { get; init; } = 2;

    /// <summary>A stated move beyond this many σ (90-day HV to expiry) is marked «فراتر از دامنهٔ معمول نوسان».</summary>
    public decimal UnusualMoveSigmas { get; init; } = 3m;

    /// <summary>Recalculations a user may request per minute (C4).</summary>
    public int RecalculationsPerMinute { get; init; } = 20;

    /// <summary>
    /// Owner-approved settlement term versions (G6). The default is the version the owner confirmed as official on
    /// 2026-12-09 (exercise fee 0.05% of strike value, share transfer tax 0.5% on the delivering side, ETF units exempt,
    /// physical settlement per SEO instruction 1397/02/26). It lives in code because the production image has no
    /// appsettings.json. A configured list is appended by the binder, so a new version needs an EffectiveTo on the
    /// previous one (overlaps fail at startup). An empty list keeps acquisition sizing non-executable.
    /// </summary>
    public SettlementTermsSetting[] SettlementTerms { get; init; } = [OfficialTerms20261209];

    /// <summary>The owner-confirmed version (task 5.4, 2026-12-09).</summary>
    public static SettlementTermsSetting OfficialTerms20261209 { get; } = new()
    {
        Version = "seo-1397-fees-confirmed-2026-12-09",
        EffectiveFrom = new DateOnly(2018, 5, 16),
        ExerciseFeeRate = 0.0005m,
        TransferTaxRate = 0.005m,
        PhysicalSettlementAvailable = true,
        Source = "SEO option trading instruction 1397/02/26 (art. 37, 38, 41); fee table confirmed official by the owner 2026-12-09",
        OwnerConfirmed = true
    };

    public SelectionPolicy ToPolicy() => new SelectionPolicy
    {
        DeltaLow = DeltaLow,
        DeltaMedium = DeltaMedium,
        DeltaHigh = DeltaHigh,
        ZLow = BreakEvenSigmaLow,
        ZMedium = BreakEvenSigmaMedium,
        ZHigh = BreakEvenSigmaHigh,
        SessionsLow = SessionsLow,
        SessionsMedium = SessionsMedium,
        SessionsHigh = SessionsHigh,
        MaximumRelativeSpread = MaximumRelativeSpread,
        CapitalAtRiskLow = CapitalAtRiskLow,
        CapitalAtRiskMedium = CapitalAtRiskMedium,
        CapitalAtRiskHigh = CapitalAtRiskHigh,
        HypotheticalAllocations = HypotheticalAllocations,
        AlternativesPerGroup = AlternativesPerGroup,
        UnusualMoveSigmas = UnusualMoveSigmas
    }.Validated();

    public Domain.Financial.Options.Selection.SettlementTerms ToSettlementTerms() =>
        new(SettlementTerms.Select(setting => setting.ToVersion()));

    /// <summary>Throws with the first invalid value; called once at startup.</summary>
    public OptionSelectionOptions Validated()
    {
        if (SnapshotRetentionDays is < 1 or > 365) throw new ArgumentException("OptionSelection:SnapshotRetentionDays must be 1–365.");
        if (SnapshotFreshMinutes is < 1 or > 1_440) throw new ArgumentException("OptionSelection:SnapshotFreshMinutes must be 1–1440.");
        if (MaxExpiries is < 1 or > 24) throw new ArgumentException("OptionSelection:MaxExpiries must be 1–24.");
        if (MaxContractsPerSnapshot is < 10 or > 10_000) throw new ArgumentException("OptionSelection:MaxContractsPerSnapshot must be 10–10000.");
        if (RecalculationsPerMinute is < 1 or > 600) throw new ArgumentException("OptionSelection:RecalculationsPerMinute must be 1–600.");
        _ = ToPolicy();
        _ = ToSettlementTerms();
        return this;
    }
}

/// <summary>One configured settlement term version (G6): values, dates, source and the owner's confirmation.</summary>
public sealed class SettlementTermsSetting
{
    public string Version { get; init; } = string.Empty;
    public DateOnly EffectiveFrom { get; init; }
    public DateOnly? EffectiveTo { get; init; }
    public decimal? ExerciseFeeRate { get; init; }
    public decimal? TransferTaxRate { get; init; }
    public bool? PhysicalSettlementAvailable { get; init; }
    public string Source { get; init; } = string.Empty;
    public bool OwnerConfirmed { get; init; }

    public SettlementTermsVersion ToVersion()
    {
        if (string.IsNullOrWhiteSpace(Version)) throw new ArgumentException("A settlement term version needs a name.");
        if (OwnerConfirmed && string.IsNullOrWhiteSpace(Source))
            throw new ArgumentException($"Settlement terms {Version}: a confirmed version needs its source.");
        return new SettlementTermsVersion(Version, EffectiveFrom, EffectiveTo, ExerciseFeeRate, TransferTaxRate,
            PhysicalSettlementAvailable, Source, OwnerConfirmed);
    }
}

/// <summary>What the user asked, as the plan builder read it (money in rial; nothing assumed).</summary>
/// <param name="ExpiryMonths">Jalali months of the expiries asked (1–12); empty = the nearest <c>MaxExpiries</c>.</param>
public sealed record OptionSelectionQuery(
    Guid TenantId,
    Guid ActorId,
    string UnderlyingSymbol,
    OptionRight Right,
    IReadOnlyList<int> ExpiryMonths,
    SelectionGoal Goal,
    bool GoalStated,
    decimal? CapitalRial,
    decimal? AllocationRial,
    decimal? MaxLossRial,
    decimal? ExpectedMove,
    decimal? TargetPriceRial,
    RiskLevel? Appetite,
    long? SharesHeld,
    long? SharesToAcquire = null,
    bool NextExpiryAsked = false);

public enum OptionSelectionFailure
{
    None,
    NoOptionContracts,
    NoUnderlyingPrice,
    NoExpiryInHorizon,
    InvalidInput,
    SnapshotNotFound,
    SnapshotExpired
}

/// <summary>Everything the engine read for one answer: stored so a recalculation reruns the whole engine (§8.7).</summary>
public sealed record OptionSelectionSnapshotData(
    SelectionMarket Market,
    IReadOnlyList<SelectionContract> Contracts,
    SelectionRequest Request,
    IReadOnlyList<SettlementTermsVersion> SettlementVersions,
    DateTimeOffset? OrderBookObservedAt);

/// <summary>A stored snapshot, owned by one actor of one tenant (C4).</summary>
public sealed record OptionSelectionSnapshot(
    Guid Id,
    Guid TenantId,
    Guid ActorId,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    OptionSelectionSnapshotData Data);

/// <summary>Port for the snapshot table (design §8.7). Rows hold no personal data beyond the owner ids.</summary>
public interface IOptionSelectionSnapshotStore
{
    Task SaveAsync(OptionSelectionSnapshot snapshot, CancellationToken cancellationToken);

    /// <summary>The snapshot when it belongs to this tenant and actor; null otherwise (never another user's).</summary>
    Task<OptionSelectionSnapshot?> FindAsync(Guid snapshotId, Guid tenantId, Guid actorId, CancellationToken cancellationToken);

    Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>The engine result with what it was computed from.</summary>
/// <param name="Executable">C4: false when the data is older than the freshness limit (a simulation).</param>
public sealed record OptionSelectionRun(
    Guid SnapshotId,
    OptionSelectionSnapshotData Data,
    ContractSelectionResult Result,
    DateTimeOffset AsOf,
    bool Executable,
    DateTimeOffset SnapshotExpiresAt);

public sealed record OptionSelectionOutcome(OptionSelectionRun? Run, OptionSelectionFailure Failure, IReadOnlyList<DateOnly> ListedExpiries);

public interface IOptionSelectionUseCase
{
    Task<OptionSelectionOutcome> ExecuteAsync(OptionSelectionQuery query, CancellationToken cancellationToken);
}
