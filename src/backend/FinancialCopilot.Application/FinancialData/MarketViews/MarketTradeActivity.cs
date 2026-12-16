namespace FinancialCopilot.Application.FinancialData.MarketViews;

/// <summary>One company's value traded in one session, in rials.</summary>
public sealed record MarketTradeDay(Guid InstrumentId, DateOnly TradingDate, decimal Value);

/// <summary>
/// Feature 213: the value traded of the listed-company universe in its newest stored session, compared with the
/// average of up to <c>averageSessions</c> earlier sessions, plus the breadth of the latest quote session. Pure, so the
/// rule is tested without a database.
/// </summary>
public static class MarketTradeActivity
{
    public static (IReadOnlyDictionary<Guid, decimal> PerInstrument, MarketSummaryActivity? Activity) From(
        DateOnly latestQuoteSession,
        IReadOnlyCollection<MarketTradeDay> days,
        IReadOnlyCollection<decimal> sessionChanges,
        int averageSessions)
    {
        if (days.Count == 0)
            return (new Dictionary<Guid, decimal>(), null);

        var totals = days
            .GroupBy(day => day.TradingDate)
            .Select(group => (TradingDate: group.Key, Value: group.Sum(day => day.Value)))
            .OrderByDescending(total => total.TradingDate)
            .ToArray();
        var newest = totals[0];
        var earlier = totals.Skip(1).Take(averageSessions).Select(total => total.Value).ToArray();
        // Per-company values belong to the ranked session only; an older session's values would mislabel today's list.
        var perInstrument = newest.TradingDate == latestQuoteSession
            ? days.Where(day => day.TradingDate == latestQuoteSession)
                .GroupBy(day => day.InstrumentId)
                .ToDictionary(group => group.Key, group => group.Max(day => day.Value))
            : new Dictionary<Guid, decimal>();
        return (perInstrument, new MarketSummaryActivity(
            newest.TradingDate,
            newest.Value,
            earlier.Length == 0 ? null : Math.Round(earlier.Average()),
            sessionChanges.Count(change => change > 0),
            sessionChanges.Count(change => change < 0),
            sessionChanges.Count(change => change == 0)));
    }
}
