using FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;

namespace FinancialCopilot.Application.FinancialData.MarketPrices;

/// <summary>
/// Ingests the provider's price-adjustment history (Feature 169, TSETMC AdjPrice). Each flow is
/// reconciled in full and on its own: a failed flow leaves its stored events and watermark untouched
/// and does not stop the other flows. Callers must check <see cref="IsOperational"/> first.
/// </summary>
public interface IPriceAdjustmentSyncService
{
    bool IsOperational { get; }

    /// <summary>The flows a sync without an explicit flow reads.</summary>
    IReadOnlyList<byte> ConfiguredFlows { get; }

    /// <summary>
    /// Synchronizes <paramref name="flow"/>, or every configured flow when null. Throws
    /// <see cref="ArgumentOutOfRangeException"/> for a flow the provider does not have.
    /// </summary>
    Task<PriceAdjustmentSyncResult> SynchronizeAsync(byte? flow, CancellationToken cancellationToken);
}

/// <param name="Flows">One result per flow read.</param>
/// <param name="Evaluation">Event evaluation run after at least one flow was applied; null when none was or it failed.</param>
/// <param name="EvaluationError">Why the evaluation failed; the stored events keep their earlier state.</param>
public sealed record PriceAdjustmentSyncResult(
    IReadOnlyList<PriceAdjustmentFlowSyncResult> Flows,
    PriceAdjustmentEvaluationResult? Evaluation = null,
    string? EvaluationError = null)
{
    public bool AllSucceeded =>
        Flows.All(flow => flow.Outcome == PriceAdjustmentFlowOutcome.Succeeded) && EvaluationError is null;
}

public enum PriceAdjustmentFlowOutcome
{
    Succeeded,

    /// <summary>The provider failed or timed out; nothing stored changed.</summary>
    ProviderFailed,

    /// <summary>The provider returned no rows; nothing stored changed.</summary>
    EmptyResponse,

    /// <summary>The response had more than 20% fewer rows than stored; nothing stored changed.</summary>
    ResponseShrank
}

/// <param name="Flow">Provider flow (AdjPrice: 1 TSE, 2 IFB, 3 futures, 4 IFB base market).</param>
/// <param name="Outcome">Whether the flow was applied, and why not.</param>
/// <param name="RowsRead">Rows returned by the provider.</param>
/// <param name="RowsMalformed">Rows without a valid instrument code or date; not stored.</param>
/// <param name="RowsDuplicate">Exact repeats of another row of the same instrument and date; counted once.</param>
/// <param name="BaselineRows">Stored active rows the response was compared with (shrink guard).</param>
/// <param name="GroupsNew">Instrument-date groups seen for the first time.</param>
/// <param name="GroupsRevised">Groups whose prices changed: a new revision supersedes the stored one.</param>
/// <param name="GroupsUnchanged">Groups repeated with the same prices.</param>
/// <param name="GroupsMissing">Stored groups the response no longer has; marked missing from the source.</param>
/// <param name="GroupsReappeared">Groups marked missing earlier that the response has again.</param>
/// <param name="RowsRejected">New rows with a price that is not positive; stored as rejected.</param>
/// <param name="RowsUnresolved">Stored rows whose instrument is not in the catalog yet.</param>
/// <param name="Error">Why the flow failed; null on success.</param>
public sealed record PriceAdjustmentFlowSyncResult(
    byte Flow,
    PriceAdjustmentFlowOutcome Outcome,
    int RowsRead,
    int RowsMalformed,
    int RowsDuplicate,
    int BaselineRows,
    int GroupsNew,
    int GroupsRevised,
    int GroupsUnchanged,
    int GroupsMissing,
    int GroupsReappeared,
    int RowsRejected,
    int RowsUnresolved,
    string? Error,
    TimeSpan Duration);

/// <summary>
/// Read-only diagnostics over stored adjustment events and raw daily trades (Feature 169, checkpoint
/// 1.7): which reading of the provider's date the data supports, and how much price history the option
/// underlyings have.
/// </summary>
public interface IPriceAdjustmentDiagnostics
{
    /// <summary>Evaluates both readings of the adjustment date over every active stored event.</summary>
    Task<AdjustmentBoundaryCheckReport> CheckBoundaryAsync(CancellationToken cancellationToken);

    /// <summary>Stored daily price history of every underlying of an unexpired option contract.</summary>
    Task<PriceHistoryCoverageReport> GetOptionUnderlyingCoverageAsync(CancellationToken cancellationToken);
}

/// <param name="AsOfDate">Market date the report was made for (contracts expiring before it are left out).</param>
/// <param name="Underlyings">One line per underlying instrument code, ordered by symbol.</param>
public sealed record PriceHistoryCoverageReport(
    DateOnly AsOfDate,
    IReadOnlyList<UnderlyingPriceHistoryCoverage> Underlyings);

/// <param name="TradingDaysStored">Distinct dates with a positive close.</param>
/// <param name="ActiveAdjustmentEvents">Stored adjustment events not superseded, missing or rejected.</param>
/// <param name="Hv30Possible">At least 31 closes (30 log returns) are stored; likewise for 60 and 90.</param>
public sealed record UnderlyingPriceHistoryCoverage(
    string Symbol,
    long InsCode,
    int OpenContracts,
    int TradingDaysStored,
    DateOnly? FirstTradingDate,
    DateOnly? LastTradingDate,
    int ActiveAdjustmentEvents,
    bool Hv30Possible,
    bool Hv60Possible,
    bool Hv90Possible);
