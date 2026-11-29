using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Change 171 <c>scenario-direct-answer-and-feasibility</c>. Fixture: the owner's test of 2026-11-29 — ضمخا۹۰۲۳, a call on
/// اخابر, strike 1,200, contract size 1,000, expiry 2026-12-09 (10 days), spot 1,533 at the upper limit of a 3% band,
/// entry 376, trade fee 0.1%, exercise fee 0.05%, transfer tax 0.5%, implied volatility 158.6%, rate 41.5%.
/// </summary>
public sealed class OptionScenario171DirectAnswerTests
{
    private static readonly DateOnly Today = new(2026, 11, 29); // a Sunday
    private static readonly OptionTradingCosts Costs = new(0.001m, 0.0005m, 0.005m);

    // U = 1,533 (spot at the upper limit), L = 1,443.7 → b = 89.3 ÷ 2,976.7 ≈ 3%.
    private static readonly DailyPriceBand Band = new(1_443.7m, 1_533m);

    private static OptionScenarioResult Run(
        OptionStance stance = OptionStance.Long,
        OptionRight right = OptionRight.Call,
        decimal strike = 1_200m,
        int quantity = 1,
        IReadOnlyCollection<double>? moves = null,
        DailyPriceBand? band = null,
        bool bandIsCurrent = true,
        bool withBand = true)
    {
        Assert.Equal(ScenarioAxesRejection.None, ScenarioAxes.TryCreate(10, moves, [7], null, out var axes));
        var position = OptionPosition.Create(stance, right, quantity, 376, stance == OptionStance.Covered ? 1_533 : null);
        return OptionScenarioCalculator.Calculate(new OptionScenarioInputs(
            new ListedOptionTerms(right, strike, 1_000, Today.AddDays(10)),
            1_533m,
            Today,
            Math.Log(1 + 0.415),
            1.586,
            position,
            Costs,
            axes!,
            withBand ? band ?? Band : null,
            bandIsCurrent));
    }

    private static ScenarioNode Node(OptionScenarioResult result, double move, int offset, double shift = 0) =>
        result.Nodes.Single(node => Math.Abs(node.Move - move) < 1e-9 && node.DayOffset == offset && node.VolatilityShiftPoints == shift);

    // ── Trading sessions (AC-02) ────────────────────────────────────────────

    [Fact]
    public void Sessions_CountSaturdayToWednesdayAfterTheValuationDate()
    {
        Assert.Equal(5, TradingSessions.Between(Today, new DateOnly(2026, 12, 6)));
        Assert.Equal(8, TradingSessions.Between(Today, new DateOnly(2026, 12, 9)));
        Assert.Equal(0, TradingSessions.Between(Today, Today));
        // Thursday 2026-12-03 and Friday 2026-12-04 are not sessions.
        Assert.Equal(TradingSessions.Between(Today, new DateOnly(2026, 12, 2)), TradingSessions.Between(Today, new DateOnly(2026, 12, 4)));
    }

    // ── Feasibility (AC-03) ─────────────────────────────────────────────────

    [Fact]
    public void Feasibility_FollowsTheBandFromTodaysLimits()
    {
        var result = Run();

        Assert.False(Node(result, 0.10, 0).Feasible);   // at the upper limit: no rise today
        Assert.True(Node(result, 0.0, 0).Feasible);
        Assert.True(Node(result, -0.05, 0).Feasible);   // 1,456 ≥ L = 1,443.7
        Assert.True(Node(result, 0.10, 7).Feasible);    // 5 sessions: 1,533 × 1.03⁵ ≈ 1,777
        Assert.True(Node(result, 0.15, 7).Feasible);
        Assert.False(Node(result, 0.20, 7).Feasible);
        Assert.True(Node(result, 0.25, 10).Feasible);   // 8 sessions: ≈ 1,942
        Assert.False(Node(result, 0.30, 10).Feasible);
        Assert.Equal(4, result.DaysToReach.Single(item => Math.Abs(item.Move - 0.10) < 1e-9).TradingDays);
        Assert.Equal(0, result.DaysToReach.Single(item => Math.Abs(item.Move + 0.05) < 1e-9).TradingDays);
        Assert.Equal(ScenarioBandStatus.Current, result.BandStatus);
        Assert.Equal([0, 7, 10], result.Reach.Select(range => range.DayOffset));
        Assert.Equal([0, 5, 8], result.Reach.Select(range => range.Sessions));
    }

    [Fact]
    public void Extremes_AreChosenAmongFeasibleCells_PerVolatilityShift()
    {
        var result = Run();

        // The best reachable outcome is +25% at expiry, not +30% today (owner's finding).
        Assert.Equal(0.25, result.Maximum.Move, 9);
        Assert.Equal(10, result.Maximum.DayOffset);
        Assert.True(result.Minimum.Feasible);
        Assert.Equal(3, result.Extremes.Count);
        foreach (var item in result.Extremes)
        {
            var feasible = result.Nodes.Where(node => node.VolatilityShiftPoints == item.VolatilityShiftPoints && node.Feasible).ToArray();
            Assert.Equal(feasible.Max(node => node.ProfitLoss), item.Maximum.ProfitLoss);
            Assert.Equal(feasible.Min(node => node.ProfitLoss), item.Minimum.ProfitLoss);
        }
    }

    [Fact]
    public void WithAnEarlierDaysBand_TodaysLimitsAreTheSpotPlusMinusTheWidth()
    {
        var result = Run(bandIsCurrent: false);

        Assert.Equal(ScenarioBandStatus.EarlierDay, result.BandStatus);
        // spot × 1.03 ≈ 1,579: +3% is reachable today, +5% is not.
        Assert.True(result.Reach[0].Contains(1_533 * 1.029));
        Assert.False(Node(result, 0.05, 0).Feasible);
    }

    [Fact]
    public void WithoutABand_EveryNodeIsFeasible_AndReachIsUnknown()
    {
        var result = Run(withBand: false);

        Assert.Equal(ScenarioBandStatus.Unknown, result.BandStatus);
        Assert.All(result.Nodes, node => Assert.True(node.Feasible));
        Assert.Empty(result.Reach);
        Assert.Empty(result.DaysToReach);
    }

    // ── Full-loss threshold (AC-08) ─────────────────────────────────────────

    [Fact]
    public void Threshold_OfALongCall_IsTheStrikePlusTheExerciseFee_RoundedDown()
    {
        var threshold = Run().LapseThreshold;

        Assert.Equal(1_200.6, threshold.Price, 9);
        Assert.Equal(1_200m, threshold.WholeRialPrice);
        Assert.Equal(1_200.0 / 1_533 - 1, threshold.MoveFromSpot, 9);
        Assert.Equal(ScenarioLapseOutcome.FullLoss, threshold.Outcome);
    }

    [Theory]
    [InlineData(OptionStance.Short, ScenarioLapseOutcome.PremiumKept)]
    [InlineData(OptionStance.Covered, ScenarioLapseOutcome.NotExercised)]
    public void Threshold_Outcome_FollowsTheStance(OptionStance stance, ScenarioLapseOutcome expected) =>
        Assert.Equal(expected, Run(stance).LapseThreshold.Outcome);

    [Fact]
    public void Threshold_OfAPut_IsTheStrikeLessTheExerciseFeeAndTax_RoundedUp()
    {
        // 1,000 × (1 − 0.0005 − 0.005) = 994.5 → 995 or more: the put lapses.
        var threshold = Run(right: OptionRight.Put, strike: 1_000m).LapseThreshold;

        Assert.Equal(994.5, threshold.Price, 9);
        Assert.Equal(995m, threshold.WholeRialPrice);
    }

    [Fact]
    public void AtOrBeyondTheThreshold_ALongCallLosesEverythingPaid()
    {
        var result = Run(moves: [1_200.0 / 1_533 - 1]);
        var atThreshold = result.Nodes.Single(node => Math.Abs(node.Move - Math.Round(1_200.0 / 1_533 - 1, 4)) < 1e-9 && node.DayOffset == 10 && node.VolatilityShiftPoints == 0);

        Assert.False(atThreshold.Exercised);
        Assert.Equal(-376 * 1.001 * 1_000, atThreshold.ProfitLoss, 6);
    }

    // ── Capital and percent (AC-07) ─────────────────────────────────────────

    [Fact]
    public void Capital_IsTotalPaid_NetCapital_OrPremiumReceived()
    {
        var paid = Run(quantity: 2).Capital;
        var net = Run(OptionStance.Covered).Capital;
        var received = Run(OptionStance.Short).Capital;

        Assert.Equal(ScenarioCapitalBasis.TotalPaid, paid.Basis);
        Assert.Equal(376 * 1.001 * 2_000, paid.Amount, 6);
        Assert.Equal(ScenarioCapitalBasis.NetCapital, net.Basis);
        Assert.Equal((1_533 - 376 + 0.376) * 1_000, net.Amount, 6);
        Assert.Equal(ScenarioCapitalBasis.PremiumReceived, received.Basis);
        Assert.Equal(376_000, received.Amount, 6);
    }

    [Theory]
    [InlineData(109_324.7, 109_324)]
    [InlineData(-43_976.2, -43_977)]
    [InlineData(-375_876.0000000001, -375_876)]
    [InlineData(-375_875.9999999999, -375_876)]
    public void ProfitLoss_IsWholeRialRoundedDown(double value, int expected) =>
        Assert.Equal(expected, OptionScenarioPayloadMapper.FloorWhole(value));

    [Theory]
    [InlineData(109_324, 376_376, 0.290)]
    [InlineData(-1_000, 3_000, -0.334)]
    [InlineData(1_000, 3_000, 0.333)]
    [InlineData(-376_376, 376_376, -1.000)]
    public void Percent_IsOneDecimalOfAPercent_RoundedDown(int profitLoss, int capital, double expected) =>
        Assert.Equal((decimal)expected, OptionScenarioPayloadMapper.PercentOf(profitLoss, capital));

    // ── Curves (design D7) ──────────────────────────────────────────────────

    [Fact]
    public void Curves_MatchTheGridAtGridPoints_AndIncludeTheThreshold()
    {
        var result = Run();

        Assert.Equal(-0.30, result.CurveMoves[0], 9);
        Assert.Equal(0.30, result.CurveMoves[^1], 9);
        Assert.Contains(result.CurveMoves, move => Math.Abs(move - (result.LapseThreshold.Price / 1_533 - 1)) < 1e-12);
        Assert.InRange(result.CurveMoves.Count, 61, 101 + 4);
        Assert.Equal(3 * 3, result.Curves.Count);
        foreach (var curve in result.Curves)
            foreach (var node in result.Nodes.Where(node => node.DayOffset == curve.DayOffset && node.VolatilityShiftPoints == curve.VolatilityShiftPoints))
            {
                var index = result.CurveMoves.ToList().FindIndex(move => Math.Abs(move - node.Move) < 1e-9);
                Assert.Equal(node.ProfitLoss, curve.ProfitLoss[index], 6);
            }
    }

    [Fact]
    public void ExpiryCurve_IsExactBetweenItsPoints()
    {
        // −0.2195 lies between −22% and the threshold (−21.68%), −0.2135 between the threshold and −21%.
        var probes = new[] { 0.123, -0.2195, -0.2135 };
        var result = Run(moves: probes);
        var expiry = result.Curves.Single(curve => curve.DayOffset == 10 && curve.VolatilityShiftPoints == 0);
        var moves = result.CurveMoves.ToList();

        foreach (var move in probes)
        {
            var exact = Node(result, move, 10).ProfitLoss;
            var lower = moves.FindLastIndex(point => point < move);
            var upper = lower + 1;
            Assert.True(moves[upper] > move);
            var ratio = (move - moves[lower]) / (moves[upper] - moves[lower]);
            var interpolated = expiry.ProfitLoss[lower] + ratio * (expiry.ProfitLoss[upper] - expiry.ProfitLoss[lower]);
            Assert.Equal(exact, interpolated, 3);
        }
    }

    // ── Entry price (AC-01) ─────────────────────────────────────────────────

    private static OptionMarketContract Contract(params (decimal Bid, long BidVolume, decimal Ask, long AskVolume)[] levels) =>
        new("ضمخا9023", OptionSide.Call, 1_200m, Today.AddDays(10), 1_000, 100, 376m,
            levels.Select((level, index) =>
            {
                Assert.True(OptionOrderBookLevel.TryCreate(index + 1, level.Bid, level.BidVolume, 1, level.Ask, level.AskVolume, 1, out var created));
                return created!;
            }).ToArray(),
            Today);

    private static readonly OptionPriceBasis Mid = new(OptionPriceBasisKind.Mid, 375.5m, OptionBookCondition.TwoSided, 375m, 376m, 0.003m, true);

    [Theory]
    [InlineData(OptionStance.Long, 376, "ask_fill")]
    [InlineData(OptionStance.Short, 375, "bid_fill")]
    [InlineData(OptionStance.Covered, 375, "bid_fill")]
    public void EntryPrice_IsTheSideThePositionTrades(OptionStance stance, int expected, string source)
    {
        var (price, from) = OptionScenarioUseCase.EntryPrice(new OptionScenarioQuery("ضمخا9023", stance), Contract((375m, 10, 376m, 10)), Mid, true);

        Assert.Equal(expected, price);
        Assert.Equal(source, from);
    }

    [Fact]
    public void EntryPrice_OfAMultiLevelFill_IsRoundedUpForABuyerAndDownForASeller()
    {
        // Ask: 3 at 375 and 2 at 376 → 375.4; bid: 3 at 375 and 2 at 374 → 374.6.
        var contract = Contract((375m, 3, 375m, 3), (374m, 2, 376m, 2));

        Assert.Equal(376m, OptionScenarioUseCase.EntryPrice(new OptionScenarioQuery("ضمخا9023", OptionStance.Long, 5), contract, Mid, true).Price);
        Assert.Equal(374m, OptionScenarioUseCase.EntryPrice(new OptionScenarioQuery("ضمخا9023", OptionStance.Short, 5), contract, Mid, true).Price);
    }

    [Fact]
    public void EntryPrice_FallsBackToTheBasis_AndKeepsAUserPrice()
    {
        var thin = Contract((375m, 1, 376m, 1));

        // The book cannot fill 5 contracts: the mid 375.5 is rounded by side.
        Assert.Equal((376m, "market_basis"), OptionScenarioUseCase.EntryPrice(new OptionScenarioQuery("ضمخا9023", Quantity: 5), thin, Mid, true));
        Assert.Equal((375m, "market_basis"), OptionScenarioUseCase.EntryPrice(new OptionScenarioQuery("ضمخا9023", OptionStance.Short, 5), thin, Mid, true));
        // A stale book is not filled.
        Assert.Equal("market_basis", OptionScenarioUseCase.EntryPrice(new OptionScenarioQuery("ضمخا9023"), thin, Mid, false).Source);
        Assert.Equal((380.5m, "user"), OptionScenarioUseCase.EntryPrice(new OptionScenarioQuery("ضمخا9023", EntryPrice: 380.5m), thin, Mid, true));
    }
}
