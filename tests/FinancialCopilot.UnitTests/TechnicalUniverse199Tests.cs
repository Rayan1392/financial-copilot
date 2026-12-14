using FinancialCopilot.Application.FinancialData.FundCatalog;
using FinancialCopilot.Application.FinancialData.Technical.Universe;
using FinancialCopilot.Domain.Financial.FundCatalog;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Technical;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 199 B11: universe classification (owner's answers, 2026-12-14) and eligibility.</summary>
public sealed class TechnicalUniverse199Tests
{
    private static TechnicalUniverseDecision Classify(string market, string isin, FundCategory? category = null, string kind = "A") =>
        TechnicalUniverseRules.Classify(new TechnicalCatalogueCodes(market, kind, isin), category);

    [Theory]
    [InlineData("IRO1FOLD0001", TechnicalUniverseClass.Share)]
    [InlineData("IRO3GMNO0001", TechnicalUniverseClass.Share)]
    [InlineData("IRO7VKDO0001", TechnicalUniverseClass.Share)]
    public void Normal_board_tse_ifb_and_base_market_are_shares(string isin, TechnicalUniverseClass expected) =>
        Assert.Equal(new TechnicalUniverseDecision(expected, TechnicalUniverseExclusion.None), Classify("NO", isin));

    [Theory]
    [InlineData("IRO5MSCS0001")] // فماک: not a share (owner)
    [InlineData("IROTABNY0001")] // ابنیه: not a share (owner)
    [InlineData("IRR1FOLD0101")] // right
    [InlineData("IRB3KH020001")] // bond
    [InlineData("IRO9MKBT8571")] // option
    [InlineData("IRK1ZAFR0001")] // commodity certificate
    [InlineData("IRO6MSKZ4111")] // housing facility
    public void Other_prefixes_are_out_of_scope(string isin) =>
        Assert.Equal(TechnicalUniverseExclusion.InstrumentTypeOutOfScope, Classify("NO", isin).Exclusion);

    [Theory]
    [InlineData("OL")]
    [InlineData("BK")]
    [InlineData("BY")]
    public void Only_the_normal_board_is_analysed(string market)
    {
        var decision = Classify(market, "IRO1FOLD0001");
        Assert.Equal((TechnicalUniverseClass.Excluded, TechnicalUniverseExclusion.NotNormalBoard), (decision.Class, decision.Exclusion));
        Assert.False(decision.IsAnalysed);
    }

    [Fact]
    public void Missing_codes_and_indices()
    {
        Assert.Equal(TechnicalUniverseExclusion.MissingCatalogueCodes, Classify("", "").Exclusion);
        Assert.Equal(TechnicalUniverseExclusion.MissingCatalogueCodes, Classify("NO", "").Exclusion);
        Assert.Equal(TechnicalUniverseClass.Index, Classify("ID", "IRX6XTPI0006", kind: "I").Class);
    }

    [Theory]
    [InlineData(FundCategory.EquityActive, TechnicalUniverseClass.EquityFund)]
    [InlineData(FundCategory.EquityIndex, TechnicalUniverseClass.EquityFund)]
    [InlineData(FundCategory.EquitySector, TechnicalUniverseClass.EquityFund)]
    [InlineData(FundCategory.Leveraged, TechnicalUniverseClass.EquityFund)]
    [InlineData(FundCategory.Gold, TechnicalUniverseClass.CommodityFund)]
    [InlineData(FundCategory.Silver, TechnicalUniverseClass.CommodityFund)]
    [InlineData(FundCategory.OtherCommodity, TechnicalUniverseClass.CommodityFund)] // سینرژی (energy)
    [InlineData(FundCategory.Unknown, TechnicalUniverseClass.UnclassifiedFund)]
    public void Funds_follow_their_feature_187_category(FundCategory category, TechnicalUniverseClass expected)
    {
        Assert.Equal(expected, Classify("NO", "IRT1CFIF0001", category).Class);
        Assert.Equal(expected, Classify("NO", "IRTEETFD0001", category).Class);
    }

    [Theory]
    [InlineData(FundCategory.FixedIncome)]
    [InlineData(FundCategory.Mixed)]          // owner: out
    [InlineData(FundCategory.Project)]        // پرند، هورسان: out
    [InlineData(FundCategory.RealEstate)]
    [InlineData(FundCategory.CapitalProtected)]
    public void Other_fund_categories_are_out_of_scope(FundCategory category) =>
        Assert.Equal(TechnicalUniverseExclusion.FundCategoryOutOfScope, Classify("NO", "IRT3FATF0001", category).Exclusion);

    [Fact]
    public void An_unclassified_fund_is_listed_but_not_analysed()
    {
        Assert.False(Classify("NO", "IRT1FPAF0001").IsAnalysed);
        Assert.Equal(TechnicalUniverseClass.UnclassifiedFund, Classify("NO", "IRT1FPAF0001").Class);
    }

    private static readonly IReadOnlyList<DateOnly> Days = Enumerable.Range(0, 60).Select(i => new DateOnly(2026, 9, 1).AddDays(i)).ToList();

    private static TechnicalActivity Traded(IEnumerable<int> dayIndexes, decimal value) =>
        new(dayIndexes.ToDictionary(i => Days[i], _ => value));

    [Fact]
    public void Eligibility_counts_traded_days_and_recent_trading()
    {
        var settings = new TechnicalEligibilitySettings();
        Assert.True(TechnicalEligibilityRules.Evaluate(Days, Traded(Enumerable.Range(15, 45), 10), settings).IsEligible);

        // 44 days with short gaps only (no halt to leave out).
        var few = TechnicalEligibilityRules.Evaluate(Days, Traded(Enumerable.Range(0, 60).Where(i => i % 4 != 0 && i != 59), 10), settings);
        Assert.Equal(TechnicalIneligibility.TooFewTradingDays, few.Reasons);
        Assert.Equal(44, few.TradedDays);

        var halted = TechnicalEligibilityRules.Evaluate(Days, Traded(Enumerable.Range(0, 55), 10), settings);
        Assert.Equal(TechnicalIneligibility.NotTradingNow, halted.Reasons);
        Assert.Equal(Days[54], halted.LastTradedDay);
    }

    [Fact]
    public void One_halt_is_left_out_of_the_traded_day_count_but_scattered_gaps_are_not()
    {
        var settings = new TechnicalEligibilitySettings();

        // شبندر-like: traded 37 days with one 23-day closure → 37 active days need ceil(45 × 37 / 60) = 28.
        var halted = TechnicalEligibilityRules.Evaluate(Days, Traded(Enumerable.Range(0, 10).Concat(Enumerable.Range(33, 27)), 10), settings);
        Assert.True(halted.IsEligible);
        Assert.Equal((37, 23, 28), (halted.TradedDays, halted.LongestHaltMarketDays, halted.RequiredTradedDays));

        // 36 scattered days: no run reaches 5 days, so the full 45 is required.
        var scattered = TechnicalEligibilityRules.Evaluate(Days, Traded(Enumerable.Range(0, 60).Where(i => i % 5 is 0 or 2 or 4), 10), settings);
        Assert.Equal(TechnicalIneligibility.TooFewTradingDays, scattered.Reasons);
        Assert.Equal((0, 45), (scattered.LongestHaltMarketDays, scattered.RequiredTradedDays));

        // A long halt still needs the floor of 20 traded days after it.
        var short_ = TechnicalEligibilityRules.Evaluate(Days, Traded(Enumerable.Range(45, 15), 10), settings);
        Assert.Equal(TechnicalIneligibility.TooFewTradingDays, short_.Reasons);
        Assert.Equal((45, 20), (short_.LongestHaltMarketDays, short_.RequiredTradedDays));

        // A gap shorter than HaltMarketDays is not a halt.
        var gap = TechnicalEligibilityRules.Evaluate(Days, Traded(Enumerable.Range(0, 60).Where(i => i is < 20 or > 23), 10), settings);
        Assert.Equal((0, true), (gap.LongestHaltMarketDays, gap.IsEligible));
        Assert.NotNull(new TechnicalEligibilitySettings(MinimumTradedDaysAfterHalt: 46).Validate());
    }

    [Fact]
    public void Median_value_floor_counts_days_without_trades_as_zero_and_is_off_by_default()
    {
        // 31 of 60 days traded at 100: median of 29 zeros and 31 hundreds is 100.
        var activity = Traded(Enumerable.Range(29, 31), 100);
        Assert.Equal(100, TechnicalEligibilityRules.Evaluate(Days, activity, new()).MedianDailyValueRial);
        Assert.False(TechnicalEligibilityRules.Evaluate(Days, activity, new()).Reasons.HasFlag(TechnicalIneligibility.LowMedianValue));

        var floor = new TechnicalEligibilitySettings(MinimumTradedDays: 0, MinimumMedianDailyValueRial: 101);
        Assert.Equal(TechnicalIneligibility.LowMedianValue, TechnicalEligibilityRules.Evaluate(Days, activity, floor).Reasons);
        Assert.Null(new TechnicalEligibilitySettings().Validate());
        Assert.NotNull(new TechnicalEligibilitySettings(MinimumTradedDays: 61).Validate());
    }

    [Fact]
    public async Task Report_joins_fund_categories_reads_market_days_and_counts_classes()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new FinancialIngestionDbContext(new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var now = new DateTimeOffset(2026, 12, 14, 7, 0, 0, TimeSpan.Zero);

        TradingInstrumentRow Instrument(long code, string symbol, string isin, string market) => new()
        {
            Id = Guid.NewGuid(), ExternalInstrumentId = Guid.NewGuid(), ProviderName = "TsetmcWebService", InstrumentCode = code,
            Symbol = symbol, InstrumentIsin = isin, MarketCode = market, InstrumentKind = "A", IsActive = true, LastSynchronizedAt = now
        };
        var share = Instrument(1, "فولاد", "IRO1FOLD0001", "NO");
        var oddLot = Instrument(2, "فولاد2", "IRO1FOLD0001", "OL");
        var gold = Instrument(3, "طلا", "IRTKLOTF0001", "NO");
        var fixedIncome = Instrument(4, "کیان", "IRT1FKNF0001", "NO");
        var unknownFund = Instrument(5, "پارند", "IRT1FPAF0001", "NO");
        var thin = Instrument(6, "خکم", "IRO3KAMM0001", "NO");
        // 50 fillers so every day counts as a market day.
        var fillers = Enumerable.Range(100, 50).Select(code => Instrument(code, $"x{code}", "IRR1XXXX0001", "NO")).ToList();
        db.TradingInstruments.AddRange([share, oddLot, gold, fixedIncome, unknownFund, thin, .. fillers]);

        var days = Enumerable.Range(0, 70).Select(i => new DateOnly(2026, 9, 1).AddDays(i)).ToList();
        void Trade(TradingInstrumentRow row, DateOnly day, decimal value) => db.DailyInstrumentTrades.Add(new DailyInstrumentTradeRow
        {
            Id = Guid.NewGuid(), ProviderName = "TsetmcWebService", ExternalTradeId = Guid.NewGuid(), TradingInstrumentId = row.Id,
            TradingDate = day, ClosingPrice = 100, Volume = 10, TotalCapital = value, SourceInsertedAt = now
        });
        foreach (var day in days)
        {
            foreach (var filler in fillers) Trade(filler, day, 1);
            Trade(share, day, 5_000);
            Trade(gold, day, 2_000);
        }
        foreach (var day in days.TakeLast(10)) Trade(thin, day, 50);
        await db.SaveChangesAsync();

        var categories = new FakeFundClassifications(
            (gold.Id, FundCategory.Gold), (fixedIncome.Id, FundCategory.FixedIncome), (unknownFund.Id, FundCategory.Unknown));
        var service = new TechnicalUniverseService(new EfCoreTechnicalUniverseSource(db), categories, new TechnicalEligibilitySettings());
        var report = await service.ReportAsync(new TechnicalUniverseRequest(days[^1], IncludeInstruments: true), CancellationToken.None);

        Assert.Equal((60, days[10], days[^1]), (report.MarketDaysInWindow, report.WindowFirstDay, report.WindowLastDay));
        var shares = report.Classes.Single(item => item.Class == TechnicalUniverseClass.Share);
        Assert.Equal((2, 1, 1), (shares.Instruments, shares.Eligible, shares.Ineligibility["TooFewTradingDays"]));
        Assert.Equal(1, report.Classes.Single(item => item.Class == TechnicalUniverseClass.CommodityFund).Eligible);
        Assert.Equal(1, report.Classes.Single(item => item.Class == TechnicalUniverseClass.UnclassifiedFund).Instruments);
        Assert.Equal(0, report.Classes.Single(item => item.Class == TechnicalUniverseClass.UnclassifiedFund).Eligible);
        Assert.Equal(1, report.Exclusions["NotNormalBoard"]);
        Assert.Equal(1, report.Exclusions["FundCategoryOutOfScope"]);
        Assert.Equal(50, report.Exclusions["InstrumentTypeOutOfScope"]);
        Assert.DoesNotContain(report.Instruments, item => item.Class == TechnicalUniverseClass.Excluded);
        var folad = report.Instruments.Single(item => item.InsCode == 1);
        Assert.Equal((60, 5_000m), (folad.TradedDays, folad.MedianDailyValueRial));
    }

    private sealed class FakeFundClassifications(params (Guid InstrumentId, FundCategory Category)[] items) : IFundClassificationStore
    {
        public Task<IReadOnlyList<FundClassification>> LoadAllAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FundClassification>>(items
                .Select(item => FundClassification.Restore(FundListingKey.ForInstrument(item.InstrumentId), item.Category, null,
                    FundClassificationSource.NameRule, "test", null, null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch))
                .ToList());

        public Task SaveAsync(IReadOnlyCollection<FundClassification> classifications, FundCategoryAuditEntry? audit, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }
}
