using FinancialCopilot.Application.FinancialData.MarketViews;

namespace FinancialCopilot.UnitTests;

/// <summary>BUG-082: top movers come from the latest session only, without first-day listings (OQ-289 = A).</summary>
public sealed class MarketMoverRankingTests
{
    private static readonly DateOnly Today = new(2026, 12, 2);

    [Fact]
    public void ACompanyThatDidNotTradeInTheLatestSessionIsNotRanked()
    {
        var ranked = MarketMoverRanking.Rank(
        [
            Candidate("کفپارس", 3m, Today),
            Candidate("دلر", -2m, Today),
            // Halted since last week: its last change must not stay on top.
            Candidate("شسم", 14_000m, Today.AddDays(-5)),
            Candidate("فولاد", -9m, Today.AddDays(-1))
        ], count: 3);

        Assert.Equal(["کفپارس"], ranked.Gainers.Select(mover => mover.Symbol));
        Assert.Equal(["دلر"], ranked.Losers.Select(mover => mover.Symbol));
    }

    [Fact]
    public void ACompanyOnItsFirstTradingDayIsNotRanked()
    {
        var ranked = MarketMoverRanking.Rank(
        [
            Candidate("شسم", 14_000m, Today, tradedBefore: false),
            Candidate("کفپارس", 3m, Today),
            Candidate("دلر", 2.5m, Today)
        ], count: 3);

        Assert.Equal(["کفپارس", "دلر"], ranked.Gainers.Select(mover => mover.Symbol));
    }

    [Fact]
    public void WithoutAnyTradeHistoryTheFirstTradingDayRuleIsNotApplied()
    {
        var ranked = MarketMoverRanking.Rank(
        [
            Candidate("کفپارس", 3m, Today, tradedBefore: false),
            Candidate("دلر", -2m, Today, tradedBefore: false)
        ], count: 3);

        Assert.Equal(["کفپارس"], ranked.Gainers.Select(mover => mover.Symbol));
        Assert.Equal(["دلر"], ranked.Losers.Select(mover => mover.Symbol));
    }

    [Fact]
    public void GainersAndLosersAreOrderedAndCapped()
    {
        var ranked = MarketMoverRanking.Rank(
        [
            Candidate("الف", 1m, Today),
            Candidate("ب", 3m, Today),
            Candidate("پ", 2m, Today),
            Candidate("ت", 0m, Today),
            Candidate("ث", -1m, Today),
            Candidate("ج", -3m, Today),
            Candidate("چ", -2m, Today)
        ], count: 2);

        Assert.Equal(["ب", "پ"], ranked.Gainers.Select(mover => mover.Symbol));
        Assert.Equal(["ج", "چ"], ranked.Losers.Select(mover => mover.Symbol));
    }

    [Fact]
    public void NoCandidatesGiveEmptyLists()
    {
        var ranked = MarketMoverRanking.Rank([], count: 3);

        Assert.Empty(ranked.Gainers);
        Assert.Empty(ranked.Losers);
    }

    private static MarketMoverCandidate Candidate(
        string symbol,
        decimal changePercent,
        DateOnly tradingDate,
        bool tradedBefore = true) =>
        new(
            new MarketMover(
                symbol,
                symbol,
                1_000m,
                changePercent,
                new DateTimeOffset(tradingDate.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero),
                IsStale: false,
                tradingDate),
            tradingDate,
            tradedBefore);
}
