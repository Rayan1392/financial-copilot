using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;

namespace FinancialCopilot.UnitTests;

/// <summary>BUG-082: the latest-quote projection keeps the quote of the newest trading session.</summary>
public sealed class LatestMarketQuoteReplacementTests
{
    private static readonly DateOnly Session = new(2026, 11, 18);
    private static readonly DateTimeOffset At = DateTimeOffset.Parse("2026-11-18T08:58:00Z");

    [Fact]
    public void AnyQuoteFillsAnEmptySlot() =>
        Assert.True(LatestMarketQuoteReplacement.ShouldReplace(null, "Daily", Session, At));

    [Fact]
    public void ADailyQuoteOfALaterSessionReplacesAnIntradayQuote() =>
        Assert.True(LatestMarketQuoteReplacement.ShouldReplace(
            Stored("Intraday", Session, At), "Daily", Session.AddDays(3), At.AddDays(3)));

    [Theory]
    [InlineData("Daily")]
    [InlineData("Intraday")]
    public void AQuoteOfAnOlderSessionNeverReplacesANewerOne(string incomingKind)
    {
        // A backfill or a late batch can carry a later observation time for an older session.
        Assert.False(LatestMarketQuoteReplacement.ShouldReplace(
            Stored("Daily", Session, At), incomingKind, Session.AddDays(-1), At.AddHours(5)));
        Assert.False(LatestMarketQuoteReplacement.ShouldReplace(
            Stored("Intraday", Session, At), incomingKind, Session.AddDays(-1), At.AddHours(5)));
    }

    [Fact]
    public void WithinOneSessionADailyQuoteDoesNotReplaceAnIntradayQuote() =>
        Assert.False(LatestMarketQuoteReplacement.ShouldReplace(
            Stored("Intraday", Session, At), "Daily", Session, At.AddHours(8)));

    [Fact]
    public void WithinOneSessionAnIntradayQuoteReplacesADailyQuote() =>
        Assert.True(LatestMarketQuoteReplacement.ShouldReplace(
            Stored("Daily", Session, At), "Intraday", Session, At.AddHours(-1)));

    [Theory]
    [InlineData("Intraday")]
    [InlineData("Daily")]
    public void WithinOneSessionTheNewerObservationOfTheSameKindWins(string kind)
    {
        Assert.True(LatestMarketQuoteReplacement.ShouldReplace(Stored(kind, Session, At), kind, Session, At.AddMinutes(1)));
        Assert.True(LatestMarketQuoteReplacement.ShouldReplace(Stored(kind, Session, At), kind, Session, At));
        Assert.False(LatestMarketQuoteReplacement.ShouldReplace(Stored(kind, Session, At), kind, Session, At.AddMinutes(-1)));
    }

    private static LatestMarketQuoteRow Stored(string sourceKind, DateOnly tradingDate, DateTimeOffset asOf) =>
        new()
        {
            Id = Guid.NewGuid(),
            ProviderName = "TsetmcWebService",
            TradingInstrumentId = Guid.NewGuid(),
            LatestPrice = 1_000m,
            SourceKind = sourceKind,
            TradingDate = tradingDate,
            AsOf = asOf
        };
}
