using FinancialCopilot.Application.FinancialData.GreenValueBuyers;
using Microsoft.EntityFrameworkCore;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.FollowedSymbols;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Domain.Financial.Periods;
using FinancialCopilot.Application.FinancialData.ProfessionalScanners;
using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Application.FinancialData.Technical.Overview;
using FinancialCopilot.Application.FinancialData.Technical.Screen;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 199 phase 1 F/G: the technical screen over stored snapshots, its chat phrasings and ready filters.</summary>
public sealed class TechnicalScreen199Tests
{
    private static readonly DateOnly D0 = new(2026, 12, 14);
    private static readonly DateOnly D1 = new(2026, 12, 13);
    private static readonly DateOnly D2 = new(2026, 12, 10);

    [Fact]
    public async Task Every_condition_must_hold_and_ineligible_rows_are_left_out_but_counted()
    {
        var reader = new FakeReader();
        reader.Add(1, "الف", D0, rsi: 25, summary: 0.6, sma200: 4);
        reader.Add(2, "ب", D0, rsi: 25, summary: 0.2, sma200: -3);
        reader.Add(3, "پ", D0, rsi: 45, summary: 0.6, sma200: 4);
        reader.Add(4, "ت", D0, rsi: 20, summary: 0.7, sma200: 1, eligible: false);
        var query = new TechnicalScreenQuery(reader);

        var result = await query.ExecuteAsync(new TechnicalScreenRequest(
            [new RsiCondition(TechnicalTimeframe.Daily, 30, Below: true), new MaPositionCondition(TechnicalTimeframe.Daily, "SMA200", Above: true)]),
            CancellationToken.None);

        Assert.Equal(TechnicalScreenStatus.Ready, result.Status);
        Assert.Equal(D0, result.AsOf);
        var row = Assert.Single(result.Rows);
        Assert.Equal("الف", row.Symbol);
        Assert.Equal(2, row.Explanations.Count);
        Assert.Contains("RSI", row.Explanations[0]);
        Assert.Contains("میانگین ساده ۲۰۰", row.Explanations[1]);
        Assert.Equal(1, result.Ineligible);
    }

    [Fact]
    public async Task Rows_of_an_older_date_and_gauges_without_needle_never_match()
    {
        var reader = new FakeReader();
        reader.Add(1, "الف", D0, summary: 0.8);
        reader.Add(2, "ب", D1, summary: 0.8);
        reader.Add(3, "پ", D0, summary: 0.8, needle: false);
        var result = await new TechnicalScreenQuery(reader).ExecuteAsync(new TechnicalScreenRequest(
            [new RatingCondition(TechnicalTimeframe.Daily, TechnicalGauge.Summary, Positive: true, StrongOnly: true)]), CancellationToken.None);

        Assert.Equal(["الف"], result.Rows.Select(row => row.Symbol));
    }

    [Fact]
    public async Task Crossings_are_found_inside_the_window_and_ordered_youngest_first_then_by_rating()
    {
        var reader = new FakeReader();
        foreach (var date in new[] { D0, D1, D2 })
        {
            reader.Add(1, "الف", date, summary: 0.2);
            reader.Add(2, "ب", date, summary: 0.9);
            reader.Add(3, "پ", date, summary: 0.5);
            reader.Add(4, "ت", date, summary: 0.5);
        }

        reader.Signals.Add(Cross(1, D0));
        reader.Signals.Add(Cross(2, D1));
        reader.Signals.Add(Cross(3, D0));
        reader.Signals.Add(Cross(4, D2, failed: true));
        var query = new TechnicalScreenQuery(reader);
        var golden = new MaCrossCondition(TechnicalTimeframe.Daily, MaCrossCondition.GoldenCross, CrossDirection.Up, WithinBars: 3);

        var first = await query.ExecuteAsync(new TechnicalScreenRequest([golden]), CancellationToken.None);
        var second = await query.ExecuteAsync(new TechnicalScreenRequest([golden]), CancellationToken.None);

        Assert.Equal(["پ", "الف", "ب"], first.Rows.Select(row => row.Symbol));
        Assert.Equal(first.Rows.Select(row => row.InsCode), second.Rows.Select(row => row.InsCode));
        Assert.Contains("تقاطع طلایی", first.Rows[0].Explanations[0]);

        var today = await query.ExecuteAsync(new TechnicalScreenRequest([golden with { WithinBars = 1 }]), CancellationToken.None);
        Assert.Equal(["پ", "الف"], today.Rows.Select(row => row.Symbol));
    }

    [Fact]
    public async Task Macd_cross_is_a_change_of_the_macd_vote_between_two_stored_snapshots()
    {
        var reader = new FakeReader();
        reader.Add(1, "الف", D0, macd: VoteSignal.Positive);
        reader.Add(1, "الف", D1, macd: VoteSignal.Negative);
        reader.Add(2, "ب", D0, macd: VoteSignal.Positive);
        reader.Add(2, "ب", D1, macd: VoteSignal.Positive);
        var result = await new TechnicalScreenQuery(reader).ExecuteAsync(new TechnicalScreenRequest(
            [new MacdCrossCondition(TechnicalTimeframe.Daily, CrossDirection.Up)]), CancellationToken.None);

        Assert.Equal(["الف"], result.Rows.Select(row => row.Symbol));
    }

    [Fact]
    public async Task Daily_and_weekly_conditions_return_only_symbols_meeting_both_and_watchlist_limits_the_scope()
    {
        var reader = new FakeReader();
        reader.Add(1, "الف", D0, sma200: 3);
        reader.Add(1, "الف", D1, sma200: 2, timeframe: TechnicalTimeframe.Weekly);
        reader.Add(2, "ب", D0, sma200: 3);
        reader.Add(2, "ب", D1, sma200: -2, timeframe: TechnicalTimeframe.Weekly);
        reader.Add(3, "پ", D0, sma200: 3);
        reader.Add(3, "پ", D1, sma200: 5, timeframe: TechnicalTimeframe.Weekly);
        var query = new TechnicalScreenQuery(reader);
        TechnicalScreenCondition[] both =
        [
            new MaPositionCondition(TechnicalTimeframe.Daily, "SMA200", Above: true),
            new MaPositionCondition(TechnicalTimeframe.Weekly, "SMA200", Above: true)
        ];

        Assert.Equal(["الف", "پ"], (await query.ExecuteAsync(new TechnicalScreenRequest(both), CancellationToken.None)).Rows.Select(row => row.Symbol));
        var watch = await query.ExecuteAsync(new TechnicalScreenRequest(both, Symbols: ["پ", "ب"]), CancellationToken.None);
        Assert.Equal(["پ"], watch.Rows.Select(row => row.Symbol));
    }

    [Fact]
    public async Task Invalid_requests_and_an_empty_store_are_reported()
    {
        var query = new TechnicalScreenQuery(new FakeReader());
        Assert.Equal(TechnicalScreenStatus.Invalid,
            (await query.ExecuteAsync(new TechnicalScreenRequest([new NearMaCondition(TechnicalTimeframe.Daily, "SMA7", 2)]), CancellationToken.None)).Status);
        Assert.Equal(TechnicalScreenStatus.Invalid, (await query.ExecuteAsync(new TechnicalScreenRequest([]), CancellationToken.None)).Status);
        Assert.Equal(TechnicalScreenStatus.NoSnapshots,
            (await query.ExecuteAsync(new TechnicalScreenRequest([new RsiCondition(TechnicalTimeframe.Daily, 30, true)]), CancellationToken.None)).Status);
    }

    [Theory]
    [InlineData("سهم‌هایی که RSI زیر ۳۰ دارند", "RSI14_BELOW_30_DAILY")]
    [InlineData("نمادهای اشباع خرید", "RSI14_ABOVE_70_DAILY")]
    [InlineData("سهم‌های با تکنیکال مثبت قوی", "RATING_SUMMARY_POS_STRONG_DAILY")]
    [InlineData("کدام سهم‌ها امروز تقاطع طلایی داشتند؟", "SMA50_X_SMA200_UP_1_DAILY")]
    [InlineData("فهرست سهم‌هایی که دث کراس کردند", "SMA50_X_SMA200_DOWN_5_DAILY")]
    [InlineData("سهم‌هایی که قیمتشان بالای میانگین ۲۰۰ روزه رفته", "PRICE_ABOVE_SMA200_DAILY")]
    [InlineData("نمادهای زیر میانگین ۵۰ روزه", "PRICE_BELOW_SMA50_DAILY")]
    [InlineData("سهم‌های نزدیک میانگین ۲۰۰ روزه با فاصله ۳ درصد", "NEAR_SMA200_3_DAILY")]
    [InlineData("سهم‌هایی که در ۱۰ روز اخیر از میانگین ۵۰ روزه عبور کردند", "PRICE_X_SMA50_UP_10_DAILY")]
    [InlineData("سهم‌های با کراس صعودی MACD هفتگی", "MACD_CROSS_UP_5_WEEKLY")]
    [InlineData("نمادهای با نوسانگر منفی", "RATING_OSCILLATORS_NEG_DAILY")]
    public void Fixed_phrasings_map_to_typed_conditions(string message, string code)
    {
        var ask = TechnicalScreenIntentRules.TryMatch(message);
        Assert.NotNull(ask);
        Assert.Equal(code, Assert.Single(ask.Conditions).Code);
        Assert.False(ask.Watchlist);
    }

    [Fact]
    public void Both_timeframes_and_the_watchlist_are_read_from_the_message()
    {
        var ask = TechnicalScreenIntentRules.TryMatch("سهم‌های واچ‌لیست من که روزانه و هفتگی بالای میانگین ۲۰۰ هستند");
        Assert.NotNull(ask);
        Assert.True(ask.Watchlist);
        Assert.Equal(["PRICE_ABOVE_SMA200_DAILY", "PRICE_ABOVE_SMA200_WEEKLY"], ask.Conditions.Select(c => c.Code));
    }

    [Theory]
    [InlineData("تحلیل تکنیکال فولاد")]
    [InlineData("RSI فولاد چنده؟")]
    [InlineData("سهم‌های با RSI")]
    [InlineData("سهم‌های بالای میانگین ۷ روزه")]
    // «سهم‌های با P/E زیر ۵» is a valuation list since 2026-12-15 (owner); see Pe_alone_lists_the_shares_from_the_valuation_gauges.
    [InlineData("سهم‌های با P/E فولاد")]
    public void Vague_or_single_symbol_questions_keep_their_route(string message) =>
        Assert.Null(TechnicalScreenIntentRules.TryMatch(message));

    [Fact]
    public void Technical_ready_filters_are_listed_only_when_the_switch_is_on()
    {
        var off = new GovernedProfessionalFilterCatalog();
        var on = new GovernedProfessionalFilterCatalog(technicalFiltersEnabled: true);

        Assert.DoesNotContain(off.List(new(PageSize: 100)).Items, item => item.Code.StartsWith("TA_", StringComparison.Ordinal));
        Assert.Contains(off.List(new()).UnsupportedFilters, item => item.RequestedFilter.Contains("RSI"));
        var page = on.List(new(ProfessionalFilterCategory.Technical, PageSize: 100));
        Assert.Equal(TechnicalReadyFilters.Definitions.Count, page.Items.Count(item => item.ExecutionKind == ProfessionalFilterExecutionKind.TechnicalSnapshot));
        Assert.DoesNotContain(page.UnsupportedFilters, item => item.RequestedFilter.Contains("RSI"));
        Assert.Equal("TA_GOLDEN_CROSS", on.ResolveAlias("گلدن کراس").Definition?.Code);

        foreach (var definition in TechnicalReadyFilters.Definitions)
        {
            var conditions = TechnicalReadyFilters.Conditions(definition.Code, on.ValidateParameters(definition, null));
            Assert.Null(TechnicalScreenQuery.Validate(new TechnicalScreenRequest(conditions)));
        }
    }

    [Fact]
    public void Card_text_lists_rows_reasons_and_the_disclaimer()
    {
        var card = new TechnicalScreenCard("فیلتر تکنیکال بازار", D0, "Market", ["RSI روزانه زیر ۳۰"],
            [new TechnicalScreenRow("الف", "شرکت الف", 1, D0, "Positive", 0.3, ["RSI روزانه ۲۵ (زیر ۳۰)"])], 1, 2, TechnicalScreenQuery.Disclaimer);

        var text = TechnicalScreenTextComposer.Compose(card);

        Assert.Contains("۱. الف — خلاصه: مثبت", text);
        Assert.Contains("RSI روزانه ۲۵", text);
        Assert.Contains("۲ نماد کم‌معامله", text);
        Assert.EndsWith(TechnicalScreenQuery.Disclaimer, text);
    }

    [Fact]
    public void Market_dates_skip_a_newer_day_that_only_a_few_symbols_have()
    {
        var newer = D0.AddDays(1);
        // 2026-12-15: one symbol rebuilt by hand on a newer day must not become the market's as-of date.
        var dates = FinancialCopilot.Infrastructure.Financial.Technical.EfCoreTechnicalScreenReader.MarketDates(
            [(newer, 1), (D0, 1200), (D1, 1190), (D2, 600)], 3);
        Assert.Equal([D0, D1, D2], dates);
        Assert.Equal([newer, D0], FinancialCopilot.Infrastructure.Financial.Technical.EfCoreTechnicalScreenReader.MarketDates(
            [(newer, 1100), (D0, 1200)], 2));
    }

    [Fact]
    public async Task Ef_reader_returns_current_close_rows_of_the_newest_dates_and_their_crossings()
    {
        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence.FinancialIngestionDbContext(
            new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence.FinancialIngestionDbContext>()
                .UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var fake = new FakeReader();
        fake.Add(7, "الف", D0, rsi: 25);
        var payload = (await fake.ListSnapshotsAsync(TechnicalTimeframe.Daily, [D0], CancellationToken.None))[0].Payload.ToJson();
        var at = DateTimeOffset.UnixEpoch;
        foreach (var (date, superseded) in new[] { (D0, (DateTimeOffset?)null), (D1, null), (D2, null), (D0, at) })
            db.TechnicalDailySnapshots.Add(new() { Id = Guid.NewGuid(), InsCode = 7, TradingDate = date, Timeframe = "Daily", Basis = "Close",
                AlgorithmVersion = "199.1.0", DataVersion = "v", Generation = superseded is null ? 2 : 1, Eligible = true, PayloadJson = payload,
                CreatedAt = at, SupersededAt = superseded });
        db.TechnicalSignals.Add(new() { Id = Guid.NewGuid(), InsCode = 7, Timeframe = "Daily", Basis = "Close", SignalType = MaCrossCondition.GoldenCross,
            Direction = "Up", OccurredOn = D1, AlgorithmVersion = "199.1.0", CreatedAt = at });
        db.TradingInstruments.Add(new() { InstrumentCode = 7, Symbol = "فولاد", Name = "فولاد مبارکه", IsActive = true });
        await db.SaveChangesAsync();
        var reader = new FinancialCopilot.Infrastructure.Financial.Technical.EfCoreTechnicalScreenReader(db);

        Assert.Equal([D0, D1], await reader.ListDatesAsync(TechnicalTimeframe.Daily, 2, CancellationToken.None));
        var rows = await reader.ListSnapshotsAsync(TechnicalTimeframe.Daily, [D0], CancellationToken.None);
        Assert.Equal(25, Assert.Single(rows).Payload.Rating.Votes[0].Value);
        Assert.Single(await reader.ListSignalsAsync([MaCrossCondition.GoldenCross], D2, CancellationToken.None));
        Assert.Empty(await reader.ListSignalsAsync([MaCrossCondition.GoldenCross], D0, CancellationToken.None));
        Assert.Equal("فولاد", (await reader.NamesAsync([7], CancellationToken.None))[7].Symbol);
    }

    [Fact]
    public void Every_radar_question_is_read_by_the_screen_rules_as_the_same_conditions()
    {
        foreach (var family in TechnicalMarketRadarQuery.Families)
        {
            var ask = TechnicalScreenIntentRules.TryMatch(family.QuestionFa);
            Assert.True(ask is not null, family.QuestionFa);
            Assert.Equal(family.Conditions.Select(c => c.Code), ask!.Conditions.Select(c => c.Code));
        }
    }

    [Fact]
    public async Task Radar_counts_eligible_symbols_per_family_and_flags_an_unusual_day()
    {
        var reader = new FakeReader();
        var dates = Enumerable.Range(0, 21).Select(i => D0.AddDays(-i)).ToList();
        for (var code = 1; code <= 12; code++)
        {
            reader.Add(code, "س" + code, D0, rsi: code <= 3 ? 20 : 50, summary: 0.7, macd: VoteSignal.Positive, eligible: code != 12);
            reader.Add(code, "س" + code, dates[1], macd: code <= 2 ? VoteSignal.Negative : VoteSignal.Positive);
            reader.Signals.Add(Cross(code, D0));
        }

        reader.Signals.Add(Cross(1, dates[5]));
        foreach (var date in dates.Skip(2))
            reader.Add(99, "قدیمی", date);
        var card = await new TechnicalMarketRadarQuery(reader).GetAsync(CancellationToken.None);

        Assert.NotNull(card);
        Assert.Equal(D0, card.AsOf);
        Assert.Equal(11, card.Eligible);
        var golden = card.Families.Single(f => f.Code == "GOLDEN_CROSS");
        Assert.Equal(11, golden.Count);
        Assert.NotNull(golden.AnomalyFa);
        Assert.Equal(3, card.Families.Single(f => f.Code == "RSI_OVERSOLD").Count);
        Assert.Equal(2, card.Families.Single(f => f.Code == "MACD_CROSS_UP").Count);
        Assert.Equal(11, card.Families.Single(f => f.Code == "RATING_STRONG_POSITIVE").Count);
        Assert.Null(card.Families.Single(f => f.Code == "RSI_OVERSOLD").AnomalyFa);
        Assert.Contains("رادار تکنیکال بازار", TechnicalRadarTextComposer.Compose(card));
        Assert.Null(await new TechnicalMarketRadarQuery(new FakeReader()).GetAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData("رادار تکنیکال بازار", true)]
    [InlineData("وضعیت تکنیکال بازار امروز", true)]
    [InlineData("رادار بازار من", false)]
    [InlineData("تکنیکال فولاد", false)]
    public void Radar_phrases_need_the_technical_word(string message, bool matches) =>
        Assert.Equal(matches, TechnicalRadarIntentRules.Matches(message));

    [Fact]
    public void Combined_question_reads_the_rsi_level_after_the_rsi_word_and_is_recognised_as_combined()
    {
        const string message = "سهم‌های با P/E زیر ۱۰ و RSI زیر ۳۰";
        var ask = TechnicalScreenIntentRules.TryMatch(message);

        var rsi = Assert.IsType<RsiCondition>(Assert.Single(ask!.Conditions));
        Assert.Equal(30, rsi.Level);
        Assert.True(rsi.Below);
        Assert.True(TechnicalScreenIntentRules.HasFundamentalPart(message));
        Assert.True(TechnicalScreenIntentRules.HasFundamentalPart("سهم‌های با سود هر سهم مثبت و بالای میانگین ۲۰۰ روزه"));
        Assert.False(TechnicalScreenIntentRules.HasFundamentalPart("سهم‌های با RSI زیر ۳۰"));
        Assert.False(TechnicalScreenIntentRules.HasFundamentalPart("نمادهایی که امروز تقاطع طلایی داشته‌اند"));
        Assert.True(TechnicalScreenIntentRules.IsTechnicalTerm("RSI"));
        Assert.True(TechnicalScreenIntentRules.IsTechnicalTerm("میانگین ۲۰۰ روزه"));
        Assert.False(TechnicalScreenIntentRules.IsTechnicalTerm("P/E"));
    }

    [Fact]
    public async Task Combined_screen_runs_the_technical_part_only_on_symbols_that_passed_the_fundamental_part()
    {
        var reader = new FakeReader();
        reader.Add(1, "الف", D0, rsi: 25);
        reader.Add(2, "ب", D0, rsi: 25);
        reader.Add(3, "پ", D0, rsi: 50);
        var parser = new FakeParser(Plan([Condition("P/E", 10m)], clarifyRsi: true));
        var scanner = new FakeScanner(["الف", "پ", "ج"]);
        var executor = new TechnicalScreenCapabilityExecutor(new TechnicalScreenQuery(reader), new NoFollowed(), parser, scanner);

        var result = await executor.ExecuteAsync(Frame("سهم‌های با P/E زیر ۱۰ و RSI زیر ۳۰"), Context(), CancellationToken.None);

        var card = Assert.IsType<TechnicalScreenCard>(result.Payload);
        Assert.Equal(["الف"], card.Rows.Select(row => row.Symbol));
        Assert.Equal(["P/E کمتر از ۱۰"], card.FundamentalConditions);
        Assert.Equal("فیلتر بنیادی و تکنیکال بازار", card.TitleFa);
        Assert.Equal(TechnicalScreenBillingPolicy.CombinedAnsweredStatus, SemanticBillingCompletionStatus.For(result));
        Assert.Contains("شرط‌های بنیادی: P/E کمتر از ۱۰", TechnicalScreenTextComposer.Compose(card));
    }

    [Fact]
    public async Task Combined_screen_with_no_fundamental_match_is_an_empty_free_list_and_an_unknown_term_is_not_run()
    {
        var reader = new FakeReader();
        reader.Add(1, "الف", D0, rsi: 25);
        var empty = new TechnicalScreenCapabilityExecutor(new TechnicalScreenQuery(reader), new NoFollowed(),
            new FakeParser(Plan([Condition("P/E", 10m)])), new FakeScanner([]));

        var result = await empty.ExecuteAsync(Frame("سهم‌های با P/E زیر ۱۰ و RSI زیر ۳۰"), Context(), CancellationToken.None);
        var card = Assert.IsType<TechnicalScreenCard>(result.Payload);
        Assert.Equal(0, card.Total);
        Assert.Equal(SemanticBillingCompletionStatus.InformationalReply, SemanticBillingCompletionStatus.For(result));

        var unknownPlan = Plan([], clarifyRsi: false) with
        {
            ClarificationRequired = true,
            ClarificationItems = [new ScannerClarificationItem("شاخص عجیب", "unknown", [])]
        };
        var unknown = new TechnicalScreenCapabilityExecutor(new TechnicalScreenQuery(reader), new NoFollowed(),
            new FakeParser(unknownPlan), new FakeScanner(["الف"]));
        var refused = await unknown.ExecuteAsync(Frame("سهم‌های با P/E زیر ۱۰ و RSI زیر ۳۰"), Context(), CancellationToken.None);
        Assert.Equal(TechnicalScreenCapability.FundamentalNotUnderstoodReasonCode, refused.ReasonCode);
        Assert.IsNotType<TechnicalScreenCard>(refused.Payload);
    }

    [Fact]
    public void Owner_test_phrasings_of_2026_12_15_are_read()
    {
        // A range keeps both bounds.
        var range = TechnicalScreenIntentRules.TryMatch("سهم‌های با RSI روزانه بالای 70 و زیر 90")!.Conditions.Cast<RsiCondition>().ToList();
        Assert.Equal([(70d, false), (90d, true)], range.Select(rsi => (rsi.Level, rsi.Below)));
        // A bare RSI level is a market screen.
        var bare = Assert.IsType<RsiCondition>(Assert.Single(TechnicalScreenIntentRules.TryMatch("RSI زیر 40")!.Conditions));
        Assert.Equal((40d, true), (bare.Level, bare.Below));
        Assert.Null(TechnicalScreenIntentRules.TryMatch("RSI فولاد چنده؟"));
        // A fundamental level after the RSI one is not read as a second RSI bound.
        var combined = TechnicalScreenIntentRules.TryMatch("سهم‌های با RSI زیر ۳۰ و P/E زیر ۸")!;
        Assert.Equal(30, Assert.IsType<RsiCondition>(Assert.Single(combined.Conditions)).Level);
        Assert.True(TechnicalScreenIntentRules.HasOr("سهمهای با P/E زیر ۸ و RSI زیر ۳۰ «یا» رشد فروش ماهانه و بالای میانگین ۲۰۰"));
        Assert.True(TechnicalScreenIntentRules.HasOr("سهم‌های با RSI زیر ۳۰ یا بالای میانگین ۲۰۰"));
        Assert.False(TechnicalScreenIntentRules.HasOr("سهم‌های خزامیا و ریال با RSI زیر ۳۰"));
    }

    [Fact]
    public async Task Bug167_empty_oversold_list_names_the_lowest_eligible_rsi_of_the_day()
    {
        var reader = new FakeReader();
        reader.Add(1, "ولکار", D0, rsi: 42.29);
        reader.Add(2, "فسوژ", D0, rsi: 43.5);
        reader.Add(3, "کم", D0, rsi: 20, eligible: false);
        reader.Add(4, "دیروز", D1, rsi: 10);
        var query = new TechnicalScreenQuery(reader);
        var oversold = new RsiCondition(TechnicalTimeframe.Daily, 30, Below: true);

        var market = await query.ExecuteAsync(new TechnicalScreenRequest([oversold]), CancellationToken.None);
        var watchlist = await query.ExecuteAsync(new TechnicalScreenRequest([oversold], ["فسوژ"]), CancellationToken.None);
        var overbought = await query.ExecuteAsync(new TechnicalScreenRequest([new RsiCondition(TechnicalTimeframe.Daily, 70, Below: false)]), CancellationToken.None);

        Assert.Equal(0, market.Total);
        Assert.Equal(1, market.Ineligible);
        Assert.Equal("پایین‌ترین RSI روزانه در این روز: ولکار با ۴۲٫۳", market.EmptyHint);
        Assert.Equal(market.EmptyHint, TechnicalScreenCard.From(market, watchlist: false).EmptyHint);
        Assert.Null(watchlist.EmptyHint);
        Assert.Null(overbought.EmptyHint);
    }

    [Fact]
    public async Task Bug167_unread_condition_is_named_instead_of_a_narrower_list()
    {
        var reader = new FakeReader();
        reader.Add(1, "الف", D0, rsi: 25);
        var executor = new TechnicalScreenCapabilityExecutor(new TechnicalScreenQuery(reader), new NoFollowed());

        var unread = await executor.ExecuteAsync(Frame("نمادهایی که بعد رشد شارپ، اصلاح کرده و rsi در اشباع فروش هستند"), Context(), CancellationToken.None);
        var indicator = await executor.ExecuteAsync(Frame("rsi"), Context(), CancellationToken.None);

        Assert.Equal(TechnicalScreenCapability.UnreadConditionReasonCode, unread.ReasonCode);
        Assert.Contains("«رشد…»", Assert.IsType<string>(unread.Payload), StringComparison.Ordinal);
        Assert.Equal(TechnicalScreenCapability.NotUnderstoodReasonCode, indicator.ReasonCode);
    }

    [Fact]
    public async Task Or_question_gets_one_free_sentence()
    {
        var reader = new FakeReader();
        reader.Add(1, "الف", D0, rsi: 25);
        var executor = new TechnicalScreenCapabilityExecutor(new TechnicalScreenQuery(reader), new NoFollowed());

        var result = await executor.ExecuteAsync(Frame("سهم‌های با RSI زیر ۳۰ یا بالای میانگین ۲۰۰"), Context(), CancellationToken.None);

        Assert.Equal(TechnicalScreenCapability.OrNotSupportedReasonCode, result.ReasonCode);
        Assert.IsNotType<TechnicalScreenCard>(result.Payload);
    }

    [Fact]
    public async Task Pe_and_ps_are_read_from_the_valuation_gauges_not_the_scanner()
    {
        var reader = new FakeReader();
        reader.Add(1, "الف", D0, rsi: 25);
        reader.Add(2, "ب", D0, rsi: 25);
        reader.Add(3, "پ", D0, rsi: 25);
        reader.Add(4, "ت", D0, rsi: 25);
        var gauges = new FakeGauges(
            Gauge("الف", pe: 6m), Gauge("ب", pe: 12m), Gauge("پ", pe: -3m), Gauge("ت", pe: null));
        var scanner = new FakeScanner([]); // the scanner has no P/E rows in production
        var executor = new TechnicalScreenCapabilityExecutor(new TechnicalScreenQuery(reader), new NoFollowed(),
            new FakeParser(Plan([Condition("P/E", 8m, "PE_TTM")], clarifyRsi: true)), scanner, valuationRatios: gauges);

        var result = await executor.ExecuteAsync(Frame("سهم‌های با P/E زیر ۸ و RSI زیر ۳۰"), Context(), CancellationToken.None);

        var card = Assert.IsType<TechnicalScreenCard>(result.Payload);
        Assert.Equal(["الف"], card.Rows.Select(row => row.Symbol)); // a negative P/E (loss) never passes «زیر ۸»
        Assert.Equal(["P/E کمتر از ۸"], card.FundamentalConditions);
        Assert.Equal(0, scanner.Calls);
    }

    [Fact]
    public async Task Pe_alone_lists_the_shares_from_the_valuation_gauges()
    {
        var ask = TechnicalScreenIntentRules.TryMatch("سهم‌های با P/E زیر ۸")!;
        Assert.True(ask.IsValuationOnly);
        Assert.Equal(("PE_TTM", true, 8m), (ask.Ratios![0].Metric, ask.Ratios[0].Below, ask.Ratios[0].Level));
        Assert.True(TechnicalScreenIntentRules.TryMatch("سهم‌های با پی‌اس بالای ۲")!.IsValuationOnly);
        // Another fundamental word goes to the general scanner, as before.
        Assert.Null(TechnicalScreenIntentRules.TryMatch("سهم‌های با P/E زیر ۸ و رشد فروش بالای ۳۰ درصد"));
        Assert.Null(TechnicalScreenIntentRules.TryMatch("P/E فولاد"));

        var reader = new FakeReader();
        reader.Add(1, "الف", D0, summary: 0.2);
        reader.Add(2, "ب", D0);
        reader.Add(3, "پ", D0);
        var executor = new TechnicalScreenCapabilityExecutor(new TechnicalScreenQuery(reader), new NoFollowed(),
            valuationRatios: new FakeGauges(Gauge("الف", pe: 6.24m), Gauge("ب", pe: 12m), Gauge("پ", pe: -3m)));

        var result = await executor.ExecuteAsync(Frame("سهم‌های با P/E زیر ۸"), Context(), CancellationToken.None);

        var card = Assert.IsType<TechnicalScreenCard>(result.Payload);
        Assert.Equal("فیلتر ارزش‌گذاری بازار", card.TitleFa);
        var row = Assert.Single(card.Rows);
        Assert.Equal(("الف", "P/E ۶٫۲"), (row.Symbol, row.Explanations[0]));
        Assert.Equal(["P/E کمتر از ۸"], card.FundamentalConditions);
        Assert.Empty(card.Conditions);
        Assert.Equal(TechnicalScreenBillingPolicy.AnsweredStatus, SemanticBillingCompletionStatus.For(result));
        Assert.Contains("شرط‌ها: P/E کمتر از ۸", TechnicalScreenTextComposer.Compose(card));

        var none = await executor.ExecuteAsync(Frame("سهم‌های با P/E زیر ۲"), Context(), CancellationToken.None);
        Assert.Equal(0, Assert.IsType<TechnicalScreenCard>(none.Payload).Total);
        Assert.Equal(SemanticBillingCompletionStatus.InformationalReply, SemanticBillingCompletionStatus.For(none));
    }

    [Fact]
    public async Task Valuation_list_is_ordered_by_its_ratio_not_by_the_technical_summary()
    {
        // Owner 2026-12-16: «P/E زیر X» lists the lowest P/E first; «بالای X» the highest first.
        var reader = new FakeReader();
        reader.Add(1, "الف", D0, summary: 0.9);
        reader.Add(2, "ب", D0, summary: -0.5);
        reader.Add(3, "پ", D0, summary: 0.1);
        var executor = new TechnicalScreenCapabilityExecutor(new TechnicalScreenQuery(reader), new NoFollowed(),
            valuationRatios: new FakeGauges(Gauge("الف", pe: 7.5m), Gauge("ب", pe: 2.1m), Gauge("پ", pe: 4m)));

        var below = await executor.ExecuteAsync(Frame("سهم‌های با P/E زیر ۸"), Context(), CancellationToken.None);
        var above = await executor.ExecuteAsync(Frame("سهم‌های با P/E بالای ۳"), Context(), CancellationToken.None);

        Assert.Equal(["ب", "پ", "الف"], Assert.IsType<TechnicalScreenCard>(below.Payload).Rows.Select(row => row.Symbol));
        Assert.Equal(["الف", "پ"], Assert.IsType<TechnicalScreenCard>(above.Payload).Rows.Select(row => row.Symbol));
    }

    [Fact]
    public async Task Valuation_list_times_its_market_reads_for_the_admin_log()
    {
        // Change «first-answer-speed»: the stages a slow first answer is made of.
        var reader = new FakeReader();
        reader.Add(1, "الف", D0, summary: 0.9);
        var timer = new FinancialCopilot.Application.AI.Orchestration.Timing.TurnStageTimer();
        var executor = new TechnicalScreenCapabilityExecutor(new TechnicalScreenQuery(reader, timer), new NoFollowed(),
            valuationRatios: new FakeGauges(Gauge("الف", pe: 7.5m)), stageTimer: timer);

        await executor.ExecuteAsync(Frame("سهم‌های با P/E زیر ۸"), Context(), CancellationToken.None);

        Assert.Equal(
            ["valuation_read", "snapshots_read", "screen_match", "names_read", "total"],
            timer.Snapshot().Select(timing => timing.Stage));
    }

    [Fact]
    public void Combined_screen_holds_three_credits()
    {
        Assert.Equal(3m, TechnicalScreenBillingPolicy.RequiredCredits(Frame("سهم‌های با P/E زیر ۱۰ و RSI زیر ۳۰")));
        Assert.Equal(2m, TechnicalScreenBillingPolicy.RequiredCredits(Frame("سهم‌های با RSI زیر ۳۰")));
        Assert.Equal(2m, TechnicalScreenBillingPolicy.FixedCredits(TechnicalScreenBillingPolicy.AnsweredStatus));
        Assert.Equal(3m, TechnicalScreenBillingPolicy.FixedCredits(TechnicalScreenBillingPolicy.CombinedAnsweredStatus));
    }

    private static ValidatedQueryFrame Frame(string message) =>
        new(TechnicalScreenCapability.Code, 1, [], TechnicalScreenCapability.BuildInterpretation(message, 1));

    private static QueryExecutionContext Context() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "test", "fa");

    private static ScannerCondition Condition(string term, decimal threshold, string code = "PE_RATIO") =>
        new(new ScannerMetricReference(term, new MetricCode(code), new MetricVersion("v1"),
                new CalculationPolicyVersion(code + "_v1"), FiscalPeriodType.TrailingTwelveMonths, null),
            ConditionOperator.LessThan, threshold, FilterOrigin.Explicit);

    private static ScannerQueryPlan Plan(IReadOnlyCollection<ScannerCondition> conditions, bool clarifyRsi = false) =>
        new(Guid.NewGuid(), "q", "fa", conditions, [], clarifyRsi, null,
            clarifyRsi ? [new ScannerClarificationItem("RSI", "unknown", [])] : [], [], DateTimeOffset.UtcNow, "v1");

    private sealed class FakeParser(ScannerQueryPlan plan) : IScannerQueryParser
    {
        public Task<ScannerParseResult> ParseAsync(ScannerParseRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(new ScannerParseResult(plan, Succeeded: true));
    }

    private static GreenValuationSourceRow Gauge(string ticker, decimal? pe) =>
        new(ticker, "IRO1" + ticker, ticker, 1, pe, 10m, 1, 2m, 3m, 100m, DateTimeOffset.UtcNow);

    private sealed class FakeGauges(params GreenValuationSourceRow[] rows) : IGreenValuationSourceReader
    {
        public Task<GreenValuationSourceSet> ReadAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new GreenValuationSourceSet(rows, 0));
    }

    private sealed class FakeScanner(IReadOnlyList<string> symbols) : IScannerExecutionService
    {
        public int Calls { get; private set; }

        public Task<ScannerTableResult> ExecuteAsync(ScannerExecutionRequest request, CancellationToken cancellationToken) =>
            Run(request);

        private Task<ScannerTableResult> Run(ScannerExecutionRequest request)
        {
            Calls++;
            return Task.FromResult(new ScannerTableResult(request.Plan.PlanId, [],
                symbols.Select(symbol => new ScannerTableRow(symbol, null, new Dictionary<string, ScannerTableCell>(), 1, [])).ToList(),
                new ScannerExecutionFacts(DateTimeOffset.UtcNow, TimeSpan.Zero, symbols.Count, symbols.Count, false), []));
        }
    }

    private sealed class NoFollowed : IGetMyFollowedSymbolsUseCase
    {
        public Task<IReadOnlyCollection<FollowedSymbolDto>> ExecuteAsync(GetMyFollowedSymbolsQuery query, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyCollection<FollowedSymbolDto>>([]);
    }

    private static TechnicalSignal Cross(long code, DateOnly on, bool failed = false) =>
        new(code, TechnicalTimeframe.Daily, PriceBasis.Close, MaCrossCondition.GoldenCross, CrossDirection.Up, on, failed ? null : on, failed, 0.5);

    private sealed class FakeReader : ITechnicalScreenReader
    {
        private readonly List<TechnicalScreenSnapshot> _snapshots = [];
        private readonly Dictionary<long, string> _names = [];
        public List<TechnicalSignal> Signals { get; } = [];

        public void Add(long code, string symbol, DateOnly date, double? rsi = null, double? summary = null, double? sma200 = null,
            bool eligible = true, bool needle = true, VoteSignal? macd = null, TechnicalTimeframe timeframe = TechnicalTimeframe.Daily)
        {
            _names[code] = symbol;
            var label = summary switch
            {
                null => (RatingLabel?)null,
                > 0.5 => RatingLabel.StrongPositive,
                > 0.1 => RatingLabel.Positive,
                _ => RatingLabel.Neutral
            };
            var group = new GroupRating(summary, label, 20, 26, 2, 4, 14, needle);
            List<VoteResult> votes = [];
            if (rsi is { } value)
                votes.Add(new VoteResult(RsiCondition.VoteName, RatingVoteGroup.Oscillator, VoteSignal.Neutral, value, VoteState.Ok));
            if (macd is { } signal)
                votes.Add(new VoteResult(MacdCrossCondition.VoteName, RatingVoteGroup.Oscillator, signal, 1, VoteState.Ok));
            var rating = new TechnicalRating(date, timeframe, PriceBasis.Close, group, group, group, votes);
            var distances = new Dictionary<string, double?> { ["SMA200"] = sma200, ["SMA50"] = sma200 };
            _snapshots.Add(new TechnicalScreenSnapshot(code, date, timeframe, eligible, 0,
                new TechnicalSnapshotPayload(rating, null!, [], distances, [])));
        }

        public Task<IReadOnlyList<DateOnly>> ListDatesAsync(TechnicalTimeframe timeframe, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DateOnly>>(_snapshots.Where(s => s.Timeframe == timeframe).Select(s => s.TradingDate)
                .Distinct().OrderDescending().Take(take).ToList());

        public Task<IReadOnlyList<TechnicalScreenSnapshot>> ListSnapshotsAsync(
            TechnicalTimeframe timeframe, IReadOnlyCollection<DateOnly> dates, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TechnicalScreenSnapshot>>(
                _snapshots.Where(s => s.Timeframe == timeframe && dates.Contains(s.TradingDate)).ToList());

        public Task<IReadOnlyList<TechnicalSignal>> ListSignalsAsync(
            IReadOnlyCollection<string> signalTypes, DateOnly since, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TechnicalSignal>>(
                Signals.Where(s => signalTypes.Contains(s.SignalType) && s.OccurredOn >= since).ToList());

        public Task<IReadOnlyDictionary<long, TechnicalInstrumentRef>> NamesAsync(
            IReadOnlyCollection<long> insCodes, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<long, TechnicalInstrumentRef>>(
                insCodes.Where(_names.ContainsKey).ToDictionary(code => code, code => new TechnicalInstrumentRef(code, _names[code], "نام " + _names[code])));
    }
}
