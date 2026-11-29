namespace FinancialCopilot.Application.FinancialData.MarketPrices;

/// <summary>
/// Stores the day's price band and trading status of option contracts and their underlyings (Feature
/// 169). Callers must check <see cref="IsOperational"/> first.
/// </summary>
public interface IInstrumentTradingStateSyncService
{
    bool IsOperational { get; }

    Task<InstrumentTradingStateSyncResult> SynchronizeAsync(CancellationToken cancellationToken);
}

/// <param name="TradingDate">Market date the rows were stored for.</param>
/// <param name="BandRowsRead">Rows returned by the price-band method over all flows.</param>
/// <param name="StateRowsRead">Rows returned by the status method over all flows.</param>
/// <param name="RowsMalformed">Rows of a tracked instrument without a usable band or status code.</param>
/// <param name="RowsIgnored">Rows of instruments that are neither an option contract nor an underlying.</param>
/// <param name="InstrumentsUpdated">Tracked instruments whose row for the day was written.</param>
/// <param name="RowsRemoved">Rows older than the retention period deleted by this run.</param>
/// <param name="FailedFlows">Flows the provider failed for; their instruments keep their stored rows.</param>
public sealed record InstrumentTradingStateSyncResult(
    DateOnly TradingDate,
    int BandRowsRead,
    int StateRowsRead,
    int RowsMalformed,
    int RowsIgnored,
    int InstrumentsUpdated,
    int RowsRemoved,
    IReadOnlyList<byte> FailedFlows,
    TimeSpan Duration);
