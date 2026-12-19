using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;

namespace FinancialCopilot.Application.FinancialData.Technical.Chart;

public sealed record DivergenceResponse(string Status, string? Version = null, DivergenceScan? Data = null,
    double[]? Open = null, double[]? High = null, double[]? Low = null, double[]? Close = null);

public sealed record DivergenceRequest(string Symbol, string Version, string Timeframe, string Basis, string PriceSource = "Close")
{
    // Daily history excludes the live quote. A later observed session proves the prior group has closed,
    // including holiday-shortened weeks. Never infer a close from a wall-clock weekday.
    public static TechnicalSeries? ClosedSeries(IReadOnlyList<AdjustedDailyBar> bars, bool volume, string tf, PriceBasis source = PriceBasis.Close)
    {
        if (bars.Count == 0) return null;
        if (tf == "Daily") return TechnicalSeries.Daily(bars, source, volume);
        if (tf is not ("Weekly" or "Monthly")) return null;
        int Key(DateOnly date) => tf == "Weekly" ? TechnicalRatingVotes.WeekStart(date).DayNumber :
            TechnicalSeries.ShamsiMonthKey(date);
        var last = Key(bars[^1].TradingDate);
        var closed = bars.TakeWhile(b => Key(b.TradingDate) != last).ToArray();
        if (closed.Length == 0) return null;
        var daily = TechnicalSeries.Daily(closed, source, volume);
        return tf == "Weekly" ? daily.ToWeekly() : daily.ToMonthly();
    }
}
