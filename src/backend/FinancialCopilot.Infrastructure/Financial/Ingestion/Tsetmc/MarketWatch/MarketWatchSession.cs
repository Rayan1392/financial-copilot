using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc.MarketWatch;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Tsetmc.MarketWatch;

/// <summary>
/// Feature 177: one read of the TSETMC market watch against the session's cursor. In this slice the only stored
/// market data is the share count; prices, order book and band stay in memory for the shadow comparison.
///
/// A provider failure and an invalid answer are outcomes, not exceptions: the cursor stays where it was and the
/// next read is a full one.
/// </summary>
public sealed class MarketWatchSession(
    ITsetmcMarketWatchClient client,
    MarketWatchSessionState state,
    InstrumentShareCountWriter shareCounts,
    FinancialIngestionDbContext dbContext,
    IOptions<TsetmcMarketWatchOptions> options,
    TimeProvider timeProvider,
    ILogger<MarketWatchSession> logger) : IMarketWatchSession
{
    public const string SyncStateKey = "Tsetmc_MarketWatch";
    public const string PhysicalSourceName = "TsetmcMarketWatch";

    internal static readonly TimeSpan MarketOffset = TimeSpan.FromHours(3.5);
    private readonly TsetmcMarketWatchOptions _options = options.Value;

    public MarketWatchSchedule Schedule => new(
        _options.Enabled, _options.ShadowEnabled, _options.TotalSharesEnabled,
        TimeSpan.FromSeconds(_options.PollIntervalSeconds),
        TimeSpan.FromSeconds(_options.FullReadIntervalSeconds),
        TimeSpan.FromSeconds(_options.ShadowCompareIntervalSeconds));

    public async Task<MarketWatchReadResult> ReadAsync(bool fullOnly, CancellationToken cancellationToken)
    {
        if (!_options.Enabled) return MarketWatchReadResult.Skip("the market watch is switched off");

        var started = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(started.ToOffset(MarketOffset).DateTime);
        var kind = state.NextRead(
            started, today,
            TimeSpan.FromSeconds(_options.ReinitAfterSeconds),
            TimeSpan.FromSeconds(_options.FullReadIntervalSeconds));
        if (kind is null) return MarketWatchReadResult.Skip("the provider's date is not today");
        if (fullOnly && kind == MarketWatchReadKind.Delta) return MarketWatchReadResult.Skip("no full read is due");

        MarketWatchReadResult result;
        try
        {
            result = kind == MarketWatchReadKind.Full
                ? await ReadFullAsync(started, today, cancellationToken)
                : await ReadDeltaAsync(started, cancellationToken);
        }
        catch (MarketWatchCallException exception)
        {
            result = Unaccepted(MarketWatchReadOutcome.Failed, kind.Value, started, exception.Message);
        }

        if (result.Outcome != MarketWatchReadOutcome.Accepted)
        {
            state.MarkFailed();
            logger.LogWarning(
                "Market watch {Kind} read {Outcome}: {Reason}. The next read is a full one.",
                result.Kind, result.Outcome, result.Reason);
            return result;
        }

        logger.LogDebug(
            "Market watch {Kind} read: {Rows} rows, {Skipped} skipped, {Instruments} instruments, provider date {ProviderDate}, {Duration} ms.",
            result.Kind, result.RowsRead, result.RowsSkipped, result.Instruments, result.ProviderDate, (int)result.Duration.TotalMilliseconds);
        await StampAsync(started, timeProvider.GetUtcNow(), cancellationToken);
        return result;
    }

    private async Task<MarketWatchReadResult> ReadFullAsync(DateTimeOffset started, DateOnly today, CancellationToken cancellationToken)
    {
        var parsed = TsetmcMarketWatchParser.Parse(
            await client.GetFullAsync(cancellationToken), MarketWatchReadKind.Full, _options.MinimumFullReadInstruments);
        if (parsed.Answer is not { } answer)
            return Unaccepted(MarketWatchReadOutcome.Refused, MarketWatchReadKind.Full, started, parsed.Refusal);

        // The rows carry no date. The one-instrument answer does, so the newest instrument is asked for it.
        // The full answer may be cached for over a minute, so the one-instrument answer may be newer, never older.
        var newest = answer.Instruments.MaxBy(row => row.Price.TimeAsNumber)!;
        var date = TsetmcMarketWatchParser.ParseInstrumentDate(await client.GetInstrumentAsync(newest.InsCode, cancellationToken));
        if (date is null || date.InsCode != newest.InsCode)
            return Unaccepted(MarketWatchReadOutcome.Refused, MarketWatchReadKind.Full, started, "the date answer is unreadable");
        if (date.Time < newest.Price.Time)
            return Unaccepted(MarketWatchReadOutcome.Refused, MarketWatchReadKind.Full, started,
                "the date answer is older than the full read");

        var now = timeProvider.GetUtcNow();
        state.AcceptFull(answer, date.Date, today, now, now - started);

        var changed = 0;
        if (_options.TotalSharesEnabled)
        {
            try
            {
                changed = await shareCounts.WriteAsync(answer.Instruments, now, cancellationToken);
                if (changed > 0)
                    logger.LogInformation("Market watch share counts: {Changed} instruments set or changed.", changed);
            }
            catch (Exception exception) when (exception is DbUpdateException or InvalidOperationException)
            {
                // The read itself is good; the share counts are written again by the next full read.
                dbContext.ChangeTracker.Clear();
                logger.LogError(exception, "Market watch share counts could not be stored.");
            }
        }

        return new MarketWatchReadResult(
            MarketWatchReadOutcome.Accepted, MarketWatchReadKind.Full, answer.Instruments.Count, answer.RowsRead,
            answer.RowsSkipped, date.Date, date.Date == today, changed, timeProvider.GetUtcNow() - started);
    }

    private async Task<MarketWatchReadResult> ReadDeltaAsync(DateTimeOffset started, CancellationToken cancellationToken)
    {
        var (h, r) = state.Cursor;
        var parsed = TsetmcMarketWatchParser.Parse(
            await client.GetChangesAsync(h, r, cancellationToken), MarketWatchReadKind.Delta, _options.MinimumFullReadInstruments);
        if (parsed.Answer is not { } answer)
            return Unaccepted(MarketWatchReadOutcome.Refused, MarketWatchReadKind.Delta, started, parsed.Refusal);

        var now = timeProvider.GetUtcNow();
        var unknown = state.AcceptDelta(answer, now, now - started);
        var snapshot = state.Snapshot();
        return new MarketWatchReadResult(
            MarketWatchReadOutcome.Accepted, MarketWatchReadKind.Delta, snapshot.Instruments.Count, answer.RowsRead,
            answer.RowsSkipped + unknown, snapshot.ProviderDate, true, 0, now - started);
    }

    private MarketWatchReadResult Unaccepted(
        MarketWatchReadOutcome outcome, MarketWatchReadKind kind, DateTimeOffset started, string? reason) =>
        new(outcome, kind, 0, 0, 0, null, false, 0, timeProvider.GetUtcNow() - started, reason);

    private async Task StampAsync(DateTimeOffset started, DateTimeOffset completed, CancellationToken cancellationToken)
    {
        var row = await dbContext.StockMarketSyncStates.SingleOrDefaultAsync(item => item.Dataset == SyncStateKey, cancellationToken);
        if (row is null)
        {
            row = new StockMarketSyncStateRow { Dataset = SyncStateKey };
            dbContext.StockMarketSyncStates.Add(row);
        }

        row.LogicalVendor = ProviderSources.TsetmcWebService.Vendor.ToString();
        row.PhysicalSource = PhysicalSourceName;
        row.SourceMode = ProviderSources.TsetmcWebService.DefaultMode.ToString();
        row.LastRunStartedAt = started;
        row.LastRunCompletedAt = completed;
        row.Watermark = completed;
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
