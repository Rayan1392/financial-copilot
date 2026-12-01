namespace FinancialCopilot.Application.FinancialData.Ingestion;

/// <summary>Feature 177: which answer of the TSETMC market watch a read asked for.</summary>
public enum MarketWatchReadKind
{
    /// <summary>Every instrument and every order-book level.</summary>
    Full,

    /// <summary>What changed since the session's cursor.</summary>
    Delta
}

public enum MarketWatchReadOutcome
{
    /// <summary>The answer was valid and the session moved on.</summary>
    Accepted,

    /// <summary>The answer was invalid as a whole; nothing was taken from it.</summary>
    Refused,

    /// <summary>The call failed (timeout, transport, status, size).</summary>
    Failed,

    /// <summary>No call was made: the feed is off, or the provider's date is not today.</summary>
    Skipped
}

/// <summary>Schedule and switches the worker needs; provider details stay in Infrastructure.</summary>
public sealed record MarketWatchSchedule(
    bool Enabled,
    bool ShadowEnabled,
    bool TotalSharesEnabled,
    TimeSpan PollInterval,
    TimeSpan FullReadInterval,
    TimeSpan ShadowCompareInterval);

public sealed record MarketWatchReadResult(
    MarketWatchReadOutcome Outcome,
    MarketWatchReadKind Kind,
    int Instruments,
    int RowsRead,
    int RowsSkipped,
    DateOnly? ProviderDate,
    bool IsProviderDateToday,
    int ShareCountsChanged,
    TimeSpan Duration,
    string? Reason = null)
{
    public static MarketWatchReadResult Skip(string reason) =>
        new(MarketWatchReadOutcome.Skipped, MarketWatchReadKind.Delta, 0, 0, 0, null, false, 0, TimeSpan.Zero, reason);
}

public sealed record MarketWatchComparisonResult(
    DateOnly TradingDate,
    DateOnly? ProviderDate,
    int InstrumentsRead,
    int Matched,
    int Equal,
    int Different,
    int MarketWatchNewer,
    int WebServiceNewer,
    int OnlyMarketWatch,
    int OnlyWebService,
    int BookLevelsCompared,
    int BookLevelsDifferent,
    int BandsCompared,
    int BandsDifferent);

/// <summary>
/// Feature 177: the session of reads against the TSETMC market watch. It keeps the cursor between calls and decides
/// whether the next read is full or a delta.
/// </summary>
public interface IMarketWatchSession
{
    MarketWatchSchedule Schedule { get; }

    /// <summary>
    /// One read. A provider failure or an invalid answer is returned as an outcome, not thrown.
    /// </summary>
    /// <param name="fullOnly">Skip the call when a delta read would be next (used when only master data is wanted).</param>
    Task<MarketWatchReadResult> ReadAsync(bool fullOnly, CancellationToken cancellationToken);
}

/// <summary>Feature 177: compares the session's state with what the web service stored. Writes only its own table.</summary>
public interface IMarketWatchShadowComparer
{
    /// <returns>Null when the session has no accepted full read yet.</returns>
    Task<MarketWatchComparisonResult?> CompareAsync(CancellationToken cancellationToken);

    Task<int> RemoveOldComparisonsAsync(CancellationToken cancellationToken);
}
