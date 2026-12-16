using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.FinancialData.MarketViews;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Billing.Contracts;
using FinancialCopilot.Domain.Financial.MarketCalendar;
using FinancialCopilot.Domain.Financial.ValueObjects;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Providers.StockMarketDb;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.Financial.MarketViews;

public sealed class MarketViewOptions
{
    public const string SectionName = "MarketViews";

    public int DefaultWatchlistSymbolLimit { get; init; } = 20;

    public int StaleAfterMinutes { get; init; } = 15;

    public int SummaryCacheSeconds { get; init; } = 30;

    public int TopMoverCount { get; init; } = 3;

    public bool PulseEnabled { get; init; } = true;

    public int PulseCadenceMinutes { get; init; } = 5;

    public int PulseIndustryDriverCount { get; init; } = 3;

    public int PulseHistoryPageSize { get; init; } = 20;

    public string[] PulseSegments { get; init; } = ["all"];
}

public sealed class MemoryMarketViewCache(
    IMemoryCache cache,
    IOptions<MarketViewOptions> options) : IMarketViewCache
{
    private const string SummaryKey = "market-view:summary:v1";
    private readonly MarketViewOptions _options = options.Value;

    public Task<MarketSummary?> GetSummaryAsync(CancellationToken cancellationToken) =>
        Task.FromResult(cache.TryGetValue(SummaryKey, out MarketSummary? summary) ? summary : null);

    public Task SetSummaryAsync(MarketSummary summary, CancellationToken cancellationToken)
    {
        cache.Set(SummaryKey, summary, TimeSpan.FromSeconds(_options.SummaryCacheSeconds));
        return Task.CompletedTask;
    }

    public Task InvalidateAsync(CancellationToken cancellationToken)
    {
        cache.Remove(SummaryKey);
        return Task.CompletedTask;
    }
}

public sealed class WatchlistService(
    FinancialIngestionDbContext dbContext,
    IMarketDataProvider marketDataProvider,
    IBillableAccountResolver accountResolver,
    IPlanCapabilityService planCapabilities,
    IOptions<MarketViewOptions> options,
    TimeProvider timeProvider) : IWatchlistService
{
    private const string WatchlistCapability = "Watchlist.Symbols";
    private readonly MarketViewOptions _options = options.Value;

    public async Task<WatchlistView> GetAsync(CurrentActor actor, CancellationToken cancellationToken)
    {
        var followedSymbols = await dbContext.FollowedSymbols
            .AsNoTracking()
            .Where(row =>
                row.TenantId == actor.TenantId &&
                row.ActorId == actor.ActorId &&
                row.ActorType == actor.ActorType.ToString())
            .OrderBy(row => row.FollowedAtUtc)
            .Select(row => row.Symbol)
            .ToArrayAsync(cancellationToken);

        if (followedSymbols.Length > 0)
        {
            return await BuildViewAsync(followedSymbols, cancellationToken);
        }

        var symbols = await dbContext.WatchlistSymbols
            .AsNoTracking()
            .Where(row =>
                row.TenantId == actor.TenantId &&
                row.ActorId == actor.ActorId &&
                row.ActorType == actor.ActorType.ToString())
            .OrderBy(row => row.Position)
            .Select(row => row.Symbol)
            .ToArrayAsync(cancellationToken);
        return await BuildViewAsync(symbols, cancellationToken);
    }

    public async Task<WatchlistView> UpdateAsync(
        CurrentActor actor,
        IReadOnlyCollection<string> symbols,
        CancellationToken cancellationToken)
    {
        var normalized = symbols
            .Select(symbol => symbol.Trim().ToUpperInvariant())
            .Where(symbol => symbol.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (normalized.Any(symbol => symbol.Length > 64))
        {
            throw new ArgumentException("Watchlist symbols must not exceed 64 characters.", nameof(symbols));
        }

        var account = await accountResolver.ResolveAsync(
            new BillableActorContext(
                actor.ActorId,
                actor.TenantId,
                actor.UserId,
                actor.ApiClientId,
                ExternalUserId: null),
            cancellationToken);
        var limit = await planCapabilities.GetLimitAsync(account, WatchlistCapability, cancellationToken)
            ?? _options.DefaultWatchlistSymbolLimit;
        if (normalized.Length > limit)
        {
            throw new ArgumentException($"The active subscription plan allows at most {limit} watchlist symbols.", nameof(symbols));
        }

        // Spec 068: Symbols table removed. Fall back to Companies rows for symbol validation.
        var knownSymbols = await dbContext.TradingInstruments
            .AsNoTracking()
            .Where(row => row.IsActive && normalized.Contains(row.Symbol))
            .Select(row => row.Symbol)
            .Union(dbContext.Companies.AsNoTracking()
                .Where(row => row.TseSymbol != null && normalized.Contains(row.TseSymbol))
                .Select(row => row.TseSymbol!))
            .ToArrayAsync(cancellationToken);
        var known = knownSymbols.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unknown = normalized.Where(symbol => !known.Contains(symbol)).ToArray();
        if (unknown.Length > 0)
        {
            throw new ArgumentException($"Unknown watchlist symbols: {string.Join(", ", unknown)}.", nameof(symbols));
        }

        var existing = await dbContext.WatchlistSymbols
            .Where(row =>
                row.TenantId == actor.TenantId &&
                row.ActorId == actor.ActorId &&
                row.ActorType == actor.ActorType.ToString())
            .ToListAsync(cancellationToken);
        dbContext.WatchlistSymbols.RemoveRange(existing);
        dbContext.WatchlistSymbols.AddRange(normalized.Select((symbol, index) => new WatchlistSymbolRow
        {
            Id = Guid.NewGuid(),
            TenantId = actor.TenantId,
            ActorId = actor.ActorId,
            ActorType = actor.ActorType.ToString(),
            Symbol = symbol,
            Position = index,
            CreatedAt = timeProvider.GetUtcNow()
        }));
        await dbContext.SaveChangesAsync(cancellationToken);
        return await BuildViewAsync(normalized, cancellationToken);
    }

    private async Task<WatchlistView> BuildViewAsync(
        IReadOnlyCollection<string> symbols,
        CancellationToken cancellationToken)
    {
        if (symbols.Count == 0)
        {
            return new WatchlistView([], null);
        }

        // Use the same canonical resolver as AI/scanner price lookups. It checks today's
        // IntradayTradeSnapshots first, then daily trades, then the quote projection. The
        // watchlist must not resolve prices through a separate instrument-id-only query because
        // company-linked instruments can differ from the instrument row whose ticker is shown.
        var requested = symbols
            .Select(symbol => new SymbolCode(symbol))
            .ToArray();
        var quoteResult = await marketDataProvider.GetLatestQuotesAsync(requested, cancellationToken);
        var observations = quoteResult.Observations
            .ToDictionary(item => item.SymbolCode.Value, StringComparer.OrdinalIgnoreCase);
        var staleBefore = timeProvider.GetUtcNow().AddMinutes(-_options.StaleAfterMinutes);
        var result = symbols.Select(symbol =>
        {
            observations.TryGetValue(symbol, out var observation);
            return new WatchlistQuote(
                symbol,
                observation?.LatestPrice,
                observation?.PriceChangePercentage,
                observation?.AsOf,
                observation?.SourceLabel,
                observation is not null &&
                    (observation.Source != MarketQuoteSource.LiveQuote || observation.AsOf < staleBefore),
                observation is null || observation.TradingDate == default ? null : observation.TradingDate);
        }).ToArray();
        var timestamps = result.Select(item => item.AsOf).OfType<DateTimeOffset>().ToArray();
        return new WatchlistView(result, timestamps.Length == 0 ? null : timestamps.Max());
    }
}

public sealed class MarketSummaryService(
    FinancialIngestionDbContext dbContext,
    IMarketViewCache cache,
    IOptions<MarketViewOptions> options,
    TimeProvider timeProvider) : IMarketSummaryService
{
    private readonly MarketViewOptions _options = options.Value;

    public async Task<MarketSummary> GetAsync(CancellationToken cancellationToken)
    {
        var cached = await cache.GetSummaryAsync(cancellationToken);
        if (cached is not null)
        {
            return cached;
        }

        // The summary shows exactly the six governed named indices (شاخص کل, کل فرابورس, ...)
        // owned by StockMarketNamedIndices, in catalog order — not whatever index instruments
        // happen to exist in the dimension.
        var namedRefs = StockMarketNamedIndices.InstrumentRefs.ToArray();
        var namedTsetmcCodes = StockMarketNamedIndices.TsetmcInstrumentCodes.ToArray();
        var latestIndexSnapshots = await (
            from snapshot in dbContext.DailyIndexSnapshots.AsNoTracking()
            join instrument in dbContext.TradingInstruments.AsNoTracking()
                on snapshot.TradingInstrumentId equals instrument.Id
            where namedRefs.Contains(instrument.ExternalInstrumentId) ||
                namedTsetmcCodes.Contains(instrument.InstrumentCode)
            select new
            {
                instrument.ExternalInstrumentId,
                instrument.InstrumentCode,
                instrument.Symbol,
                snapshot.TradingDate,
                snapshot.Value,
                snapshot.ChangePercent,
                snapshot.ObservedAt,
                snapshot.SourceKind
            })
            .ToListAsync(cancellationToken);
        var latestIndicesByRef = latestIndexSnapshots
            .GroupBy(row => row.ExternalInstrumentId)
            .ToDictionary(
                group => group.Key,
                group => group
                    .OrderByDescending(row => row.ObservedAt)
                    .First());
        var indices = new List<MarketIndexObservation>(StockMarketNamedIndices.All.Count);
        foreach (var named in StockMarketNamedIndices.All)
        {
            var snapshot = latestIndicesByRef.TryGetValue(named.InstrumentRef, out var stockMarketDbSnapshot)
                ? stockMarketDbSnapshot
                : named.TsetmcInstrumentCode.HasValue
                    ? latestIndexSnapshots
                        .Where(row => row.InstrumentCode == named.TsetmcInstrumentCode.Value)
                        .OrderByDescending(row => row.ObservedAt)
                        .FirstOrDefault()
                    : null;
            if (snapshot is null) continue;
            // Feature 213: the last sessions for the sparkline, one value per session (its newest observation).
            var history = latestIndexSnapshots
                .Where(row => row.ExternalInstrumentId == snapshot.ExternalInstrumentId && row.Value is not null)
                .GroupBy(row => row.TradingDate)
                .OrderByDescending(group => group.Key)
                .Take(IndexHistorySessions)
                .Select(group => group.OrderByDescending(row => row.ObservedAt).First().Value!.Value)
                .Reverse()
                .ToArray();
            indices.Add(new MarketIndexObservation(
                snapshot.Symbol,
                named.PersianName,
                snapshot.Value,
                snapshot.ChangePercent,
                snapshot.ObservedAt,
                snapshot.SourceKind,
                ChangeValue: PointsSincePreviousSession(snapshot.Value, snapshot.ChangePercent),
                History: history.Length >= 2 ? history : null));
        }
        // Top gainers and losers come only from listed operating companies (the NoavaranEligibleCompanies
        // universe), never from options, futures, funds, bonds or other instruments in the quote feed.
        // A quote belongs to a company the same way the canonical price resolver links them: through the
        // instrument's company link, or through the company's ticker when that link is missing. TSETMC's
        // IsActive ("Valid") flag is false for many listed companies, so it does not decide the universe.
        var companyLinkedQuotes =
            from company in dbContext.NoavaranEligibleCompanies.AsNoTracking()
            join instrument in dbContext.TradingInstruments.AsNoTracking()
                on company.Id equals instrument.NormalizedCompanyId
            join quote in dbContext.LatestMarketQuotes.AsNoTracking()
                on instrument.Id equals quote.TradingInstrumentId
            where company.TseSymbol != null
            select new { CompanyId = company.Id, company.TseSymbol, company.Name, quote };
        var tickerLinkedQuotes =
            from company in dbContext.NoavaranEligibleCompanies.AsNoTracking()
            join instrument in dbContext.TradingInstruments.AsNoTracking()
                on company.TseSymbol equals instrument.Symbol
            join quote in dbContext.LatestMarketQuotes.AsNoTracking()
                on instrument.Id equals quote.TradingInstrumentId
            where company.TseSymbol != null
            select new { CompanyId = company.Id, company.TseSymbol, company.Name, quote };
        var quoteRows = await companyLinkedQuotes
            .Concat(tickerLinkedQuotes)
            .ToListAsync(cancellationToken);
        var staleBefore = timeProvider.GetUtcNow().AddMinutes(-_options.StaleAfterMinutes);
        var latestQuotes = quoteRows
            .GroupBy(row => row.CompanyId)
            .Select(group => group.OrderByDescending(row => row.quote.AsOf).First())
            .ToArray();
        var tradedBeforeSession = await InstrumentsTradedBeforeLatestSessionAsync(latestQuotes
            .Select(row => (row.quote.TradingInstrumentId, row.quote.TradingDate))
            .ToArray(), cancellationToken);
        var latestSession = latestQuotes.Length == 0 ? (DateOnly?)null : latestQuotes.Max(row => row.quote.TradingDate);
        var sessionQuotes = latestQuotes.Where(row => row.quote.TradingDate == latestSession).ToArray();
        var (tradeValues, activity) = await TradeActivityAsync(
            latestSession,
            latestQuotes.Select(row => row.quote.TradingInstrumentId).Distinct().ToList(),
            sessionQuotes.Select(row => row.quote.PriceChangePercentage).ToArray(),
            cancellationToken);
        var candidates = latestQuotes
            .Select(row => new MarketMoverCandidate(
                new MarketMover(
                    row.TseSymbol!,
                    row.Name,
                    row.quote.LatestPrice,
                    row.quote.PriceChangePercentage,
                    row.quote.AsOf,
                    row.quote.AsOf < staleBefore,
                    row.quote.TradingDate == default ? null : row.quote.TradingDate,
                    row.quote.TradingDate == latestSession &&
                    tradeValues.TryGetValue(row.quote.TradingInstrumentId, out var tradeValue)
                        ? tradeValue
                        : null),
                row.quote.TradingDate,
                tradedBeforeSession.Contains(row.quote.TradingInstrumentId)))
            .ToArray();
        var movers = MarketMoverRanking.Rank(candidates, _options.TopMoverCount);
        var timestamps = indices.Select(row => row.AsOf)
            .Concat(movers.Gainers.Concat(movers.Losers).Select(row => row.AsOf))
            .ToArray();
        var summary = new MarketSummary(
            indices,
            movers.Gainers,
            movers.Losers,
            timestamps.Length == 0 ? null : timestamps.Max(),
            RealMoneyFlow: null,
            TrendingIndustries: null,
            Insight: null)
        {
            Session = ResolveSession(
                latestQuotes.Length == 0 ? null : latestQuotes.Max(row => row.quote.AsOf),
                latestSession,
                staleBefore),
            Activity = activity,
            TopByValue = movers.ByValue,
            GainersAtLimit = movers.GainersAtLimit,
            LosersAtLimit = movers.LosersAtLimit,
        };
        await cache.SetSummaryAsync(summary, cancellationToken);
        return summary;
    }

    /// <summary>Sessions in an index sparkline (Feature 213).</summary>
    private const int IndexHistorySessions = 20;

    /// <summary>Earlier sessions averaged for the value-traded comparison (Feature 213).</summary>
    private const int TradeValueAverageSessions = 20;

    /// <summary>Calendar days read for 20 earlier sessions (about 5 trading days a week, plus holidays).</summary>
    private const int TradeValueLookbackDays = 45;

    /// <summary>
    /// A feed that has not delivered the first quote of the day this long after the open is behind, not a holiday
    /// (Feature 213); after it, a trading day without any quote of the day is a holiday the clock does not know.
    /// </summary>
    private static readonly TimeSpan OpeningGrace = TimeSpan.FromMinutes(60);

    /// <summary>The index points since the previous session, from the value and its percent change.</summary>
    internal static decimal? PointsSincePreviousSession(decimal? value, decimal? changePercent) =>
        value is { } current && changePercent is { } percent && percent != -100m
            ? Math.Round(current * percent / (100m + percent), 1)
            : null;

    internal MarketSummarySession ResolveSession(
        DateTimeOffset? lastDataAt,
        DateOnly? lastTradingDate,
        DateTimeOffset staleBefore)
    {
        var now = timeProvider.GetUtcNow();
        var today = TehranMarketHours.TehranDate(now);
        var phase = TehranMarketSession.PhaseAt(now);
        var tradedToday = lastTradingDate == today;
        var lagging = false;
        if (!tradedToday && phase is not (MarketSessionPhase.PreOpen or MarketSessionPhase.Holiday))
        {
            var opensAt = TehranMarketHours.On(today).Open.ToTimeSpan();
            var sinceOpen = TehranMarketHours.TehranTime(now).ToTimeSpan() - opensAt;
            if (phase == MarketSessionPhase.Open && sinceOpen < OpeningGrace)
                lagging = true;
            else
                phase = TehranMarketSession.WithoutTradesToday(phase);
        }

        if (phase == MarketSessionPhase.Open && lastDataAt is { } at && at < staleBefore)
            lagging = true;

        return new MarketSummarySession(
            phase switch
            {
                MarketSessionPhase.PreOpen => MarketSummarySessionState.PreOpen,
                MarketSessionPhase.Open => MarketSummarySessionState.Open,
                MarketSessionPhase.AfterClose => MarketSummarySessionState.AfterClose,
                MarketSessionPhase.Closed => MarketSummarySessionState.Closed,
                _ => MarketSummarySessionState.Holiday,
            },
            lastDataAt,
            lastTradingDate,
            lagging);
    }

    /// <summary>
    /// Feature 213: value traded per company in the latest session, and the universe's value traded with breadth. The
    /// session is the latest one that has stored daily trades, so a feed that stores trades only after the close still
    /// shows the last complete session with its date. One query on the (TradingInstrumentId, TradingDate) index; a day
    /// stored by two providers counts once (its larger value), so the sums do not double.
    /// </summary>
    private async Task<(IReadOnlyDictionary<Guid, decimal> PerInstrument, MarketSummaryActivity? Activity)>
        TradeActivityAsync(
            DateOnly? latestSession,
            List<Guid> instrumentIds,
            IReadOnlyCollection<decimal> sessionChanges,
            CancellationToken cancellationToken)
    {
        if (latestSession is not { } session || instrumentIds.Count == 0)
            return (new Dictionary<Guid, decimal>(), null);

        var from = session.AddDays(-TradeValueLookbackDays);
        var days = await dbContext.DailyInstrumentTrades.AsNoTracking()
            .Where(trade => instrumentIds.Contains(trade.TradingInstrumentId) &&
                trade.TradingDate >= from &&
                trade.TradingDate <= session &&
                trade.TotalCapital > 0)
            .GroupBy(trade => new { trade.TradingInstrumentId, trade.TradingDate })
            .Select(group => new
            {
                group.Key.TradingInstrumentId,
                group.Key.TradingDate,
                Value = group.Max(trade => trade.TotalCapital)
            })
            .ToListAsync(cancellationToken);
        return MarketTradeActivity.From(
            session,
            days.Select(day => new MarketTradeDay(day.TradingInstrumentId, day.TradingDate, day.Value)).ToArray(),
            sessionChanges,
            TradeValueAverageSessions);
    }

    /// <summary>
    /// Instruments of the latest session that had a traded day before it. Only the latest session is ranked, so
    /// only its instruments are asked about; the query uses the (TradingInstrumentId, TradingDate) index.
    /// </summary>
    private async Task<HashSet<Guid>> InstrumentsTradedBeforeLatestSessionAsync(
        IReadOnlyCollection<(Guid InstrumentId, DateOnly TradingDate)> quotes,
        CancellationToken cancellationToken)
    {
        if (quotes.Count == 0)
        {
            return [];
        }

        var latestSession = quotes.Max(quote => quote.TradingDate);
        var instrumentIds = quotes
            .Where(quote => quote.TradingDate == latestSession)
            .Select(quote => quote.InstrumentId)
            .Distinct()
            .ToList();
        var traded = await dbContext.DailyInstrumentTrades.AsNoTracking()
            .Where(trade => instrumentIds.Contains(trade.TradingInstrumentId) &&
                trade.TradingDate < latestSession &&
                trade.Volume > 0)
            .Select(trade => trade.TradingInstrumentId)
            .Distinct()
            .ToListAsync(cancellationToken);
        return traded.ToHashSet();
    }
}
