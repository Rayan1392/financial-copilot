using FinancialCopilot.Application.FinancialData.Technical.Coverage;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Technical;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 199 C1: vote computability and the coverage report.</summary>
public sealed class TechnicalCoverage199Tests
{
    private static readonly DateOnly Saturday = new(2025, 1, 4);

    private static List<CoverageBar> TradingDays(int count, Func<int, bool>? hasOhlc = null)
    {
        var bars = new List<CoverageBar>();
        for (var day = 0; bars.Count < count; day++)
        {
            var date = Saturday.AddDays(day);
            if (date.DayOfWeek is DayOfWeek.Thursday or DayOfWeek.Friday)
                continue;
            bars.Add(new CoverageBar(date, hasOhlc?.Invoke(bars.Count) ?? true));
        }
        return bars;
    }

    [Fact]
    public void There_are_26_votes_15_moving_averages_and_11_oscillators()
    {
        Assert.Equal(26, TechnicalRatingVotes.All.Count);
        Assert.Equal(15, TechnicalRatingVotes.All.Count(vote => vote.Group == RatingVoteGroup.MovingAverage));
        Assert.Equal(26, TechnicalRatingVotes.All.Select(vote => vote.Name).Distinct().Count());
    }

    [Fact]
    public void Daily_and_weekly_counts_follow_bar_count_and_trailing_ohlc()
    {
        var full = TechnicalRatingVotes.Count(TradingDays(250), hasVolume: true);
        Assert.Equal(26, full.Daily);
        // 250 trading days are 50 weeks: SMA/EMA 100 and 200, Ichimoku (52) are missing weekly.
        Assert.Equal(["SMA100", "SMA200", "EMA100", "EMA200", "Ichimoku9-26-52"], full.WeeklyMissing);

        var shortHistory = TechnicalRatingVotes.Count(TradingDays(60), hasVolume: true);
        Assert.Contains("SMA100", shortHistory.DailyMissing);
        Assert.DoesNotContain("Ichimoku9-26-52", shortHistory.DailyMissing); // needs 52 bars (not displaced)
        Assert.DoesNotContain("SMA50", shortHistory.DailyMissing);

        // Open/high/low only on the last 20 bars: high/low votes needing more are missing, close votes are not.
        var closeOnly = TechnicalRatingVotes.Count(TradingDays(250, index => index >= 230), hasVolume: true);
        Assert.Contains("ADX14", closeOnly.DailyMissing);
        Assert.DoesNotContain("WilliamsR14", closeOnly.DailyMissing);
        Assert.DoesNotContain("SMA200", closeOnly.DailyMissing);

        var index = TechnicalRatingVotes.Count(TradingDays(250), hasVolume: false);
        Assert.Equal(25, index.Daily);
    }

    [Fact]
    public void Gauge_rule_needs_80_percent_of_each_group()
    {
        Assert.True(TechnicalCoverageBuilder.GaugeRuleMet(["SMA200", "EMA200", "Ichimoku9-26-52"]));          // 12 of 15
        Assert.False(TechnicalCoverageBuilder.GaugeRuleMet(["SMA100", "SMA200", "EMA100", "EMA200"]));         // 11 of 15
        Assert.False(TechnicalCoverageBuilder.GaugeRuleMet(["ADX14", "AwesomeOscillator", "MACD12-26-9"]));     // 8 of 11
    }

    [Fact]
    public async Task Report_reads_only_current_generations_and_groups_by_raw_codes()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new FinancialIngestionDbContext(new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var now = new DateTimeOffset(2026, 12, 14, 7, 0, 0, TimeSpan.Zero);

        db.TradingInstruments.Add(new TradingInstrumentRow { Id = Guid.NewGuid(), ExternalInstrumentId = Guid.NewGuid(), ProviderName = "TsetmcWebService", InstrumentCode = 5, Symbol = "فولاد", InstrumentIsin = "IRO1FOLD0001", MarketCode = "300", InstrumentKind = "1", IsActive = true, LastSynchronizedAt = now });
        db.AdjustedBarGenerations.AddRange(
            new AdjustedBarGenerationRow { InsCode = 5, Generation = 1, DataVersion = "a", AsOf = Saturday, BuiltAt = now, UpdatedAt = now, SupersededAt = now },
            new AdjustedBarGenerationRow { InsCode = 5, Generation = 2, DataVersion = "b", AsOf = Saturday, BuiltAt = now, UpdatedAt = now });
        var days = TradingDays(300);
        foreach (var (bar, index) in days.Select((bar, index) => (bar, index)))
        {
            db.AdjustedDailyBars.Add(Row(5, 2, bar.TradingDate, index < 10 ? BarDefectFlags.MissingOhlc : BarDefectFlags.None, index == 299 ? BarFactFlags.LimitClose : BarFactFlags.None));
            if (index < 5)
                db.AdjustedDailyBars.Add(Row(5, 1, bar.TradingDate, BarDefectFlags.MissingOhlc, BarFactFlags.None));
        }
        db.MarketCalendarDays.AddRange(
            new MarketCalendarDayRow { TradingDate = Saturday, HasTrades = true },
            new MarketCalendarDayRow { TradingDate = Saturday.AddDays(5), HasTrades = false });
        await db.SaveChangesAsync();

        var source = new EfCoreTechnicalCoverageSource(db);
        var info = Assert.Single(await source.ListBuiltInstrumentsAsync(CancellationToken.None));
        Assert.Equal(("300", "1", "IRO1"), (info.MarketCode, info.InstrumentKind, info.IsinPrefix));
        var bars = (await source.ReadBarsAsync([5], CancellationToken.None))[5];
        Assert.Equal(300, bars.Count);

        var builder = new TechnicalCoverageBuilder();
        builder.Add(info, bars);
        var report = builder.Build(now, await source.AdjustmentEventStatusCountsAsync(CancellationToken.None),
            await source.CalendarAsync(CancellationToken.None), await source.InsCodeLinkStatusCountsAsync(CancellationToken.None), [], includeInstruments: true);

        var group = Assert.Single(report.Groups);
        Assert.Equal((1, 1, 1, 0), (group.Instruments, group.AtLeast1Year, group.DailyAllVotes, group.AtLeast2Years));
        Assert.Equal(96.67m, group.OhlcCompletePercent);
        Assert.Equal(3.33m, group.DefectPercent["MissingOhlc"]);
        Assert.Equal(0.33m, group.FactPercent["LimitClose"]);
        Assert.Equal((2, 1, 1), (report.Calendar.WeekdaysRead, report.Calendar.TradingDays, report.Calendar.Holidays));
        var instrument = Assert.Single(report.Instruments);
        Assert.Equal((26, 10), (instrument.DailyVotes, instrument.MissingOhlcBars));
        Assert.Equal(1, report.VoteAvailability.Single(vote => vote.Vote == "SMA200").DailyInstruments);
        Assert.Equal(0, report.VoteAvailability.Single(vote => vote.Vote == "SMA200").WeeklyInstruments);
    }

    private static AdjustedDailyBarRow Row(long code, int generation, DateOnly date, BarDefectFlags defects, BarFactFlags facts) => new()
    {
        InsCode = code, Generation = generation, TradingDate = date, RawClose = 100, Factor = 1, VolumeFactor = 1, Close = 100,
        FactFlags = (int)facts, DefectFlags = (int)defects
    };
}
