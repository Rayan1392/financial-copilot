using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 172 — IV history (rank, percentile), the screen (filters, order, universe), the screen intent rules, the
/// text answer, billing and the switch. Fakes only; no provider and no model call.
/// </summary>
public sealed class OptionScreen172Tests
{
    private static readonly string[] BannedWords = ["بهترین", "مناسب", "پیشنهاد", "فرصت"];
    private static readonly DateOnly SnapshotDate = new(2026, 11, 29);
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 6, 0, 0, TimeSpan.Zero); // 09:30 Tehran

    // ── IV history (Domain) ──────────────────────────────────────────────────

    [Fact]
    public void DailySeries_TakesTheNearestExpiryOfAtLeast14Days_ThenTheStrikeNearestThePrice()
    {
        var day = new DateOnly(2026, 11, 1);
        var series = ImpliedVolatilityHistory.DailySeries(
        [
            // 13 days: too near.
            new ImpliedVolatilityObservation(day, day.AddDays(13), 10_000m, 10_000m, 0.90m, "A13", false),
            // 14 days, strike 11% away: too far.
            new ImpliedVolatilityObservation(day, day.AddDays(14), 11_100m, 10_000m, 0.80m, "B14far", false),
            // 14 days, strikes 2% and 5% away: the nearer one carries the day.
            new ImpliedVolatilityObservation(day, day.AddDays(14), 10_500m, 10_000m, 0.70m, "C14", false),
            new ImpliedVolatilityObservation(day, day.AddDays(14), 9_800m, 10_000m, 0.60m, "D14", false),
            // Later expiry: not chosen while a nearer eligible one exists.
            new ImpliedVolatilityObservation(day, day.AddDays(40), 10_000m, 10_000m, 0.50m, "E40", false),
            // Next day: only a contract without IV, so the day has no value.
            new ImpliedVolatilityObservation(day.AddDays(1), day.AddDays(40), 10_000m, 10_000m, 0m, "E40", false)
        ]);

        var only = Assert.Single(series);
        Assert.Equal("D14", only.ContractSymbol);
        Assert.Equal(0.60m, only.ImpliedVolatility);
    }

    [Fact]
    public void Summarize_With59Values_HasNoRankOrPercentile_AndWith60HasBoth()
    {
        var fiftyNine = Series(59, index => 0.30m + index * 0.01m);
        var summary59 = ImpliedVolatilityHistory.Summarize(fiftyNine, fiftyNine[0].TradingDate, fiftyNine[^1].TradingDate);
        Assert.Null(summary59.Rank);
        Assert.Null(summary59.Percentile);
        Assert.Equal(ImpliedVolatilityHistoryGap.InsufficientHistory, summary59.RankGap);
        Assert.Equal(59, summary59.Observations);

        // 60 values 0.30 … 0.89, the latest is the 0.50 of the 21st day moved to the end.
        var values = Enumerable.Range(0, 60).Select(index => 0.30m + index * 0.01m).Where(value => value != 0.50m).Append(0.50m).ToArray();
        var sixty = Series(60, index => values[index]);
        var summary = ImpliedVolatilityHistory.Summarize(sixty, sixty[0].TradingDate, sixty[^1].TradingDate);

        Assert.Equal(0.30m, summary.Minimum);
        Assert.Equal(0.89m, summary.Maximum);
        // (0.50 − 0.30) ÷ (0.89 − 0.30) = 0.20 ÷ 0.59.
        Assert.Equal(0.20m / 0.59m, summary.Rank);
        // 20 of 60 values (0.30 … 0.49) are strictly below 0.50.
        Assert.Equal(20m / 60m, summary.Percentile);
        Assert.Equal(ImpliedVolatilityHistoryGap.None, summary.PercentileGap);
    }

    [Fact]
    public void Summarize_FlatRange_HasAPercentileButNoRank_AndCountsBackfilledValues()
    {
        var series = Series(60, _ => 0.40m, backfilledBelow: 25);
        var summary = ImpliedVolatilityHistory.Summarize(series, series[0].TradingDate, series[^1].TradingDate);

        Assert.Null(summary.Rank);
        Assert.Equal(ImpliedVolatilityHistoryGap.FlatRange, summary.RankGap);
        Assert.Equal(0m, summary.Percentile);
        Assert.Equal(25, summary.BackfilledObservations);
        Assert.Equal(series[24].TradingDate, summary.BackfilledThrough);
    }

    [Fact]
    public void Summarize_WithoutValues_SaysThereIsNoHistory()
    {
        var summary = ImpliedVolatilityHistory.Summarize([], null, null);
        Assert.Null(summary.Latest);
        Assert.Equal(ImpliedVolatilityHistoryGap.NoHistory, summary.RankGap);
        Assert.Equal(0, summary.Observations);
    }

    // ── Screen (Domain) ──────────────────────────────────────────────────────

    [Fact]
    public void Criteria_DefaultToOpenInterestDescending_AndRejectValuesOutsideTheirBounds()
    {
        Assert.Empty(OptionScreenCriteria.TryCreate(new OptionScreenRequestValues(), out var defaults));
        Assert.Equal(OptionScreenSortKey.OpenInterest, defaults!.SortKey);
        Assert.Equal(OptionScreenSortDirection.Descending, defaults.SortDirection);
        Assert.True(defaults.SortIsDefault);
        Assert.Equal(20, defaults.Limit);
        Assert.False(defaults.HasFilters);

        Assert.Empty(OptionScreenCriteria.TryCreate(new OptionScreenRequestValues(SortKey: OptionScreenSortKey.RelativeSpread), out var spread));
        Assert.Equal(OptionScreenSortDirection.Ascending, spread!.SortDirection);
        Assert.False(spread.SortIsDefault);

        var rejections = OptionScreenCriteria.TryCreate(
            new OptionScreenRequestValues(MinimumAbsoluteDelta: 1.2m, MinimumDaysToExpiry: 30, MaximumDaysToExpiry: 10, Limit: 51),
            out var rejected);
        Assert.Null(rejected);
        Assert.Contains(new OptionScreenRejection(OptionScreenField.Delta, OptionScreenRejectionReason.OutOfBounds), rejections);
        Assert.Contains(new OptionScreenRejection(OptionScreenField.DaysToExpiry, OptionScreenRejectionReason.InvertedRange), rejections);
        Assert.Contains(new OptionScreenRejection(OptionScreenField.Limit, OptionScreenRejectionReason.OutOfBounds), rejections);
    }

    [Fact]
    public void Apply_Filters_OrdersWithMissingLastAndTheSymbolAsTieBreaker_AndCountsAllMatches()
    {
        OptionScreenFigures Row(string symbol, long? openInterest, decimal? spread, decimal? delta = 0.6m, OptionRight right = OptionRight.Call) =>
            new(symbol, right, 30, OptionMoneyness.InTheMoney, delta, openInterest, 1_000m, spread, 10, 10, 0.5m, 1.1m, 0.02m, 4m, 0.01m);
        var rows = new[]
        {
            Row("ضB", 500, 0.03m), Row("ضA", 500, 0.04m), Row("ضC", null, 0.02m), Row("ضD", 900, 0.20m),
            Row("ضE", 100, 0.01m, delta: 0.3m), Row("طF", 2_000, 0.01m, right: OptionRight.Put), Row("ضG", 50, null)
        };

        OptionScreenCriteria.TryCreate(
            new OptionScreenRequestValues(Right: OptionRight.Call, MinimumAbsoluteDelta: 0.5m, Limit: 3), out var byOpenInterest);
        var result = OptionScreen.Apply(rows, row => row, byOpenInterest!);
        // Calls with |delta| ≥ 0.5: B, A, C, D, G (5). By open interest descending: D 900, A 500 and B 500 (symbol), …, C last.
        Assert.Equal(5, result.TotalMatches);
        Assert.Equal(["ضD", "ضA", "ضB"], result.Rows.Select(row => row.ContractSymbol));

        OptionScreenCriteria.TryCreate(
            new OptionScreenRequestValues(Right: OptionRight.Call, MinimumAbsoluteDelta: 0.5m, SortKey: OptionScreenSortKey.OpenInterest,
                SortDirection: OptionScreenSortDirection.Ascending), out var ascending);
        // Missing values come last in both directions.
        Assert.Equal("ضC", OptionScreen.Apply(rows, row => row, ascending!).Rows[^1].ContractSymbol);

        OptionScreenCriteria.TryCreate(new OptionScreenRequestValues(MaximumRelativeSpread: 0.05m), out var tight);
        // A row without a spread fails a spread filter.
        Assert.DoesNotContain("ضG", OptionScreen.Apply(rows, row => row, tight!).Rows.Select(row => row.ContractSymbol));
    }

    // ── Screener use case ────────────────────────────────────────────────────

    [Fact]
    public async Task Screener_KeepsTheUniverseRule_AndLabelsBothTimeBases()
    {
        var bookAt = new DateTimeOffset(2026, 11, 30, 5, 50, 0, TimeSpan.Zero);
        var openInterestAt = new DateTimeOffset(2026, 11, 30, 5, 40, 0, TimeSpan.Zero);
        var traded = Stored("ضخا1", Guid.NewGuid(), 10_000m, []);
        var halted = Stored("ضخا2", Guid.NewGuid(), 10_000m, ["contract_halted"]);
        var notTradedNoBook = Stored("ضخا3", Guid.NewGuid(), 10_000m, ["not_traded_today"]);
        var notTradedWithBook = Stored("ضخا4", Guid.NewGuid(), 10_000m, ["not_traded_today"]);
        var expired = Stored("ضخا5", Guid.NewGuid(), 10_000m, [], expiry: SnapshotDate);
        var books = new Dictionary<Guid, OptionCurrentBook>
        {
            [traded.Snapshot.ContractInstrumentId] = new(300m, 50, 320m, 40, 1_200),
            [notTradedWithBook.Snapshot.ContractInstrumentId] = new(100m, 5, 110m, 5, 30)
        };
        var store = new FakeStore(new OptionScreenSource(
            SnapshotDate, [traded, halted, notTradedNoBook, notTradedWithBook, expired], books, bookAt, openInterestAt));

        OptionScreenCriteria.TryCreate(new OptionScreenRequestValues(), out var criteria);
        var outcome = await new OptionScreenerUseCase(store, new FakeUnderlyings(["اخابر"]), new FixedClock(Now))
            .ExecuteAsync(new OptionScreenQuery(criteria!), CancellationToken.None);

        var screen = outcome.Analysis!;
        Assert.Equal(OptionScreenFailure.None, outcome.Failure);
        Assert.Equal(2, screen.UniverseSize);
        Assert.Equal(["ضخا1", "ضخا4"], screen.Rows.Select(row => row.ContractSymbol));
        Assert.True(screen.OrderBookIsCurrent);
        Assert.Equal(bookAt, screen.OrderBookObservedAt);
        Assert.Equal(openInterestAt, screen.OpenInterestObservedAt);
        Assert.Equal(SnapshotDate, screen.SnapshotDate);
        var first = screen.Rows[0];
        // Current book: bid 300, ask 320 → (320 − 300) ÷ 310.
        Assert.Equal(Math.Round(20m / 310m, 4), first.RelativeSpread.Value);
        Assert.Equal(1_200, first.OpenInterest);
        Assert.Equal("open_interest", screen.SortKey);
        Assert.True(screen.SortIsDefault);
        Assert.True(new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Screen, Screen: screen).HasFigures());
    }

    [Fact]
    public async Task Screener_WithoutASnapshot_OrForAnUnderlyingWithoutOptions_Fails()
    {
        OptionScreenCriteria.TryCreate(new OptionScreenRequestValues(), out var criteria);
        var noSnapshot = await new OptionScreenerUseCase(new FakeStore(null), new FakeUnderlyings(["اخابر"]), new FixedClock(Now))
            .ExecuteAsync(new OptionScreenQuery(criteria!), CancellationToken.None);
        Assert.Equal(OptionScreenFailure.NoSnapshot, noSnapshot.Failure);

        var unknown = await new OptionScreenerUseCase(new FakeStore(null), new FakeUnderlyings(["اخابر"]), new FixedClock(Now))
            .ExecuteAsync(new OptionScreenQuery(criteria!, "شستا"), CancellationToken.None);
        Assert.Equal(OptionScreenFailure.NoOptionContracts, unknown.Failure);
    }

    // ── Intent rules ─────────────────────────────────────────────────────────

    [Fact]
    public void Rules_ReadSideSpreadAndDelta_ForAnUnderlying()
    {
        var request = OptionScreenIntentRules.TryMatch("اختیار خریدهای اخابر با اسپرد کمتر از ۵٪ و دلتای بالای ۰٫۵");

        Assert.NotNull(request);
        Assert.Equal(OptionAnalyticsKind.Screen, request!.Kind);
        Assert.Equal(OptionAnalyticsCapability.ScreenCode, request.CapabilityCode);
        Assert.Equal("اخابر", request.SubjectText);
        var values = request.Screen!.Values;
        Assert.Equal(OptionRight.Call, values.Right);
        Assert.Equal(0.05m, values.MaximumRelativeSpread);
        Assert.Equal(0.5m, values.MinimumAbsoluteDelta);
        Assert.Null(request.Screen.Problem);
    }

    [Fact]
    public void Rules_ReadMoneynessOpenInterestAndTheWholeMarket()
    {
        var request = OptionScreenIntentRules.TryMatch("اختیارهای فروش در سود با موقعیت باز بیشتر از ۱۰۰۰");

        Assert.NotNull(request);
        Assert.Equal(string.Empty, request!.SubjectText);
        Assert.Equal(OptionRight.Put, request.Screen!.Values.Right);
        Assert.Equal([OptionMoneyness.InTheMoney], request.Screen.Values.Moneyness!);
        Assert.Equal(1_000, request.Screen.Values.MinimumOpenInterest);
    }

    [Theory]
    [InlineData("اختیارهای اخابر به ترتیب اهرم", OptionScreenSortKey.EffectiveLeverage)]
    [InlineData("اختیارهای اخابر به ترتیب موقعیت باز", OptionScreenSortKey.OpenInterest)]
    public void Rules_ReadTheOrder(string message, OptionScreenSortKey key)
    {
        var request = OptionScreenIntentRules.TryMatch(message);
        Assert.NotNull(request);
        Assert.Equal(key, request!.Screen!.Values.SortKey);
        Assert.Equal("اخابر", request.SubjectText);
    }

    [Fact]
    public void Rules_ReadAnImpliedVolatilityBoundInPercent()
    {
        var request = OptionScreenIntentRules.TryMatch("غربال اختیار معامله با نوسان ضمنی بالای ۶۰٪");
        Assert.NotNull(request);
        Assert.Equal(0.6m, request!.Screen!.Values.MinimumImpliedVolatility);
        Assert.Equal(string.Empty, request.SubjectText);
    }

    [Fact]
    public void Rules_MarkAFilterOutsideTheCatalogue()
    {
        var request = OptionScreenIntentRules.TryMatch("اختیارهای اخابر با اهرم بیشتر از ۵");
        Assert.NotNull(request);
        Assert.Equal(OptionScreenSpec.UnsupportedFilterProblem, request!.Screen!.Problem);
    }

    [Theory]
    [InlineData("اختیار خرید اخابر")]
    [InlineData("تحلیل ضمخا9021")]
    [InlineData("نوسان اخابر")]
    [InlineData("نوسان ضمنی و تاریخی اخابر")]
    [InlineData("سود و زیان ضمخا9021 در سررسید")]
    [InlineData("بهترین اختیار خرید اخابر با اسپرد کمتر از ۵٪")]
    [InlineData("کدام اختیار خرید اخابر مناسب است")]
    [InlineData("فروش اخابر")]
    public void Rules_LeaveOtherWordingsToTheirRoutes(string message) =>
        Assert.Null(OptionScreenIntentRules.TryMatch(message));

    [Fact]
    public void Slot_RoundTrips()
    {
        var request = OptionScreenIntentRules.TryMatch("اختیار خریدهای اخابر با اسپرد کمتر از ۵٪ و دلتای بالای ۰٫۵")!;

        var slot = request.SlotValue;
        var parsed = OptionScreenSpec.Parse(slot);

        Assert.Contains("kind=screen", slot, StringComparison.Ordinal);
        Assert.Equal(request.Screen!.Values.Right, parsed.Values.Right);
        Assert.Equal(request.Screen.Values.MaximumRelativeSpread, parsed.Values.MaximumRelativeSpread);
        Assert.Equal(request.Screen.Values.MinimumAbsoluteDelta, parsed.Values.MinimumAbsoluteDelta);
        Assert.Equal("اخابر", parsed.Underlying);
        Assert.Null(parsed.Problem);
    }

    // ── Executor, text, billing, switch ─────────────────────────────────────

    [Fact]
    public async Task Executor_AnswersRows_AndExplainsInvalidFiltersAndNoMatches()
    {
        var stored = Stored("ضخا1", Guid.NewGuid(), 10_000m, []);
        var source = new OptionScreenSource(
            SnapshotDate, [stored],
            new Dictionary<Guid, OptionCurrentBook> { [stored.Snapshot.ContractInstrumentId] = new(300m, 50, 320m, 40, 1_200) },
            Now, Now);
        var executor = new OptionScreenCapabilityExecutor(new OptionScreenerUseCase(new FakeStore(source), new FakeUnderlyings(["اخابر"]), new FixedClock(Now)));

        var answered = await executor.ExecuteAsync(Frame("اختیار خریدهای اخابر با اسپرد کمتر از ۱۰٪"), Context(), CancellationToken.None);
        Assert.Equal(CapabilityExecutionStatus.Executed, answered.Status);
        var payload = Assert.IsType<OptionAnalytics>(answered.Payload);
        Assert.Equal(OptionAnalytics.CurrentVersion, payload.Version);
        Assert.Equal(50, payload.Screen!.Limit);

        var none = await executor.ExecuteAsync(Frame("اختیار خریدهای اخابر با اسپرد کمتر از ۱٪"), Context(), CancellationToken.None);
        Assert.Equal(OptionScreenUnavailableReason.NoMatches, Assert.IsType<OptionScreenUnavailable>(none.Payload).Reason);

        var invalid = await executor.ExecuteAsync(Frame("اختیارهای اخابر با اهرم بیشتر از ۵"), Context(), CancellationToken.None);
        Assert.Equal(OptionScreenUnavailableReason.InvalidFilters, Assert.IsType<OptionScreenUnavailable>(invalid.Payload).Reason);
    }

    [Fact]
    public async Task Text_ListsTheFiltersBothTimesAndAtMostTenRows()
    {
        var rows = Enumerable.Range(1, 14).Select(index => Stored("ضخا" + index.ToString("00"), Guid.NewGuid(), 10_000m, [])).ToArray();
        var books = rows.ToDictionary(row => row.Snapshot.ContractInstrumentId, _ => new OptionCurrentBook(300m, 50, 320m, 40, 1_200));
        OptionScreenCriteria.TryCreate(new OptionScreenRequestValues(Right: OptionRight.Call, MaximumRelativeSpread: 0.1m, Limit: 50), out var criteria);
        var screen = (await new OptionScreenerUseCase(
                new FakeStore(new OptionScreenSource(SnapshotDate, rows, books, Now, Now)), new FakeUnderlyings(["اخابر"]), new FixedClock(Now))
            .ExecuteAsync(new OptionScreenQuery(criteria!), CancellationToken.None)).Analysis!;

        var text = OptionAnalyticsTextComposer.Compose(new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Screen, Screen: screen));

        Assert.StartsWith(OptionAnalyticsWording.ScreenTitle, text, StringComparison.Ordinal);
        Assert.Contains("نوع اختیار خرید", text, StringComparison.Ordinal);
        Assert.Contains("اسپرد نسبی حداکثر 10.0٪", text, StringComparison.Ordinal);
        Assert.Contains("پایان روز 1405/09/08", text, StringComparison.Ordinal);
        Assert.Contains("سرخط، اسپرد و عمق: 1405/09/09 09:30", text, StringComparison.Ordinal);
        Assert.Contains("10 ردیف نخست از 14 ردیف", text, StringComparison.Ordinal);
        Assert.Contains("10. ضخا10", text, StringComparison.Ordinal);
        Assert.DoesNotContain("11. ", text, StringComparison.Ordinal);
        Assert.DoesNotContain(BannedWords, word => text.Contains(word, StringComparison.Ordinal));
    }

    [Fact]
    public void UnavailableText_NamesTheReason_AndInvalidFiltersListTheCatalogue()
    {
        Assert.All(Enum.GetValues<OptionScreenUnavailableReason>(),
            reason => Assert.True(OptionAnalyticsWording.ScreenFailures.ContainsKey(reason), reason.ToString()));
        Assert.Contains(OptionAnalyticsWording.ScreenCatalogue,
            OptionAnalyticsTextComposer.Unavailable(new OptionScreenUnavailable("اخابر", OptionScreenUnavailableReason.InvalidFilters)),
            StringComparison.Ordinal);
        Assert.Equal("برای شستا قرارداد اختیار معاملهٔ فعالی ثبت نشده است.",
            OptionAnalyticsTextComposer.Unavailable(new OptionScreenUnavailable("شستا", OptionScreenUnavailableReason.NoOptionContracts)));
    }

    [Fact]
    public void Wording_HasNoRecommendationWords() =>
        Assert.All(OptionAnalyticsWording.All, text => Assert.DoesNotContain(BannedWords, word => text.Contains(word, StringComparison.Ordinal)));

    [Fact]
    public void Billing_ChargesOneCreditOnlyForAScreenWithRows()
    {
        Assert.Equal(OptionAnalyticsBillingPolicy.ScreenAnsweredStatus, OptionAnalyticsBillingPolicy.AnsweredStatus(OptionAnalyticsKind.Screen));
        Assert.Equal(1m, OptionAnalyticsBillingPolicy.FixedCredits(OptionAnalyticsBillingPolicy.ScreenAnsweredStatus));
        Assert.Equal(AiQueryBillingOperationSelector.DefaultOperationCode,
            AiQueryBillingOperationSelector.Select(OptionAnalyticsCapability.ScreenCode, "اختیارهای اخابر به ترتیب اهرم"));
        Assert.False(new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Screen).HasFigures());
    }

    [Fact]
    public void Availability_FollowsTheScreenSwitch()
    {
        var off = new ChatCapabilityAvailability(FinancialDataChatProvider.NoavaranAmin);
        var on = new ChatCapabilityAvailability(FinancialDataChatProvider.NoavaranAmin, ChatCapabilitySourceMap.Empty, optionScreenEnabled: true);

        Assert.False(off.Evaluate(CapabilityExecutionRoutes.OptionScreen).IsAvailable);
        Assert.True(on.Evaluate(CapabilityExecutionRoutes.OptionScreen).IsAvailable);
        Assert.False(on.Evaluate(CapabilityExecutionRoutes.OptionScenario).IsAvailable);
        Assert.Contains(CapabilityExecutionRoutes.OptionScreen, CapabilityExecutionRoutes.All);
    }

    // ── Fixtures ─────────────────────────────────────────────────────────────

    private static IReadOnlyList<DailyImpliedVolatility> Series(int count, Func<int, decimal> value, int backfilledBelow = 0) =>
        Enumerable.Range(0, count)
            .Select(index => new DailyImpliedVolatility(
                new DateOnly(2026, 1, 1).AddDays(index), value(index), "ضخا1", new DateOnly(2027, 1, 1), 10_000m, index < backfilledBelow))
            .ToArray();

    private static OptionScreenSnapshotRow Stored(string symbol, Guid id, decimal strike, IReadOnlyList<string> flags, DateOnly? expiry = null) =>
        new(
            new OptionDailySnapshot(
                id, Guid.Parse("00000000-0000-0000-0000-000000000001"), SnapshotDate, OptionSide.Call, strike, 1_000,
                expiry ?? SnapshotDate.AddDays(60), 10_500m, "mid", 310m, 300m, 320m, 0.0645m, 50, 40, 1_000, 20m, 6_200_000m,
                800m, null, 1.58m, 0.45m, null, 0.44m, 0.46m, 0.40m, 0.41m, 0.42m, 0.62m, 0.0003m, -4.1m, 18.2m, 9.4m, null,
                12.3m, 0.415m, new DateOnly(2026, 11, 1), flags, 1, OptionSnapshotSource.EndOfDay),
            symbol,
            "اخابر",
            new DateTimeOffset(2026, 11, 29, 14, 0, 0, TimeSpan.Zero));

    private static ValidatedQueryFrame Frame(string message)
    {
        var request = OptionScreenIntentRules.TryMatch(message)!;
        var interpretation = OptionAnalyticsIntentRules.BuildInterpretation(message, request, 1);
        return new ValidatedQueryFrame(
            OptionAnalyticsCapability.ScreenCode,
            1,
            [new ResolvedQuerySlot(QuerySlotType.MetricSet, request.SlotValue, QueryValueProvenance.UserExplicit, 1m, QuerySlotValidationState.Valid, OptionAnalyticsCapability.ScreenCode)],
            interpretation);
    }

    private static QueryExecutionContext Context() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "test", "fa");

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeUnderlyings(IReadOnlyList<string> symbols) : IOptionMarketSnapshotReader
    {
        public Task<OptionMarketSnapshot?> GetAsync(string underlyingSymbol, DateOnly? expiryDate, int maxExpiries, CancellationToken cancellationToken) =>
            Task.FromResult<OptionMarketSnapshot?>(null);

        public Task<OptionContractReference?> FindContractAsync(string contractSymbol, CancellationToken cancellationToken) =>
            Task.FromResult<OptionContractReference?>(null);

        public Task<IReadOnlyList<string>> ListUnderlyingSymbolsAsync(CancellationToken cancellationToken) => Task.FromResult(symbols);

        public Task<IReadOnlyList<decimal>> GetUnderlyingDailyClosesAsync(string underlyingSymbol, int days, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<decimal>>([]);
    }

    private sealed class FakeStore(OptionScreenSource? source) : IOptionDailyAnalyticsStore
    {
        public Task<OptionScreenSource?> ReadScreenSourceAsync(string? underlyingSymbol, CancellationToken cancellationToken) =>
            Task.FromResult(source);

        public Task<OptionSnapshotWriteResult> SaveEndOfDayAsync(IReadOnlyCollection<OptionDailySnapshot> rows, DateTimeOffset computedAt, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<OptionSnapshotWriteResult> InsertMissingAsync(IReadOnlyCollection<OptionDailySnapshot> rows, DateTimeOffset computedAt, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<int> CountMissingAsync(IReadOnlyCollection<(Guid ContractInstrumentId, DateOnly TradingDate)> keys, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<DateOnly?> GetLatestEndOfDayDateAsync(CancellationToken cancellationToken) => Task.FromResult(source?.SnapshotDate);

        public Task<DateOnly?> GetEarliestEndOfDayDateAsync(CancellationToken cancellationToken) => Task.FromResult(source?.SnapshotDate);

        public Task<OptionImpliedVolatilityWindow> ReadImpliedVolatilityWindowAsync(string underlyingSymbol, int windowTradingDays, CancellationToken cancellationToken) =>
            Task.FromResult(new OptionImpliedVolatilityWindow(null, null, []));

        public Task<int> DeleteOlderThanAsync(DateOnly before, int maximumRows, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
