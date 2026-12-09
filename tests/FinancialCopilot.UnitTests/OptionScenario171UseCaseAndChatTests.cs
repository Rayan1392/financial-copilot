using System.Text.Json;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.MarketPrices;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;
using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.RiskFreeRates;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 171 tasks 2–4 — the scenario use case over fakes, the intent rules, the text answer and billing.</summary>
public sealed class OptionScenario171UseCaseAndChatTests
{
    private static readonly string[] BannedWords = ["بهترین", "مناسب", "پیشنهاد", "فرصت"];
    private static readonly DateOnly TradingDate = new(2026, 11, 29);
    private static readonly DateTimeOffset ObservedAt = new(2026, 11, 29, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid UnderlyingId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid CallId = Guid.Parse("00000000-0000-0000-0000-000000000002");

    // ── Use case ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task DefaultGrid_UsesTheMarketBasisAndTheImpliedVolatility()
    {
        var outcome = await UseCase().ExecuteAsync(new OptionScenarioQuery("ضمخا9021"), CancellationToken.None);

        Assert.Equal(OptionScenarioFailure.None, outcome.Failure);
        var s = outcome.Analysis!;
        Assert.Equal("long", s.Stance);
        Assert.Equal("long_call", s.Position);
        // Change 171 D1: a buyer enters at the ask-side fill (level 1 ask 320), not at the mid (310).
        Assert.Equal(320m, s.EntryPrice);
        Assert.Equal("ask_fill", s.EntryPriceSource);
        Assert.Equal("mid", s.MarketBasisKind);
        Assert.Equal("implied_at_basis", s.VolatilitySource);
        Assert.Equal(13, s.Moves.Count);
        Assert.Equal([0, 7, 14, 73], s.DayOffsets);
        Assert.Equal(TradingDate.AddDays(73), s.ValuationDates[^1]);
        Assert.Equal([-10m, 0m, 10m], s.VolatilityShifts);
        Assert.Equal(s.Moves.Count * s.DayOffsets.Count * s.VolatilityShifts.Count, s.Nodes.Count);
        Assert.Empty(s.RequestedMoves);
        Assert.Empty(s.RequestedDays);
        Assert.Null(s.ShareEntryPrice);
        // Band 9,500–10,500 → b = 1,000 ÷ 20,000.
        Assert.Equal(0.05m, s.BandWidth);
        Assert.Null(s.DaysToReachMissing);
        Assert.NotEmpty(s.DaysToReach);
        Assert.All(s.Nodes.Where(node => node.Feasible && node.VolatilityShift == 0),
            node => Assert.True(node.ProfitLoss >= s.Minimum.ProfitLoss && node.ProfitLoss <= s.Maximum.ProfitLoss));
        // A long call loses at most the premium plus the opening fee: 320 × 1,000 × (1 + 0.00103), whole rial (BUG-137 fee).
        Assert.Equal(-320_330m, s.Minimum.ProfitLoss);
        Assert.Single(s.BreakEvens);
        Assert.True(new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Scenario, Scenario: s).HasFigures());
    }

    [Fact]
    public async Task SameInputs_GiveTheSameJson()
    {
        var query = new OptionScenarioQuery("ضمخا9021", OptionStance.Short, 3, 300m, [0.1m], null, [20], [5m]);

        var first = JsonSerializer.Serialize((await UseCase().ExecuteAsync(query, CancellationToken.None)).Analysis);
        var second = JsonSerializer.Serialize((await UseCase().ExecuteAsync(query, CancellationToken.None)).Analysis);

        Assert.Equal(first, second);
    }

    [Fact]
    public async Task RequestedAxes_AreMergedAndTargetsBecomeChanges()
    {
        var outcome = await UseCase().ExecuteAsync(
            new OptionScenarioQuery("ضمخا9021", Moves: [0.12m], TargetPrices: [11_000m], Days: [20, 200], VolatilityShifts: [15m]),
            CancellationToken.None);

        var s = outcome.Analysis!;
        Assert.Equal(OptionScenarioFailure.None, outcome.Failure);
        Assert.Contains(0.12m, s.Moves);
        Assert.Contains(0.1m, s.Moves);
        Assert.Equal([0.12m, 0.1m], s.RequestedMoves);
        // Requested days replace the defaults; a day past expiry is left out.
        Assert.Equal([0, 20, 73], s.DayOffsets);
        Assert.Equal([20], s.RequestedDays);
        Assert.Contains(15m, s.VolatilityShifts);
        Assert.Equal([15m], s.RequestedVolatilityShifts);
    }

    [Fact]
    public async Task UserEntryPrice_IsUsedAndNamed()
    {
        var s = (await UseCase().ExecuteAsync(new OptionScenarioQuery("ضمخا9021", OptionStance.Short, 2, 280m), CancellationToken.None)).Analysis!;

        Assert.Equal(280m, s.EntryPrice);
        Assert.Equal("user", s.EntryPriceSource);
        Assert.Equal(310m, s.MarketBasisPrice);
        Assert.Equal("short_call", s.Position);
        Assert.Equal(2, s.Quantity);
    }

    [Fact]
    public async Task NoMarketPrice_WithoutEntryPrice_AsksForIt_AndWithOneUsesHistoricalVolatility()
    {
        var stale = Snapshot(orderBookObservedAt: ObservedAt.AddDays(-3), lastTradeDate: TradingDate.AddDays(-1));

        var missing = await UseCase(stale).ExecuteAsync(new OptionScenarioQuery("ضمخا9021"), CancellationToken.None);
        var given = await UseCase(stale).ExecuteAsync(new OptionScenarioQuery("ضمخا9021", EntryPrice: 300m), CancellationToken.None);

        Assert.Equal(OptionScenarioFailure.NoEntryPrice, missing.Failure);
        Assert.Null(missing.Analysis);
        Assert.Equal(OptionScenarioFailure.None, given.Failure);
        Assert.Equal("historical", given.Analysis!.VolatilitySource);
        Assert.Equal("none", given.Analysis.MarketBasisKind);
    }

    [Fact]
    public async Task CoveredCall_CarriesTheSharePrice_AndIsRefusedForAPut()
    {
        var covered = await UseCase().ExecuteAsync(new OptionScenarioQuery("ضمخا9021", OptionStance.Covered), CancellationToken.None);
        var onPut = await UseCase().ExecuteAsync(new OptionScenarioQuery("طمخا9021", OptionStance.Covered), CancellationToken.None);

        Assert.Equal("covered_call", covered.Analysis!.Position);
        Assert.Equal(10_000m, covered.Analysis.ShareEntryPrice);
        Assert.Equal(OptionScenarioFailure.PositionNotForContract, onPut.Failure);
    }

    [Fact]
    public async Task PutContract_IsALongPutByDefault()
    {
        var s = (await UseCase().ExecuteAsync(new OptionScenarioQuery("طمخا9021"), CancellationToken.None)).Analysis!;

        Assert.Equal("long_put", s.Position);
        Assert.Equal(OptionSide.Put, s.Side);
    }

    [Theory]
    [InlineData(0.6, 0, 0, ScenarioAxesRejection.MoveOutOfRange)]
    [InlineData(0, 4, 0, ScenarioAxesRejection.TooManyDates)]
    [InlineData(0, 0, 60, ScenarioAxesRejection.ShiftOutOfRange)]
    public async Task AxesOverTheCaps_AreRejected(double move, int dayCount, double shift, ScenarioAxesRejection expected)
    {
        var query = new OptionScenarioQuery(
            "ضمخا9021",
            Moves: move == 0 ? null : [(decimal)move],
            Days: dayCount == 0 ? null : Enumerable.Range(1, dayCount).ToArray(),
            VolatilityShifts: shift == 0 ? null : [(decimal)shift]);

        var outcome = await UseCase().ExecuteAsync(query, CancellationToken.None);

        Assert.Equal(OptionScenarioFailure.AxesRejected, outcome.Failure);
        Assert.Equal(expected, outcome.Rejection);
        Assert.Null(outcome.Analysis);
    }

    [Fact]
    public async Task ATargetFarFromThePrice_IsOutOfRange()
    {
        var outcome = await UseCase().ExecuteAsync(new OptionScenarioQuery("ضمخا9021", TargetPrices: [20_000m]), CancellationToken.None);

        Assert.Equal(ScenarioAxesRejection.MoveOutOfRange, outcome.Rejection);
    }

    [Fact]
    public async Task UnknownContract_AndMissingUnderlyingPrice_AreFailures()
    {
        var unknown = await UseCase().ExecuteAsync(new OptionScenarioQuery("ضخود1234"), CancellationToken.None);
        var noPrice = await UseCase(Snapshot() with { Underlying = null }).ExecuteAsync(new OptionScenarioQuery("ضمخا9021"), CancellationToken.None);

        Assert.Equal(OptionScenarioFailure.UnknownContract, unknown.Failure);
        Assert.Equal(OptionScenarioFailure.NoUnderlyingPrice, noPrice.Failure);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100_001)]
    public async Task QuantitiesOutOfBounds_AreProgrammerErrors(int quantity) =>
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            UseCase().ExecuteAsync(new OptionScenarioQuery("ضمخا9021", Quantity: quantity), CancellationToken.None));

    [Fact]
    public async Task WithoutTodaysBand_TheLatestStoredBandIsUsed_AndWithoutAnyTheDaysToReachAreMissing()
    {
        var noBandToday = new Dictionary<Guid, InstrumentStateOnDate>
        {
            [UnderlyingId] = new(InstrumentTradingStatus.Allowed, null),
            [CallId] = new(InstrumentTradingStatus.Allowed, null)
        };
        var stored = new Dictionary<DateOnly, DailyPriceBand>
        {
            [TradingDate.AddDays(-5)] = new(9_000m, 11_000m),
            [TradingDate.AddDays(-2)] = new(9_700m, 10_300m)
        };

        var fromStore = (await UseCase(states: noBandToday, bands: stored).ExecuteAsync(new("ضمخا9021"), CancellationToken.None)).Analysis!;
        var none = (await UseCase(states: noBandToday).ExecuteAsync(new("ضمخا9021"), CancellationToken.None)).Analysis!;

        Assert.Equal(0.03m, fromStore.BandWidth);
        Assert.Null(none.BandWidth);
        Assert.Equal("band_unknown", none.DaysToReachMissing);
        Assert.Empty(none.DaysToReach);
    }

    [Fact]
    public async Task WithoutAnyRate_TheScenarioIsNotComputed()
    {
        var calculator = new OptionAnalyticsCalculator(
            new FixedSeries(Closes(91)), new FixedStates(AllAllowed()), new OptionAnswersOptions { RiskFreeAnnualRate = null });
        var useCase = new OptionScenarioUseCase(new FakeReader(Snapshot()), calculator, new FixedStates(AllAllowed()));

        var outcome = await useCase.ExecuteAsync(new OptionScenarioQuery("ضمخا9021"), CancellationToken.None);

        Assert.Equal(OptionScenarioFailure.NoRiskFreeRate, outcome.Failure);
    }

    // ── Intent rules ─────────────────────────────────────────────────────────

    [Fact]
    public void ADirectQuestion_CarriesTheChangeAndTheContract()
    {
        var request = OptionScenarioIntentRules.TryMatch("اگر اخابر ۱۰٪ بالا برود ضمخا۹۰۲۱ چقدر سود می‌دهد؟");

        Assert.NotNull(request);
        Assert.Equal(OptionAnalyticsKind.Scenario, request.Kind);
        Assert.Equal(OptionAnalyticsCapability.ScenarioCode, request.CapabilityCode);
        Assert.Equal("ضمخا9021", request.SubjectText);
        Assert.Equal([0.1m], request.Scenario!.Moves);
    }

    [Theory]
    [InlineData("سود و زیان ضمخا۹۰۲۱ در سررسید")]
    [InlineData("سناریوی ضمخا9021")]
    [InlineData("سود و زیان ضمخا9021")]
    public void ScenarioWordings_UseTheDefaults(string message)
    {
        var request = OptionScenarioIntentRules.TryMatch(message);

        Assert.NotNull(request);
        Assert.False(request.Scenario!.HasAxes);
        Assert.Null(request.Scenario.Stance);
    }

    [Fact]
    public void PositionEntryDaysAndQuantity_AreRead()
    {
        var request = OptionScenarioIntentRules.TryMatch("۵ قرارداد ضمخا۹۰۲۱ را با قیمت ۸۰۰ فروختم، اگر ۲۰ روز بگذرد چه می‌شود؟");

        Assert.NotNull(request);
        Assert.Equal(5, request.Quantity);
        Assert.Equal(OptionStance.Short, request.Scenario!.Stance);
        Assert.Equal(800m, request.Scenario.EntryPrice);
        Assert.Equal([20], request.Scenario.Days);
    }

    [Theory]
    [InlineData("اگر اخابر به ۱۱۰۰۰ برسد ضمخا9021 چه می‌شود", "targets", "11000")]
    [InlineData("اگر نوسان ضمنی ۱۰ واحد بالا برود ضمخا9021 چه می‌شود", "dvol", "10")]
    [InlineData("اگر اخابر ۵ درصد پایین بیاید سود ضمخا9021", "moves", "-0.05")]
    [InlineData("اگر اخابر ۲.۵٪ بالا برود سود ضمخا9021", "moves", "0.025")]
    [InlineData("اگر دو هفته بگذرد سود ضمخا9021", null, null)]
    [InlineData("سود کاورد کال ضمخا9021", "pos", "covered")]
    public void AxisWordings_LandInTheirSlotPart(string message, string? key, string? value)
    {
        var request = OptionScenarioIntentRules.TryMatch(message);

        Assert.NotNull(request);
        if (key is not null)
            Assert.Contains($"{key}={value}", request.SlotValue, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("تحلیل ضمخا9021")] // Feature 170 keeps its wording.
    [InlineData("دلتای ضمخا9021")]
    [InlineData("اختیار خرید ضمخا9021")] // Feature 168 keeps its wording.
    [InlineData("سود ضمخا9021 بخرم؟")] // advice
    [InlineData("سود ضمخا9021 یا ضمخا9022")]
    [InlineData("سود ضمخا9021 و ضمخا9022")]
    [InlineData("اگر ضمخا9021")] // an if-word without an axis
    [InlineData("اگر اخابر ۱۰٪ برود ضمخا9021 سود")] // a change without a direction
    [InlineData("سود ضمخا9021 ۴۲")] // a number the rules cannot place
    [InlineData("سود اخابر")] // no contract
    [InlineData("")]
    public void OtherWordings_AreNotScenarios(string message) =>
        Assert.Null(OptionScenarioIntentRules.TryMatch(message));

    [Fact]
    public void Feature170Rules_DoNotTakeScenarioWordings()
    {
        Assert.NotNull(OptionAnalyticsIntentRules.TryMatch("تحلیل ضمخا9021"));
        Assert.Null(OptionComparisonIntentRules.TryMatch("سود و زیان ضمخا9021 در سررسید"));
    }

    [Theory]
    [InlineData("اگر ۲۰ روز بگذرد؟")]
    [InlineData("در سررسید؟")]
    [InlineData("اگر ۱۰٪ پایین بیاید چه می‌شود؟")]
    [InlineData("اگر نوسان ۱۰ واحد کم بشه؟")]
    public void FollowUps_AreRecognized(string message) =>
        Assert.NotNull(OptionScenarioIntentRules.TryMatchFollowUp(message));

    [Theory]
    [InlineData("دلتاش چقدره؟")]
    [InlineData("اگر ضمخا9021 ۱۰٪ بالا برود؟")]
    [InlineData("قیمت اخابر")]
    public void OtherMessages_AreNotScenarioFollowUps(string message) =>
        Assert.Null(OptionScenarioIntentRules.TryMatchFollowUp(message));

    [Fact]
    public void AFollowUp_KeepsThePositionAndReplacesTheAxes()
    {
        var earlier = OptionScenarioSpec.Default with { Stance = OptionStance.Short, EntryPrice = 800m, Moves = [0.1m] };
        var followUp = OptionScenarioIntentRules.TryMatchFollowUp("اگر ۲۰ روز بگذرد؟")!.Value;

        var merged = earlier.FollowedBy(followUp.Spec);

        Assert.Equal(OptionStance.Short, merged.Stance);
        Assert.Equal(800m, merged.EntryPrice);
        Assert.Empty(merged.Moves);
        Assert.Equal([20], merged.Days);
        Assert.Null(followUp.Quantity);
    }

    [Fact]
    public void SlotValue_RoundTrips()
    {
        var spec = new OptionScenarioSpec(OptionStance.Covered, 812.5m, [0.1m, -0.05m], [11_000m], [20], [10m, -5m]);
        var request = new OptionAnalyticsRequest(OptionAnalyticsKind.Scenario, "اخابر", 4, "ضمخا9021", spec);

        var slot = request.SlotValue;

        Assert.StartsWith("kind=scenario;qty=4;contract=ضمخا9021;", slot);
        Assert.Equal((4, "ضمخا9021"), OptionAnalyticsRequest.ParseSlot(slot));
        var parsed = OptionScenarioSpec.Parse(slot);
        Assert.Equal(spec.Stance, parsed.Stance);
        Assert.Equal(spec.EntryPrice, parsed.EntryPrice);
        Assert.Equal(spec.Moves, parsed.Moves);
        Assert.Equal(spec.TargetPrices, parsed.TargetPrices);
        Assert.Equal(spec.Days, parsed.Days);
        Assert.Equal(spec.VolatilityShifts, parsed.VolatilityShifts);
        Assert.Equal(OptionScenarioSpec.Default.SlotParts, OptionScenarioSpec.Parse("kind=scenario;moves=x;days=-3;pos=sideways").SlotParts);
    }

    // ── Change 171 scenario-direct-answer-and-feasibility ────────────────────

    [Fact]
    public async Task Headline_ForARequestedRise_ListsExpiryAndTheFeasibleDates_WithRialAndPercent()
    {
        var s = (await UseCase().ExecuteAsync(new OptionScenarioQuery("ضمخا9021", Moves: [0.10m]), CancellationToken.None)).Analysis!;

        var line = Assert.Single(s.Headline!);
        Assert.Equal("requested", line.Kind);
        Assert.Equal(0.10m, line.Move);
        Assert.Equal(11_000m, line.UnderlyingPrice);
        // Spot 10,000, today's upper limit 10,500, b = 5%: 11,000 ≤ 10,500 × 1.05 after one more session.
        Assert.Equal(1, line.MinimumSessions);
        Assert.DoesNotContain(line.Entries, entry => entry.DayOffset == 0);
        Assert.Equal([7, 14, 73], line.Entries.Select(entry => entry.DayOffset));
        Assert.Equal(TradingDate.AddDays(7), line.Entries[0].Date);
        Assert.Equal("total_paid", s.Capital!.Basis);
        Assert.Equal(320_330m, s.Capital.Amount);
        foreach (var entry in line.Entries)
        {
            var node = s.Nodes.Single(item => item.Move == 0.10m && item.DayOffset == entry.DayOffset && item.VolatilityShift == 0);
            Assert.Equal(node.ProfitLoss, entry.ProfitLoss);
            Assert.Equal(OptionScenarioPayloadMapper.PercentOf(entry.ProfitLoss, 320_320m), entry.ProfitLossPercent);
            Assert.True(entry.Feasible);
        }
    }

    [Fact]
    public async Task Headline_ListsANamedDateEvenWhenItIsNotFeasible()
    {
        // +30% = 13,000 needs 5 sessions after today (10,500 × 1.05⁵ ≈ 13,401); day 3 (2026-12-02) has 3.
        var s = (await UseCase().ExecuteAsync(new OptionScenarioQuery("ضمخا9021", Moves: [0.30m], Days: [3]), CancellationToken.None)).Analysis!;

        var line = Assert.Single(s.Headline!);
        Assert.Equal(5, line.MinimumSessions);
        var named = line.Entries.Single(entry => entry.DayOffset == 3);
        Assert.False(named.Feasible);
        Assert.Equal(73, line.Entries[^1].DayOffset);
    }

    [Fact]
    public async Task Headline_WithoutARequestedChange_IsTheExpiryResultWithNoChange()
    {
        var s = (await UseCase().ExecuteAsync(new OptionScenarioQuery("ضمخا9021"), CancellationToken.None)).Analysis!;

        var line = Assert.Single(s.Headline!);
        Assert.Equal("no_change", line.Kind);
        Assert.Equal(0m, line.Move);
        Assert.Equal(73, Assert.Single(line.Entries).DayOffset);
    }

    [Fact]
    public async Task Payload_CarriesThresholdReachExtremesAndCurves()
    {
        var s = (await UseCase().ExecuteAsync(new OptionScenarioQuery("ضمخا9021"), CancellationToken.None)).Analysis!;

        // 10,500 × (1 + 0.0005) = 10,505.25 → 10,505 or less: the call lapses.
        Assert.Equal(new OptionScenarioThresholdView(10_505m, 0.0505m, "at_or_below", "full_loss"), s.Threshold);
        Assert.Equal("current", s.BandStatus);
        Assert.Equal([0, 7, 14, 73], s.Reach!.Select(range => range.DayOffset));
        Assert.Equal((9_500m, 10_500m), (s.Reach![0].Lowest, s.Reach[0].Highest));
        Assert.Equal(3, s.Extremes!.Count);
        Assert.Equal(s.Extremes.Single(item => item.VolatilityShift == 0).Maximum, s.Maximum);
        Assert.Equal(4 * 3, s.Curves!.Count);
        Assert.All(s.Curves, curve => Assert.Equal(s.CurveMoves!.Count, curve.ProfitLoss.Count));
        Assert.All(s.Nodes, node => Assert.NotNull(node.ProfitLossPercent));
        Assert.Contains(s.Nodes, node => !node.Feasible);
    }

    [Fact]
    public async Task BandStatus_NamesAnEarlierDaysBandOrNone()
    {
        var noBandToday = new Dictionary<Guid, InstrumentStateOnDate>
        {
            [UnderlyingId] = new(InstrumentTradingStatus.Allowed, null),
            [CallId] = new(InstrumentTradingStatus.Allowed, null)
        };
        var stored = new Dictionary<DateOnly, DailyPriceBand> { [TradingDate.AddDays(-2)] = new(9_700m, 10_300m) };

        var earlier = (await UseCase(states: noBandToday, bands: stored).ExecuteAsync(new("ضمخا9021"), CancellationToken.None)).Analysis!;
        var none = (await UseCase(states: noBandToday).ExecuteAsync(new("ضمخا9021"), CancellationToken.None)).Analysis!;

        Assert.Equal("earlier_day", earlier.BandStatus);
        Assert.Equal("unknown", none.BandStatus);
        Assert.Empty(none.Reach!);
        Assert.All(none.Nodes, node => Assert.True(node.Feasible));
    }

    [Fact]
    public async Task Text_StartsWithTheDirectAnswer_AndLeavesOutTheHistoricalVolatility()
    {
        var s = (await UseCase().ExecuteAsync(new OptionScenarioQuery("ضمخا9021", Moves: [0.10m]), CancellationToken.None)).Analysis!;
        var expiry = s.Headline![0].Entries[^1];

        var text = OptionAnalyticsTextComposer.Compose(new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Scenario, Scenario: s));

        Assert.StartsWith("اگر اخابر 10٪ بالا برود (11,000 ریال)، 1 قرارداد ضمخا9021 (1,000 سهم) با 320,330 ریال هزینه:", text);
        var expiryWords = expiry.ProfitLoss > 0 ? "سود" : "زیان";
        Assert.Contains(FormattableString.Invariant($"در سررسید {Math.Abs(expiry.ProfitLoss):N0} ریال {expiryWords} ({Math.Abs(expiry.ProfitLossPercent) * 100:F1}٪)"), text);
        Assert.Contains("اگر تا 1405/09/15 برسد ", text);
        Assert.Contains("رسیدن به این قیمت دست‌کم 1 جلسهٔ معاملاتی طول می‌کشد، پس امروز شدنی نیست.", text);
        Assert.Contains("اگر قیمت سهم در سررسید 10,505 ریال یا کمتر باشد", text);
        Assert.Contains("زیان کامل در سررسید: کل 320,330 ریال پرداختی از دست می‌رود.", text);
        Assert.Contains("اعمال خودکار نیست؛ بدون درخواست، قرارداد در سود هم ممکن است بدون اعمال منقضی شود.", text);
        Assert.Contains(OptionAnalyticsWording.SessionsNote, text);
        Assert.Contains(OptionAnalyticsWording.InfeasibleMark, text);
        Assert.DoesNotContain("نوسان مدل", text);
        Assert.DoesNotContain(BannedWords, word => text.Contains(word, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Text_OfAShortPosition_MeasuresThePercentOnThePremiumReceived()
    {
        var s = (await UseCase().ExecuteAsync(new OptionScenarioQuery("ضمخا9021", OptionStance.Short, Moves: [0.10m]), CancellationToken.None)).Analysis!;

        var text = OptionAnalyticsTextComposer.Compose(new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Scenario, Scenario: s));

        Assert.Equal(new OptionScenarioCapitalView("premium_received", 300_000m), s.Capital);
        Assert.Equal("bid_fill", s.EntryPriceSource);
        Assert.Contains("با 300,000 ریال پریمیوم دریافتی:", text);
        Assert.Contains(OptionAnalyticsWording.OnPremiumReceived, text);
        Assert.Contains("اعمال برای دارنده سودی ندارد؛ اگر اعمال نکند، کل پریمیوم برای شما می‌ماند.", text);
    }

    [Fact]
    public async Task OwnersQuestion_IsAnsweredDirectly_WithRialPercentAndSessions()
    {
        // AC-06: «اگر اخابر ۱۰٪ بالا برود ضمخا۹۰۲۳ چقدر سود می‌دهد؟» — spot 1,533 at the upper limit of a 3% band, strike
        // 1,200, expiry in 10 days, book bid 375 / ask 376, one contract of 1,000 shares.
        Assert.True(OptionOrderBookLevel.TryCreate(1, 375m, 10, 1, 376m, 10, 1, out var level));
        var expiry = TradingDate.AddDays(10);
        var snapshot = new OptionMarketSnapshot(
            "اخابر",
            "IRO1MKBT0001",
            new OptionUnderlyingQuote(1_533m, TradingDate, ObservedAt),
            [expiry],
            [new OptionMarketContract("ضمخا9023", OptionSide.Call, 1_200m, expiry, 1_000, 100, 375.5m, [level!], TradingDate, CallId)],
            ObservedAt,
            ObservedAt,
            UnderlyingId);
        var states = new Dictionary<Guid, InstrumentStateOnDate>
        {
            [UnderlyingId] = new(InstrumentTradingStatus.Allowed, new DailyPriceBand(1_443.7m, 1_533m)),
            [CallId] = new(InstrumentTradingStatus.Allowed, null)
        };

        var s = (await UseCase(snapshot, states).ExecuteAsync(
            new OptionScenarioQuery("ضمخا9023", Moves: [0.10m], Days: [7]), CancellationToken.None)).Analysis!;
        var text = OptionAnalyticsTextComposer.Compose(new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Scenario, Scenario: s));

        Assert.Equal((376m, "ask_fill"), (s.EntryPrice, s.EntryPriceSource));
        Assert.Equal(new OptionScenarioCapitalView("total_paid", 376_387m), s.Capital);
        var line = Assert.Single(s.Headline!);
        // The payload keeps the price the P&L is valued at (1,533 × 1.1); answers show it as whole rial («1,686»).
        Assert.Equal(1_686.3m, line.UnderlyingPrice);
        Assert.Equal(4, line.MinimumSessions);
        Assert.Equal([7, 10], line.Entries.Select(entry => entry.DayOffset));
        Assert.All(line.Entries, entry => Assert.True(entry.Feasible));
        Assert.StartsWith("اگر اخابر 10٪ بالا برود (1,686 ریال)، 1 قرارداد ضمخا9023 (1,000 سهم) با 376,387 ریال هزینه:", text);
        foreach (var entry in line.Entries)
        {
            Assert.Equal(decimal.Floor(entry.ProfitLoss), entry.ProfitLoss);
            Assert.Equal(OptionScenarioPayloadMapper.PercentOf(entry.ProfitLoss, 376_387m), entry.ProfitLossPercent);
            var words = entry.ProfitLoss > 0 ? "سود" : "زیان";
            Assert.Contains(FormattableString.Invariant($"{Math.Abs(entry.ProfitLoss):N0} ریال {words} ({Math.Abs(entry.ProfitLossPercent) * 100:F1}٪)"), text);
        }

        Assert.Contains("رسیدن به این قیمت دست‌کم 4 جلسهٔ معاملاتی طول می‌کشد، پس امروز شدنی نیست.", text);
        Assert.Contains("اگر قیمت سهم در سررسید 1,200 ریال یا کمتر باشد", text);
    }

    // ── Text answer, billing, availability ───────────────────────────────────

    [Fact]
    public async Task Text_ShowsTheSummaryTheGridLinesAndTheNote()
    {
        var s = (await UseCase().ExecuteAsync(
            new OptionScenarioQuery("ضمخا9021", OptionStance.Covered, 2, Moves: [0.15m], Days: [20], VolatilityShifts: [10m]),
            CancellationToken.None)).Analysis!;

        var text = OptionAnalyticsTextComposer.Compose(new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Scenario, Scenario: s));

        Assert.StartsWith("اگر اخابر 15٪ بالا برود (11,500 ریال)، 2 قرارداد ضمخا9021 (2,000 سهم) با ", text);
        Assert.Contains("سناریوی سود و زیان ضمخا9021 (کاورد کال (سهم و فروش اختیار خرید) اخابر، 2 قرارداد", text);
        Assert.Contains("سربه‌سر در سررسید: ", text);
        Assert.Contains("کمترین جلسهٔ معاملاتی لازم پس از امروز با دامنهٔ نوسان: ", text);
        Assert.Contains("(15٪ بالا): امروز ", text);
        Assert.Contains("20 روز بعد ", text);
        Assert.Contains("با نوسان +10 واحد، امروز: ", text);
        Assert.Contains(OptionAnalyticsWording.ShareLegWithoutFees, text);
        Assert.Contains(OptionAnalyticsWording.ScenarioNote, text);
        Assert.EndsWith(OptionAnalyticsWording.Disclaimer, text);
        Assert.DoesNotContain(BannedWords, word => text.Contains(word, StringComparison.Ordinal));
    }

    [Fact]
    public void UnavailableText_NamesTheReason()
    {
        Assert.Equal(
            "ضمخا9999 قرارداد اختیار معاملهٔ فعالی نیست.",
            OptionAnalyticsTextComposer.Unavailable(new OptionScenarioUnavailable("ضمخا9999", OptionScenarioFailure.UnknownContract, ScenarioAxesRejection.None)));
        Assert.Equal(
            OptionAnalyticsWording.ScenarioLimits,
            OptionAnalyticsTextComposer.Unavailable(new OptionScenarioUnavailable("ضمخا9021", OptionScenarioFailure.AxesRejected, ScenarioAxesRejection.TooManyDates)));
        Assert.Contains("«ضمخا9021 را با قیمت ۸۰۰ خریدم",
            OptionAnalyticsTextComposer.Unavailable(new OptionScenarioUnavailable("ضمخا9021", OptionScenarioFailure.NoEntryPrice, ScenarioAxesRejection.None)));
        Assert.All(Enum.GetValues<OptionScenarioFailure>().Where(failure => failure != OptionScenarioFailure.None),
            failure => Assert.True(OptionAnalyticsWording.ScenarioFailures.ContainsKey(failure), failure.ToString()));
    }

    [Fact]
    public void Wording_HasNoRecommendationWords() =>
        Assert.All(OptionAnalyticsWording.All, text => Assert.DoesNotContain(BannedWords, word => text.Contains(word, StringComparison.Ordinal)));

    [Fact]
    public void Billing_ChargesOneCreditForAGrid()
    {
        Assert.Equal(OptionAnalyticsBillingPolicy.ScenarioAnsweredStatus, OptionAnalyticsBillingPolicy.AnsweredStatus(OptionAnalyticsKind.Scenario));
        Assert.Equal(1m, OptionAnalyticsBillingPolicy.FixedCredits(OptionAnalyticsBillingPolicy.ScenarioAnsweredStatus));
        Assert.Equal(AiQueryBillingOperationSelector.DefaultOperationCode, AiQueryBillingOperationSelector.Select(OptionAnalyticsCapability.ScenarioCode, "سود ضمخا9021"));
    }

    [Fact]
    public void Availability_FollowsTheScenarioSwitch()
    {
        var off = new ChatCapabilityAvailability(FinancialDataChatProvider.NoavaranAmin);
        var on = new ChatCapabilityAvailability(FinancialDataChatProvider.NoavaranAmin, ChatCapabilitySourceMap.Empty, optionScenarioEnabled: true);

        Assert.False(off.Evaluate(CapabilityExecutionRoutes.OptionScenario).IsAvailable);
        Assert.True(on.Evaluate(CapabilityExecutionRoutes.OptionScenario).IsAvailable);
        Assert.False(on.Evaluate(CapabilityExecutionRoutes.OptionContractAnalysis).IsAvailable);
        Assert.Contains(CapabilityExecutionRoutes.OptionScenario, CapabilityExecutionRoutes.All);
    }

    // ── Fixtures ─────────────────────────────────────────────────────────────

    private static OptionScenarioUseCase UseCase(
        OptionMarketSnapshot? snapshot = null,
        IReadOnlyDictionary<Guid, InstrumentStateOnDate>? states = null,
        IReadOnlyDictionary<DateOnly, DailyPriceBand>? bands = null)
    {
        var fixedStates = new FixedStates(states ?? AllAllowed(), bands);
        var calculator = new OptionAnalyticsCalculator(
            new FixedSeries(Closes(91)), fixedStates, new OptionAnswersOptions(), new FixedRate(new DateOnly(2026, 11, 1), 0.415m));
        return new OptionScenarioUseCase(new FakeReader(snapshot ?? Snapshot()), calculator, fixedStates);
    }

    private static Dictionary<Guid, InstrumentStateOnDate> AllAllowed() => new()
    {
        [UnderlyingId] = new(InstrumentTradingStatus.Allowed, new DailyPriceBand(9_500m, 10_500m)),
        [CallId] = new(InstrumentTradingStatus.Allowed, null)
    };

    private static OptionMarketSnapshot Snapshot(DateTimeOffset? orderBookObservedAt = null, DateOnly? lastTradeDate = null) =>
        new(
            "اخابر",
            "IRO1MKBT0001",
            new OptionUnderlyingQuote(10_000m, TradingDate, ObservedAt),
            [TradingDate.AddDays(73)],
            [
                Contract("ضمخا9021", OptionSide.Call, 10_500m, lastTradeDate ?? TradingDate, CallId),
                Contract("طمخا9021", OptionSide.Put, 10_000m, lastTradeDate ?? TradingDate, null)
            ],
            orderBookObservedAt ?? ObservedAt,
            ObservedAt,
            UnderlyingId);

    private static OptionMarketContract Contract(string symbol, OptionSide side, decimal strike, DateOnly lastTradeDate, Guid? id)
    {
        Assert.True(OptionOrderBookLevel.TryCreate(1, 300m, 10, 1, 320m, 10, 1, out var level));
        return new OptionMarketContract(symbol, side, strike, TradingDate.AddDays(73), 1_000, 100, 310m, [level!], lastTradeDate, id);
    }

    private static decimal[] Closes(int count) =>
        Enumerable.Range(0, count)
            .Select(index => Math.Round(10_000m * (decimal)Math.Exp(0.02 * Math.Sin(index * 1.7)), 2))
            .ToArray();

    private sealed class FakeReader(OptionMarketSnapshot snapshot) : IOptionMarketSnapshotReader
    {
        public Task<OptionMarketSnapshot?> GetAsync(string underlyingSymbol, DateOnly? expiryDate, int maxExpiries, CancellationToken cancellationToken) =>
            Task.FromResult<OptionMarketSnapshot?>(snapshot);

        public Task<OptionContractReference?> FindContractAsync(string contractSymbol, CancellationToken cancellationToken) =>
            Task.FromResult(snapshot.Contracts.FirstOrDefault(contract => contract.Symbol == contractSymbol) is { } found
                ? new OptionContractReference(found.Symbol, snapshot.UnderlyingSymbol, found.Side, found.ExpiryDate)
                : null);

        public Task<IReadOnlyList<string>> ListUnderlyingSymbolsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>([snapshot.UnderlyingSymbol]);

        public Task<IReadOnlyList<decimal>> GetUnderlyingDailyClosesAsync(string underlyingSymbol, int days, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<decimal>>([]);
    }

    private sealed class FixedSeries(IReadOnlyList<decimal> closes) : IAdjustedPriceService
    {
        public Task<AdjustedPriceResult> GetDailySeriesAsync(AdjustedPriceRequest request, CancellationToken cancellationToken)
        {
            var taken = closes.Skip(Math.Max(0, closes.Count - request.TradingDays)).ToArray();
            var points = taken
                .Select((close, index) => new AdjustedPricePoint(request.AsOf.AddDays(index - taken.Length + 1), close, 1m, close))
                .ToArray();
            return Task.FromResult(new AdjustedPriceResult(
                AdjustedPriceFailure.None, 1, request.Symbol, new AdjustedPriceSeries(request.AsOf, points, [], [])));
        }
    }

    private sealed class FixedStates(
        IReadOnlyDictionary<Guid, InstrumentStateOnDate> states,
        IReadOnlyDictionary<DateOnly, DailyPriceBand>? bands = null) : IInstrumentTradingStateReader
    {
        public Task<IReadOnlyDictionary<Guid, InstrumentStateOnDate>> GetOnDateAsync(
            IReadOnlyCollection<Guid> instrumentIds, DateOnly tradingDate, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, InstrumentStateOnDate>>(
                states.Where(pair => instrumentIds.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value));

        public Task<IReadOnlyDictionary<DateOnly, DailyPriceBand>> GetBandsAsync(
            Guid instrumentId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<DateOnly, DailyPriceBand>>(
                (bands ?? new Dictionary<DateOnly, DailyPriceBand>())
                    .Where(pair => pair.Key >= from && pair.Key <= to)
                    .ToDictionary(pair => pair.Key, pair => pair.Value));
    }

    private sealed class FixedRate(DateOnly effectiveFrom, decimal rate) : IRiskFreeRateProvider
    {
        public Task<RiskFreeRate?> GetEffectiveRateAsync(DateOnly valuationDate, CancellationToken cancellationToken) =>
            Task.FromResult<RiskFreeRate?>(RiskFreeRate.FromStored(rate, effectiveFrom, "test", null));
    }
}
