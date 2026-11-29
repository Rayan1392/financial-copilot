using System.Diagnostics;
using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 171: the scenario grid. Fixture (hand-computed): K = S = 1,000, contract size 1,000, 2 contracts, entry
/// premium 50, trade fee 0.1%, exercise fee 0.05%, transfer tax 0.5%, 30 days to expiry.
/// </summary>
public sealed class OptionScenario171Tests
{
    private static readonly DateOnly Today = new(2026, 11, 29);
    private static readonly OptionTradingCosts Costs = new(0.001m, 0.0005m, 0.005m);
    private const double Rate = 0.30;

    private static OptionScenarioResult Run(
        OptionStance stance,
        OptionRight right = OptionRight.Call,
        double volatility = 0.40,
        IReadOnlyCollection<double>? moves = null,
        IReadOnlyCollection<int>? days = null,
        IReadOnlyCollection<double>? shifts = null,
        DailyPriceBand? band = null,
        int daysToExpiry = 30)
    {
        Assert.Equal(ScenarioAxesRejection.None, ScenarioAxes.TryCreate(daysToExpiry, moves, days, shifts, out var axes));
        var position = OptionPosition.Create(stance, right, 2, 50, stance == OptionStance.Covered ? 1000 : null);
        return OptionScenarioCalculator.Calculate(new OptionScenarioInputs(
            new ListedOptionTerms(right, 1000m, 1000, Today.AddDays(daysToExpiry)),
            1000m,
            Today,
            Math.Log(1 + Rate),
            volatility,
            position,
            Costs,
            axes!,
            band));
    }

    private static ScenarioNode Node(OptionScenarioResult result, double move, int offset, double shift = 0) =>
        result.Nodes.Single(node => Math.Abs(node.Move - move) < 1e-9 && node.DayOffset == offset && node.VolatilityShiftPoints == shift);

    [Fact]
    public void Axes_Defaults_AreThirteenMovesTodayPlusSevenPlusFourteenExpiryAndThreeShifts()
    {
        Assert.Equal(ScenarioAxesRejection.None, ScenarioAxes.TryCreate(30, null, null, null, out var axes));
        Assert.Equal(13, axes!.Moves.Count);
        Assert.Equal(-0.30, axes.Moves[0], 10);
        Assert.Equal(0.30, axes.Moves[^1], 10);
        Assert.Equal([0, 7, 14, 30], axes.DayOffsets);
        Assert.Equal([-10, 0, 10], axes.VolatilityShiftPoints);
    }

    [Fact]
    public void Axes_RequestedPointsJoinTheGrid_AndRequestedDaysReplaceTheDefaultDays()
    {
        Assert.Equal(ScenarioAxesRejection.None, ScenarioAxes.TryCreate(30, [0.12], [20], [5], out var axes));
        Assert.Contains(0.12, axes!.Moves);
        Assert.Equal(14, axes.Moves.Count);
        Assert.Equal([0, 20, 30], axes.DayOffsets);
        Assert.Equal([-10, 0, 5, 10], axes.VolatilityShiftPoints);

        Assert.Equal(ScenarioAxesRejection.None, ScenarioAxes.TryCreate(30, null, [45], null, out axes));
        Assert.Equal([0, 30], axes!.DayOffsets);
        Assert.Equal(ScenarioAxesRejection.None, ScenarioAxes.TryCreate(5, null, null, null, out axes));
        Assert.Equal([0, 5], axes!.DayOffsets);
        Assert.Equal(ScenarioAxesRejection.None, ScenarioAxes.TryCreate(0, null, null, null, out axes));
        Assert.Equal([0], axes!.DayOffsets);
    }

    [Theory]
    [InlineData(new[] { 0.6 }, null, null, ScenarioAxesRejection.MoveOutOfRange)]
    [InlineData(new[] { 0.01, 0.02, 0.03, 0.04, 0.06, 0.07, 0.08, 0.09, 0.11 }, null, null, ScenarioAxesRejection.TooManyMoves)]
    [InlineData(null, new[] { -1 }, null, ScenarioAxesRejection.NegativeDays)]
    [InlineData(null, new[] { 1, 2, 3, 4 }, null, ScenarioAxesRejection.TooManyDates)]
    [InlineData(null, null, new[] { 60.0 }, ScenarioAxesRejection.ShiftOutOfRange)]
    [InlineData(null, null, new[] { 5.0, 15.0, 20.0 }, ScenarioAxesRejection.TooManyShifts)]
    public void Axes_BeyondTheCaps_AreRefused(double[]? moves, int[]? days, double[]? shifts, ScenarioAxesRejection expected)
    {
        Assert.Equal(expected, ScenarioAxes.TryCreate(30, moves, days, shifts, out var axes));
        Assert.Null(axes);
    }

    [Fact]
    public void Expiry_LongCall_MatchesTheHandComputedPayoffAfterFees()
    {
        var result = Run(OptionStance.Long);
        // +10%: exercised, (100 − 0.5) − 50 − 0.05 = 49.45 per share × 2,000 shares.
        Assert.Equal(98_900, Node(result, 0.10, 30).ProfitLoss, 6);
        Assert.True(Node(result, 0.10, 30).Exercised);
        // 0%: not worth exercising (0 − 0.5 < 0): the premium and its fee are lost.
        Assert.Equal(-100_100, Node(result, 0, 30).ProfitLoss, 6);
        Assert.False(Node(result, 0, 30).Exercised);
    }

    [Fact]
    public void Expiry_ShortCall_CoveredCall_LongPut_ShortPut_MatchTheHandComputedFigures()
    {
        // Writer of the call delivers the share: −100 − 0.5 (exercise) − 5 (transfer tax) + 50 − 0.05.
        Assert.Equal(-111_100, Node(Run(OptionStance.Short), 0.10, 30).ProfitLoss, 6);
        // Covered call: the share leg +100 offsets the written call: 49.95 − 105.5 + 100 = 44.45 per share.
        Assert.Equal(88_900, Node(Run(OptionStance.Covered), 0.10, 30).ProfitLoss, 6);
        Assert.Equal(-100_100, Node(Run(OptionStance.Covered), -0.10, 30).ProfitLoss, 6);
        // Put holder delivers the share: 100 − 0.5 − 5 − 50 − 0.05.
        Assert.Equal(88_900, Node(Run(OptionStance.Long, OptionRight.Put), -0.10, 30).ProfitLoss, 6);
        // Put writer receives the share: −100 − 0.5 + 50 − 0.05.
        Assert.Equal(-101_100, Node(Run(OptionStance.Short, OptionRight.Put), -0.10, 30).ProfitLoss, 6);
    }

    [Fact]
    public void BreakEvens_MatchFeature170ForTheHolder_AndTheClosedFormsForTheWriter()
    {
        Assert.Equal(ContractAnalyticsCalculator.BreakEven(OptionRight.Call, 1000, 50, Costs), Assert.Single(Run(OptionStance.Long).BreakEvens), 6);
        Assert.Equal(1050.55, Assert.Single(Run(OptionStance.Long).BreakEvens), 6);
        Assert.Equal(944.45, Assert.Single(Run(OptionStance.Long, OptionRight.Put).BreakEvens), 6);
        // Call writer: 49.95 − (S − 1,000) − 0.5 − 5 = 0 → S = 1,044.45.
        Assert.Equal(1044.45, Assert.Single(Run(OptionStance.Short).BreakEvens), 6);
        Assert.Equal(950.55, Assert.Single(Run(OptionStance.Short, OptionRight.Put).BreakEvens), 6);
        Assert.Equal(950.05, Assert.Single(Run(OptionStance.Covered).BreakEvens), 6);
    }

    [Fact]
    public void BeforeExpiry_IsAFullRevaluation_AndLongPlusShortCostsOnlyTheFees()
    {
        var longResult = Run(OptionStance.Long);
        var shortResult = Run(OptionStance.Short);
        var value = BlackScholesMerton.Price(OptionRight.Call, PricingInputs.Create(1100, 1000, 16 / 365.0, 0.50, Math.Log(1 + Rate)));
        var node = Node(longResult, 0.10, 14, 10);
        Assert.Equal(value, node.OptionValue, 9);
        Assert.Equal(((value - 50) - 0.05 - 0.001 * value) * 2000, node.ProfitLoss, 6);
        Assert.False(node.Exercised);

        foreach (var longNode in longResult.Nodes.Where(item => item.DayOffset < 30))
        {
            var shortNode = Node(shortResult, longNode.Move, longNode.DayOffset, longNode.VolatilityShiftPoints);
            Assert.Equal(-2 * 0.001 * (50 + longNode.OptionValue) * 2000, longNode.ProfitLoss + shortNode.ProfitLoss, 6);
        }
    }

    [Fact]
    public void CoveredCall_IsTheShareLegPlusTheShortCall_AtEveryNode()
    {
        var covered = Run(OptionStance.Covered);
        var shortCall = Run(OptionStance.Short);

        foreach (var node in covered.Nodes)
        {
            var written = Node(shortCall, node.Move, node.DayOffset, node.VolatilityShiftPoints);
            // The share leg has no fees (OQ-214): (S − S0) × contract size × contracts.
            Assert.Equal(written.ProfitLoss + (node.UnderlyingPrice - 1000) * 2000, node.ProfitLoss, 6);
        }
    }

    [Fact]
    public void ExpiryColumn_IgnoresTheVolatilityShift_AndTheShiftedVolatilityIsFlooredAtOnePercent()
    {
        var result = Run(OptionStance.Long, volatility: 0.05);
        Assert.Equal(Node(result, 0.10, 30, -10).ProfitLoss, Node(result, 0.10, 30, 10).ProfitLoss, 9);
        var floored = BlackScholesMerton.Price(OptionRight.Call, PricingInputs.Create(1000, 1000, 30 / 365.0, 0.01, Math.Log(1 + Rate)));
        Assert.Equal(floored, Node(result, 0, 0, -10).OptionValue, 9);
    }

    [Fact]
    public void Extremes_WithoutABand_AreTheCurrentVolatilitysMinimumAndMaximum()
    {
        var result = Run(OptionStance.Long);
        var current = result.Nodes.Where(node => node.VolatilityShiftPoints == 0).ToArray();
        Assert.Equal(current.Min(node => node.ProfitLoss), result.Minimum.ProfitLoss);
        Assert.Equal(current.Max(node => node.ProfitLoss), result.Maximum.ProfitLoss);
        Assert.All(result.Extremes, item => Assert.Equal(
            result.Nodes.Where(node => node.VolatilityShiftPoints == item.VolatilityShiftPoints).Max(node => node.ProfitLoss),
            item.Maximum.ProfitLoss));
        Assert.Equal(13 * 4 * 3, result.Nodes.Count);
    }

    [Theory]
    [InlineData(0.30, 5)]
    [InlineData(-0.30, 6)]
    [InlineData(0.10, 1)]
    [InlineData(0.05, 0)]
    [InlineData(0.0, 0)]
    public void DaysToReach_AreTheSessionsAfterTodayFromTodaysLimits(double move, int expected)
    {
        // U = 1,050 and L = 950 → b = 100 ÷ 2,000 = 5%. +30% = 1,300 ≤ 1,050 × 1.05⁵ (1,340) but > 1,050 × 1.05⁴ (1,276);
        // −30% = 700 ≥ 950 × 0.95⁶ (698) but < 950 × 0.95⁵ (735); +5% = 1,050 is today's upper limit (change 171 D2).
        var result = Run(OptionStance.Long, moves: [move], band: new DailyPriceBand(950m, 1050m));
        Assert.Equal(0.05, result.BandWidth!.Value, 12);
        Assert.Equal(expected, result.DaysToReach.Single(item => Math.Abs(item.Move - move) < 1e-9).TradingDays);
    }

    [Fact]
    public void DaysToReach_IsOmittedWithoutABand()
    {
        var result = Run(OptionStance.Long);
        Assert.Null(result.BandWidth);
        Assert.Empty(result.DaysToReach);
    }

    [Fact]
    public void SameInputs_GiveTheSameGrid_AndTheLargestGridTakesUnderFiftyMilliseconds()
    {
        var moves = new[] { 0.01, 0.02, 0.03, 0.04, 0.06, 0.07, 0.08, 0.09 };
        Run(OptionStance.Long, moves: moves, days: [3, 9, 21], shifts: [5, 20]);
        var watch = Stopwatch.StartNew();
        var first = Run(OptionStance.Long, moves: moves, days: [3, 9, 21], shifts: [5, 20]);
        watch.Stop();
        var second = Run(OptionStance.Long, moves: moves, days: [3, 9, 21], shifts: [5, 20]);

        Assert.Equal(21 * 5 * 5, first.Nodes.Count);
        Assert.Equal(first.Nodes, second.Nodes);
        Assert.Equal(first.BreakEvens, second.BreakEvens);
        Assert.True(watch.ElapsedMilliseconds < 50, $"The grid took {watch.ElapsedMilliseconds} ms.");
    }

    [Fact]
    public void Position_RefusesInvalidInputs()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => OptionPosition.Create(OptionStance.Long, OptionRight.Call, 0, 50));
        Assert.Throws<ArgumentOutOfRangeException>(() => OptionPosition.Create(OptionStance.Long, OptionRight.Call, 100_001, 50));
        Assert.Throws<ArgumentOutOfRangeException>(() => OptionPosition.Create(OptionStance.Long, OptionRight.Call, 1, 0));
        Assert.Throws<ArgumentException>(() => OptionPosition.Create(OptionStance.Covered, OptionRight.Put, 1, 50, 1000));
        Assert.Throws<ArgumentOutOfRangeException>(() => OptionPosition.Create(OptionStance.Covered, OptionRight.Call, 1, 50));
    }
}
