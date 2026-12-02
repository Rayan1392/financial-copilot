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
    IReadOnlyCollection<MarketMover> Losers);

/// <summary>
/// Ranks top gainers and losers of the latest trading session (BUG-082). A company whose newest quote belongs to an
/// older session did not trade in the latest one and is not ranked; neither is a company on its first trading day
/// (OQ-289). When no candidate has any earlier traded day, trade history is missing rather than every company being
/// new, so the first-trading-day rule is not applied.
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
        return new RankedMarketMovers(
            ranked.Where(mover => mover.ChangePercent > 0).OrderByDescending(mover => mover.ChangePercent).Take(count).ToArray(),
            ranked.Where(mover => mover.ChangePercent < 0).OrderBy(mover => mover.ChangePercent).Take(count).ToArray());
    }
}
