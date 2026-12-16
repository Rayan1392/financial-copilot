using FinancialCopilot.Application.FinancialData.MarketViews;
using FinancialCopilot.Domain.Financial.MarketCalendar;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.MarketViews;
using FinancialCopilot.Infrastructure.Financial.Providers.StockMarketDb;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 213 slice C: market session badge, index points and sparkline, value traded with breadth, movers by value
/// and the number of companies sharing the top change.
/// </summary>
public sealed class MarketSummary213Tests
{
    private static readonly DateOnly Monday = new(2026, 12, 14);
    private static readonly DateOnly Wednesday = new(2026, 12, 16);
    private static readonly DateOnly Thursday = new(2026, 12, 17);
    private static readonly DateOnly NewHoursTuesday = new(2026, 12, 29);

    private static DateTimeOffset Tehran(DateOnly date, string time) =>
        new(date.ToDateTime(TimeOnly.Parse(time)), TimeSpan.FromHours(3.5));

    [Theory]
    [InlineData("08:59", MarketSessionPhase.PreOpen)]
    [InlineData("09:00", MarketSessionPhase.Open)]
    [InlineData("12:30", MarketSessionPhase.Open)]
    [InlineData("12:31", MarketSessionPhase.AfterClose)]
    [InlineData("16:59", MarketSessionPhase.AfterClose)]
    [InlineData("17:00", MarketSessionPhase.Closed)]
    public void APhaseFollowsTheTehranClockOnATradingDay(string time, MarketSessionPhase expected) =>
        Assert.Equal(expected, TehranMarketSession.PhaseAt(Tehran(Monday, time)));

    [Fact]
    public void WednesdaySettlementRunsTo2000() =>
        Assert.Equal(MarketSessionPhase.AfterClose, TehranMarketSession.PhaseAt(Tehran(Wednesday, "19:30")));

    [Fact]
    public void ThursdayIsAHoliday() =>
        Assert.Equal(MarketSessionPhase.Holiday, TehranMarketSession.PhaseAt(Tehran(Thursday, "10:00")));

    [Fact]
    public void FromFeature207TheMarketStaysOpenTo1300()
    {
        Assert.Equal(MarketSessionPhase.Open, TehranMarketSession.PhaseAt(Tehran(NewHoursTuesday, "12:45")));
        Assert.Equal(MarketSessionPhase.AfterClose, TehranMarketSession.PhaseAt(Tehran(NewHoursTuesday, "13:01")));
    }

    [Theory]
    [InlineData(MarketSessionPhase.PreOpen, MarketSessionPhase.PreOpen)]
    [InlineData(MarketSessionPhase.Open, MarketSessionPhase.Holiday)]
    [InlineData(MarketSessionPhase.AfterClose, MarketSessionPhase.Holiday)]
    [InlineData(MarketSessionPhase.Closed, MarketSessionPhase.Holiday)]
    public void ADayWithoutTradesIsAHolidayOnceTheMarketShouldBeOpen(MarketSessionPhase phase, MarketSessionPhase expected) =>
        Assert.Equal(expected, TehranMarketSession.WithoutTradesToday(phase));

    [Fact]
    public void AnOpenMarketWithFreshQuotesIsOpenAndNotLagging()
    {
        var now = Tehran(Monday, "10:30");
        var session = Service(now).ResolveSession(now.AddMinutes(-2), Monday, now.AddMinutes(-20));

        Assert.Equal(MarketSummarySessionState.Open, session.State);
        Assert.False(session.IsLagging);
    }

    [Fact]
    public void AnOpenMarketWithOldQuotesIsLagging()
    {
        var now = Tehran(Monday, "11:30");
        var session = Service(now).ResolveSession(now.AddMinutes(-45), Monday, now.AddMinutes(-20));

        Assert.Equal(MarketSummarySessionState.Open, session.State);
        Assert.True(session.IsLagging);
    }

    [Fact]
    public void JustAfterTheOpenWithoutTodaysQuotesTheFeedIsBehindNotOnHoliday()
    {
        var now = Tehran(Monday, "09:20");
        var session = Service(now).ResolveSession(Tehran(Monday.AddDays(-1), "12:35"), Monday.AddDays(-1), now.AddMinutes(-20));

        Assert.Equal(MarketSummarySessionState.Open, session.State);
        Assert.True(session.IsLagging);
    }

    [Fact]
    public void ATradingDayWithoutAnyQuoteAnHourAfterTheOpenIsAHoliday()
    {
        var now = Tehran(Monday, "11:00");
        var session = Service(now).ResolveSession(Tehran(Monday.AddDays(-1), "12:35"), Monday.AddDays(-1), now.AddMinutes(-20));

        Assert.Equal(MarketSummarySessionState.Holiday, session.State);
        Assert.False(session.IsLagging);
        Assert.Equal(Monday.AddDays(-1), session.LastTradingDate);
    }

    [Fact]
    public void AfterTheSettlementCutoffTheMarketIsClosed()
    {
        var now = Tehran(Monday, "18:00");
        var session = Service(now).ResolveSession(Tehran(Monday, "13:10"), Monday, now.AddMinutes(-20));

        Assert.Equal(MarketSummarySessionState.Closed, session.State);
        Assert.False(session.IsLagging);
    }

    [Theory]
    [InlineData(3_000_000, 2, 58_823.5)]     // 3,000,000 after +2%: 58,823.5 points
    [InlineData(2_940_000, -2, -60_000)]
    public void IndexPointsComeFromTheValueAndItsPercentChange(double value, double percent, double points) =>
        Assert.Equal((decimal)points, MarketSummaryService.PointsSincePreviousSession((decimal)value, (decimal)percent));

    [Fact]
    public void IndexPointsAreUnknownWithoutAPercentChange() =>
        Assert.Null(MarketSummaryService.PointsSincePreviousSession(3_000_000m, null));

    [Fact]
    public void TiesAtTheLimitAreOrderedByValueTradedAndCounted()
    {
        var ranked = MarketMoverRanking.Rank(
        [
            Candidate("الف", 3m, value: 10m),
            Candidate("ب", 2.995m, value: 90m),
            Candidate("پ", 3m, value: 50m),
            Candidate("ت", 1m, value: 500m),
            Candidate("ث", -3m, value: 5m),
            Candidate("ج", -1m, value: null),
        ], count: 3);

        Assert.Equal(["پ", "الف", "ب"], ranked.Gainers.Select(mover => mover.Symbol));
        Assert.Equal(3, ranked.GainersAtLimit);
        Assert.Equal(1, ranked.LosersAtLimit);
        Assert.Equal(["ت", "ب", "پ"], ranked.ByValue.Select(mover => mover.Symbol));
    }

    [Fact]
    public void WithoutMoversTheCountsAreZero()
    {
        var ranked = MarketMoverRanking.Rank([Candidate("الف", 0m, value: 10m)], count: 3);

        Assert.Equal(0, ranked.GainersAtLimit);
        Assert.Equal(0, ranked.LosersAtLimit);
        Assert.Equal(["الف"], ranked.ByValue.Select(mover => mover.Symbol));
    }

    [Fact]
    public void ValueTradedIsTheNewestSessionComparedWithTheAverageOfEarlierOnes()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var (perInstrument, activity) = MarketTradeActivity.From(
            Wednesday,
            [
                new(a, Wednesday, 300m), new(b, Wednesday, 100m),
                new(a, Monday, 150m), new(b, Monday, 50m),
                new(a, Monday.AddDays(-1), 300m),
            ],
            [3m, -1m, 0m, 2m],
            averageSessions: 20);

        Assert.NotNull(activity);
        Assert.Equal(Wednesday, activity.TradingDate);
        Assert.Equal(400m, activity.TradeValue);
        Assert.Equal(250m, activity.TradeValueAverage);
        Assert.Equal((2, 1, 1), (activity.Advancing, activity.Declining, activity.Unchanged));
        Assert.Equal(300m, perInstrument[a]);
    }

    [Fact]
    public void AnOlderTradeSessionKeepsItsDateAndGivesNoPerCompanyValues()
    {
        var (perInstrument, activity) = MarketTradeActivity.From(
            Wednesday,
            [new(Guid.NewGuid(), Monday, 100m)],
            [],
            averageSessions: 20);

        Assert.Equal(Monday, activity!.TradingDate);
        Assert.Null(activity.TradeValueAverage);
        Assert.Empty(perInstrument);
    }

    [Fact]
    public void NoStoredTradesGiveNoActivity() =>
        Assert.Null(MarketTradeActivity.From(Wednesday, [], [1m], averageSessions: 20).Activity);

    [Fact]
    public async Task TheSummaryCarriesIndexHistoryActivityAndMoversByValue()
    {
        var now = Tehran(Wednesday, "11:00");
        await using var db = CreateDb();
        var index = Guid.NewGuid();
        db.TradingInstruments.Add(new TradingInstrumentRow
        {
            Id = index,
            ProviderName = "TsetmcWebService",
            ExternalInstrumentId = StockMarketNamedIndices.All[0].InstrumentRef,
            InstrumentCode = 1,
            Symbol = "شاخص کل",
            Name = "شاخص کل",
            IsActive = true
        });
        var day = Wednesday.AddDays(-2);
        foreach (var (date, value) in new[] { (day, 1_000m), (Wednesday.AddDays(-1), 1_010m), (Wednesday, 1_030m) })
            db.DailyIndexSnapshots.Add(new DailyIndexSnapshotRow
            {
                Id = Guid.NewGuid(),
                ProviderName = "TsetmcWebService",
                TradingInstrumentId = index,
                TradingDate = date,
                Value = value,
                ChangePercent = 2m,
                SourceKind = "Intraday",
                ObservedAt = new DateTimeOffset(date.ToDateTime(new TimeOnly(7, 0)), TimeSpan.Zero)
            });
        var big = Company(db, "فولاد", "فولاد مبارکه");
        var small = Company(db, "کگل", "گل گهر");
        Quote(db, big, 1m, now.AddMinutes(-2));
        Quote(db, small, -2m, now.AddMinutes(-2));
        Traded(db, big, Wednesday, 900m);
        Traded(db, big, Wednesday, 800m, provider: "StockMarketDb"); // the same day from a second provider counts once
        Traded(db, small, Wednesday, 100m);
        Traded(db, big, Monday, 400m);
        Traded(db, small, Monday, 100m);
        await db.SaveChangesAsync();

        var summary = await Service(now, db).GetAsync(CancellationToken.None);

        var total = summary.Indices.First();
        Assert.Equal([1_000m, 1_010m, 1_030m], total.History);
        Assert.Equal(20.2m, total.ChangeValue);
        Assert.Equal(MarketSummarySessionState.Open, summary.Session!.State);
        Assert.Equal(1_000m, summary.Activity!.TradeValue);
        Assert.Equal(500m, summary.Activity.TradeValueAverage);
        Assert.Equal((1, 1), (summary.Activity.Advancing, summary.Activity.Declining));
        Assert.Equal(["فولاد", "کگل"], summary.TopByValue.Select(mover => mover.Symbol));
        Assert.Equal(900m, summary.TopByValue.First().TradeValue);
    }

    private static MarketMoverCandidate Candidate(string symbol, decimal changePercent, decimal? value) =>
        new(
            new MarketMover(symbol, symbol, 1_000m, changePercent, Tehran(Wednesday, "10:00"), false, Wednesday, value),
            Wednesday,
            TradedBeforeSession: true);

    private static Guid Company(FinancialIngestionDbContext db, string symbol, string name)
    {
        var companyId = Guid.NewGuid();
        db.NoavaranEligibleCompanies.Add(new NoavaranEligibleCompanyRow
        {
            Id = companyId,
            ProviderName = "NoavaranCurrentApi",
            ExternalCompanyId = companyId.ToString("N"),
            Name = name,
            CompanySymbol = symbol,
            TseSymbol = symbol
        });
        var instrumentId = Guid.NewGuid();
        db.TradingInstruments.Add(new TradingInstrumentRow
        {
            Id = instrumentId,
            ProviderName = "TsetmcWebService",
            ExternalInstrumentId = Guid.NewGuid(),
            InstrumentCode = Random.Shared.NextInt64(),
            Symbol = symbol,
            Name = name,
            NormalizedCompanyId = companyId,
            IsActive = true
        });
        return instrumentId;
    }

    private static void Quote(FinancialIngestionDbContext db, Guid instrumentId, decimal changePercent, DateTimeOffset asOf) =>
        db.LatestMarketQuotes.Add(new LatestMarketQuoteRow
        {
            Id = Guid.NewGuid(),
            ProviderName = "TsetmcWebService",
            TradingInstrumentId = instrumentId,
            LatestPrice = 1_000m,
            PriceChangePercentage = changePercent,
            SourceKind = "Intraday",
            TradingDate = Wednesday,
            AsOf = asOf
        });

    private static void Traded(
        FinancialIngestionDbContext db,
        Guid instrumentId,
        DateOnly date,
        decimal value,
        string provider = "TsetmcWebService") =>
        db.DailyInstrumentTrades.Add(new DailyInstrumentTradeRow
        {
            Id = Guid.NewGuid(),
            ProviderName = provider,
            ExternalTradeId = Guid.NewGuid(),
            TradingInstrumentId = instrumentId,
            TradingDate = date,
            ClosingPrice = 1_000m,
            LastTradedPrice = 1_000m,
            PriceYesterday = 1_000m,
            Volume = 10_000m,
            TotalCapital = value,
            SourceInsertedAt = Tehran(date, "13:00")
        });

    private static MarketSummaryService Service(DateTimeOffset now, FinancialIngestionDbContext? db = null)
    {
        var options = Options.Create(new MarketViewOptions());
        return new MarketSummaryService(
            db ?? CreateDb(),
            new MemoryMarketViewCache(new MemoryCache(new MemoryCacheOptions()), options),
            options,
            new FixedTimeProvider(now));
    }

    private static FinancialIngestionDbContext CreateDb() => new(new DbContextOptionsBuilder<FinancialIngestionDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
