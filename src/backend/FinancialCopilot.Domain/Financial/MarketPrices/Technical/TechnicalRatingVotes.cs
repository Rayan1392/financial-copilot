namespace FinancialCopilot.Domain.Financial.MarketPrices.Technical;

public enum RatingVoteGroup
{
    Oscillator,
    MovingAverage
}

/// <summary>What a vote reads from a bar: the close only, high/low/close, or volume as well.</summary>
public enum RatingVoteInput
{
    Close,
    HighLowClose,
    Volume
}

/// <summary>
/// One of TradingView's 26 rating votes (design §1). <paramref name="MinimumBars"/> is the number of bars before the
/// vote has a value under the design's warm-up rule (§4.4: an average exists once it has its period; EMA-type values
/// are still converging) plus the earlier value its rule compares with, where it has one. Equal to the phase-1 engine's
/// real warm-up (TechnicalEngineWarmUp199Tests); Stochastic RSI and Bull Bear Power also need the 50-bar trend SMA.
/// </summary>
public sealed record RatingVote(string Name, RatingVoteGroup Group, RatingVoteInput Input, int MinimumBars);

/// <summary>A bar as the coverage count sees it.</summary>
public readonly record struct CoverageBar(DateOnly TradingDate, bool HasOhlc);

public sealed record VoteCoverage(int Daily, int Weekly, IReadOnlyList<string> DailyMissing, IReadOnlyList<string> WeeklyMissing);

public static class TechnicalRatingVotes
{
    public static IReadOnlyList<RatingVote> All { get; } =
    [
        new("SMA10", RatingVoteGroup.MovingAverage, RatingVoteInput.Close, 10),
        new("SMA20", RatingVoteGroup.MovingAverage, RatingVoteInput.Close, 20),
        new("SMA30", RatingVoteGroup.MovingAverage, RatingVoteInput.Close, 30),
        new("SMA50", RatingVoteGroup.MovingAverage, RatingVoteInput.Close, 50),
        new("SMA100", RatingVoteGroup.MovingAverage, RatingVoteInput.Close, 100),
        new("SMA200", RatingVoteGroup.MovingAverage, RatingVoteInput.Close, 200),
        new("EMA10", RatingVoteGroup.MovingAverage, RatingVoteInput.Close, 10),
        new("EMA20", RatingVoteGroup.MovingAverage, RatingVoteInput.Close, 20),
        new("EMA30", RatingVoteGroup.MovingAverage, RatingVoteInput.Close, 30),
        new("EMA50", RatingVoteGroup.MovingAverage, RatingVoteInput.Close, 50),
        new("EMA100", RatingVoteGroup.MovingAverage, RatingVoteInput.Close, 100),
        new("EMA200", RatingVoteGroup.MovingAverage, RatingVoteInput.Close, 200),
        new("Hull9", RatingVoteGroup.MovingAverage, RatingVoteInput.Close, 11),
        new("VWMA20", RatingVoteGroup.MovingAverage, RatingVoteInput.Volume, 20),
        new("Ichimoku9-26-52", RatingVoteGroup.MovingAverage, RatingVoteInput.HighLowClose, 52),
        new("RSI14", RatingVoteGroup.Oscillator, RatingVoteInput.Close, 16),
        new("Stochastic14-3-3", RatingVoteGroup.Oscillator, RatingVoteInput.HighLowClose, 18),
        new("CCI20", RatingVoteGroup.Oscillator, RatingVoteInput.HighLowClose, 21),
        new("ADX14", RatingVoteGroup.Oscillator, RatingVoteInput.HighLowClose, 29),
        new("AwesomeOscillator", RatingVoteGroup.Oscillator, RatingVoteInput.HighLowClose, 36),
        new("Momentum10", RatingVoteGroup.Oscillator, RatingVoteInput.Close, 12),
        new("MACD12-26-9", RatingVoteGroup.Oscillator, RatingVoteInput.Close, 34),
        new("StochRSI3-3-14-14", RatingVoteGroup.Oscillator, RatingVoteInput.Close, 50),
        new("WilliamsR14", RatingVoteGroup.Oscillator, RatingVoteInput.HighLowClose, 15),
        new("BullBearPower13", RatingVoteGroup.Oscillator, RatingVoteInput.HighLowClose, 50),
        new("UltimateOscillator7-14-28", RatingVoteGroup.Oscillator, RatingVoteInput.HighLowClose, 29)
    ];

    /// <summary>
    /// How many votes have a value on the newest bar, daily and weekly. A close vote needs <c>MinimumBars</c> bars; a
    /// high/low vote also needs open/high/low on each of them; a volume vote is not applicable when the instrument has
    /// no volume (indices). A week (Saturday to Friday) has open/high/low only when every trading day in it has them.
    /// </summary>
    public static VoteCoverage Count(IReadOnlyList<CoverageBar> barsOldestFirst, bool hasVolume)
    {
        ArgumentNullException.ThrowIfNull(barsOldestFirst);
        var weekly = barsOldestFirst
            .GroupBy(bar => WeekStart(bar.TradingDate))
            .OrderBy(group => group.Key)
            .Select(group => new CoverageBar(group.Key, group.All(bar => bar.HasOhlc)))
            .ToList();

        var dailyMissing = Missing(barsOldestFirst, hasVolume);
        var weeklyMissing = Missing(weekly, hasVolume);
        var applicable = All.Count(vote => hasVolume || vote.Input != RatingVoteInput.Volume);
        return new VoteCoverage(applicable - dailyMissing.Count, applicable - weeklyMissing.Count, dailyMissing, weeklyMissing);
    }

    /// <summary>Saturday of the Iranian trading week that holds <paramref name="date"/>.</summary>
    public static DateOnly WeekStart(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 1) % 7));

    private static List<string> Missing(IReadOnlyList<CoverageBar> bars, bool hasVolume)
    {
        // Trailing run of bars with open/high/low, counted from the newest bar.
        var ohlcRun = 0;
        for (var index = bars.Count - 1; index >= 0 && bars[index].HasOhlc; index--)
            ohlcRun++;

        return All
            .Where(vote => hasVolume || vote.Input != RatingVoteInput.Volume)
            .Where(vote => vote.Input == RatingVoteInput.HighLowClose ? ohlcRun < vote.MinimumBars : bars.Count < vote.MinimumBars)
            .Select(vote => vote.Name)
            .ToList();
    }
}
