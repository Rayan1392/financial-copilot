using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc.MarketWatch;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Tsetmc.MarketWatch;

/// <summary>What the session holds at one moment; a copy, safe to read while the session goes on.</summary>
public sealed record MarketWatchSnapshot(
    IReadOnlyList<MarketWatchInstrumentRow> Instruments,
    IReadOnlyList<MarketWatchBookLevel> Levels,
    DateOnly? ProviderDate,
    MarketWatchReadKind LastReadKind,
    TimeSpan LastReadDuration,
    int LastRowsSkipped,
    DateTimeOffset? LastAcceptedAt);

/// <summary>
/// Feature 177: the cursor of the market watch session, in memory, one per process. It holds the newest row per
/// instrument and decides whether the next read is full or a delta. Lost on a restart, which starts with a full read.
///
/// A full read is due: on the first read of a day, after a failed or refused read, when the last accepted read is
/// older than the re-init limit, and when the last full read is older than the full-read interval.
/// </summary>
public sealed class MarketWatchSessionState
{
    private readonly object _gate = new();
    private Dictionary<long, MarketWatchInstrumentRow> _instruments = [];
    private Dictionary<(long InsCode, int Level), MarketWatchBookLevel> _levels = [];
    private int _newestTime;
    private long _refId;
    private DateOnly? _day;
    private DateOnly? _providerDate;
    private DateOnly? _stoppedDay;
    private DateTimeOffset? _lastFullAt;
    private DateTimeOffset? _lastAcceptedAt;
    private bool _fullReadRequired;
    private MarketWatchReadKind _lastKind;
    private TimeSpan _lastDuration;
    private int _lastSkipped;

    /// <returns>The kind of the next read; null when the provider's date was not <paramref name="today"/> and the day is over for the session.</returns>
    public MarketWatchReadKind? NextRead(DateTimeOffset now, DateOnly today, TimeSpan reinitAfter, TimeSpan fullReadInterval)
    {
        lock (_gate)
        {
            if (_stoppedDay == today) return null;
            if (_day != today || _lastFullAt is null || _lastAcceptedAt is null || _fullReadRequired ||
                now - _lastAcceptedAt.Value > reinitAfter ||
                now - _lastFullAt.Value >= fullReadInterval)
                return MarketWatchReadKind.Full;
            return MarketWatchReadKind.Delta;
        }
    }

    /// <summary>The cursor as the provider's page sends it: time rounded down to 5, refid to 25.</summary>
    public (int H, long R) Cursor
    {
        get
        {
            lock (_gate) return (5 * (_newestTime / 5), 25 * (_refId / 25));
        }
    }

    public void AcceptFull(MarketWatchAnswer answer, DateOnly providerDate, DateOnly today, DateTimeOffset now, TimeSpan duration)
    {
        lock (_gate)
        {
            _instruments = answer.Instruments.GroupBy(row => row.InsCode).ToDictionary(group => group.Key, group => group.Last());
            _levels = answer.Levels.GroupBy(level => (level.InsCode, level.Level)).ToDictionary(group => group.Key, group => group.Last());
            _newestTime = _instruments.Count == 0 ? 0 : _instruments.Values.Max(row => row.Price.TimeAsNumber);
            _refId = answer.RefId;
            _day = today;
            _providerDate = providerDate;
            _stoppedDay = providerDate == today ? null : today;
            _lastFullAt = now;
            Accepted(MarketWatchReadKind.Full, now, duration, answer.RowsSkipped);
        }
    }

    /// <returns>Price rows of instruments the session does not know; they are ignored, as the provider's page does.</returns>
    public int AcceptDelta(MarketWatchAnswer answer, DateTimeOffset now, TimeSpan duration)
    {
        lock (_gate)
        {
            var unknown = 0;
            foreach (var instrument in answer.Instruments)
            {
                _instruments[instrument.InsCode] = instrument;
                _newestTime = Math.Max(_newestTime, instrument.Price.TimeAsNumber);
            }

            foreach (var price in answer.PriceChanges)
            {
                if (!_instruments.TryGetValue(price.InsCode, out var known))
                {
                    unknown++;
                    continue;
                }

                _instruments[price.InsCode] = known with { Price = price };
                _newestTime = Math.Max(_newestTime, price.TimeAsNumber);
            }

            foreach (var level in answer.Levels)
                _levels[(level.InsCode, level.Level)] = level;

            // The cursor only moves forward; the provider sends 0 when it has nothing newer.
            _refId = Math.Max(_refId, answer.RefId);
            Accepted(MarketWatchReadKind.Delta, now, duration, answer.RowsSkipped);
            return unknown;
        }
    }

    /// <summary>A failed or refused read: the cursor stays and the next read is full.</summary>
    public void MarkFailed()
    {
        lock (_gate) _fullReadRequired = true;
    }

    public MarketWatchSnapshot Snapshot()
    {
        lock (_gate)
            return new MarketWatchSnapshot(
                _instruments.Values.ToArray(), _levels.Values.ToArray(), _providerDate,
                _lastKind, _lastDuration, _lastSkipped, _lastAcceptedAt);
    }

    private void Accepted(MarketWatchReadKind kind, DateTimeOffset now, TimeSpan duration, int skipped)
    {
        _lastAcceptedAt = now;
        _fullReadRequired = false;
        _lastKind = kind;
        _lastDuration = duration;
        _lastSkipped = skipped;
    }
}
