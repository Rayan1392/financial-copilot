namespace FinancialCopilot.Application.FinancialData.MarketViews;

/// <summary>
/// A listed company's latest quote, offered for the «بیشترین رشد / بیشترین افت» ranking.
/// </summary>
/// <param name="TradedBeforeSession">
/// Whether the company has a traded day before <see cref="TradingDate"/>. False on the first trading day of a new
/// listing, whose previous price is the nominal value and whose change is therefore not a daily move.
/// </param>
public sealed record MarketMoverCandidate(MarketMover Mover, DateOnly TradingDate, bool TradedBeforeSession);

public sealed record RankedMarketMovers(
    IReadOnlyCollection<MarketMover> Gainers,
    IReadOnlyCollection<MarketMover> Losers)
{
    /// <summary>Feature 213: highest value traded first; only companies with a stored trade value.</summary>
    public IReadOnlyCollection<MarketMover> ByValue { get; init; } = [];

    /// <summary>Feature 213: companies sharing the top gain, e.g. all at the daily limit (0 when none gained).</summary>
    public int GainersAtLimit { get; init; }

    public int LosersAtLimit { get; init; }
}

/// <summary>
/// Ranks top gainers and losers of the latest trading session (BUG-082). A company whose newest quote belongs to an
/// older session did not trade in the latest one and is not ranked; neither is a company on its first trading day
/// (OQ-289). When no candidate has any earlier traded day, trade history is missing rather than every company being
/// new, so the first-trading-day rule is not applied. Feature 213: with a ±3% range many companies tie at the limit, so
/// ties are ordered by value traded and their number is reported; a third list ranks by value traded.
/// </summary>
public static class MarketMoverRanking
{
    public static RankedMarketMovers Rank(IReadOnlyCollection<MarketMoverCandidate> candidates, int count)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (candidates.Count == 0)
        {
            return new RankedMarketMovers([], []);
        }

        var latestSession = candidates.Max(candidate => candidate.TradingDate);
        var session = candidates.Where(candidate => candidate.TradingDate == latestSession).ToArray();
        var historyAvailable = session.Any(candidate => candidate.TradedBeforeSession);
        var ranked = session
            .Where(candidate => !historyAvailable || candidate.TradedBeforeSession)
            .Select(candidate => candidate.Mover)
            .ToArray();
        var gainers = ranked.Where(mover => mover.ChangePercent > 0)
            .OrderByDescending(mover => mover.ChangePercent)
            .ThenByDescending(mover => mover.TradeValue ?? 0m)
            .ToArray();
        var losers = ranked.Where(mover => mover.ChangePercent < 0)
            .OrderBy(mover => mover.ChangePercent)
            .ThenByDescending(mover => mover.TradeValue ?? 0m)
            .ToArray();
        return new RankedMarketMovers(gainers.Take(count).ToArray(), losers.Take(count).ToArray())
        {
            ByValue = ranked.Where(mover => mover.TradeValue > 0)
                .OrderByDescending(mover => mover.TradeValue)
                .Take(count)
                .ToArray(),
            GainersAtLimit = CountAt(gainers),
            LosersAtLimit = CountAt(losers),
        };
    }

    /// <summary>How many movers share the first one's change, to two decimals (prices round the limit slightly).</summary>
    private static int CountAt(IReadOnlyList<MarketMover> ordered) =>
        ordered.Count == 0
            ? 0
            : ordered.Count(mover => Math.Abs(mover.ChangePercent - ordered[0].ChangePercent) < 0.01m);
}
