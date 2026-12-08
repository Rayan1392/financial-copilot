using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Hedging;

namespace FinancialCopilot.UnitTests.OptionHedge;

/// <summary>
/// Change 188 «hedge-answer-clarity» (BUG-130), Domain: the cash-versus-loss breakdown (D4) and the reason of the default
/// expiry (D1). The figures are test data shaped like the owner's اهرم answer (10,000 units, in-the-money puts, a near
/// expiry under 14 days and a later one); nothing in the code depends on them.
/// </summary>
public sealed class HedgeAnswerClarity188Tests
{
    private static readonly OptionTradingCosts Fees = new(0.00103m, 0.0005m, 0.005m);
    private static readonly HedgeRequest Holding = new(10_000, 111_000);
    private static readonly HedgeScale Scale = HedgeScale.For(Fees);
    private static readonly HedgeEffectivenessPolicy Policy = HedgeEffectivenessPolicy.Default;

    private static HedgeAssessedLeg Leg(long strike, long ask, long contracts) => new($"P{strike}", strike, ask, 1_000, contracts);

    [Theory]
    [InlineData(128_000, 22_800, 10)]
    [InlineData(112_000, 1_900, 10)]
    [InlineData(100_000, 600, 10)]
    [InlineData(111_200, 1_000, 3)]
    public void CashMinusNetExercise_IsTheLossIfUnchanged(long strike, long ask, long contracts)
    {
        var assessment = HedgeAssessor.Assess(Holding, Fees, new DateOnly(2027, 1, 19), 43, [Leg(strike, ask, contracts)], Policy);
        var breakdown = assessment.IfUnchanged;

        Assert.Equal(assessment.CashRial, breakdown.CashRial);
        Assert.Equal(assessment.CostIfUnchangedRial, breakdown.CostIfUnchangedRial);
        Assert.Equal(ask * contracts * 1_000m, breakdown.PremiumRial);
        Assert.True(breakdown.ExerciseValueRial >= 0 && breakdown.ExerciseCostsRial >= 0);
    }

    [Fact]
    public void InTheMoneyPuts_ExplainWhyCashTodayIsAboveTheLossIfUnchanged()
    {
        var breakdown = HedgeAssessor.Assess(Holding, Fees, new DateOnly(2027, 1, 19), 43, [Leg(128_000, 22_800, 10)], Policy).IfUnchanged;

        Assert.Equal(170_000_000m, breakdown.ExerciseValueRial); // (128,000 − 111,000) × 10,000
        Assert.Equal(0.0055m * 128_000 * 10_000, breakdown.ExerciseCostsRial);
        Assert.True(breakdown.CashRial > breakdown.CostIfUnchangedRial);
    }

    [Fact]
    public void OutOfTheMoneyPuts_AreNotExercisedAtTodaysPrice()
    {
        var breakdown = HedgeAssessor.Assess(Holding, Fees, new DateOnly(2027, 1, 19), 43, [Leg(100_000, 600, 10)], Policy).IfUnchanged;

        Assert.Equal(0m, breakdown.ExerciseValueRial);
        Assert.Equal(0m, breakdown.ExerciseCostsRial);
        Assert.Equal(breakdown.CashRial, breakdown.CostIfUnchangedRial);
    }

    [Fact]
    public void DefaultExpiry_HasItsReason_WhenANearerExpiryIsUnderTheMinimumDays()
    {
        var near = new DateOnly(2026, 12, 16);
        var later = new DateOnly(2027, 1, 20);
        var plan = Plan((near, 8, [Put(112_000, 1_200)]), (later, 43, [Put(116_000, 7_000), Put(112_000, 3_500)]));

        var result = HedgePresentation.Present(plan, Fees, Policy);

        Assert.Equal(later, result.DisplayExpiry);
        Assert.NotNull(result.Expiries[0].MainPlan);
        Assert.True(result.DisplayReason is HedgeDisplayReason.NearestEffectiveWithMinimumDays or HedgeDisplayReason.NearestLimitedWithMinimumDays);
        Assert.Equal(
            result.Expiries[1].Verdict == HedgeVerdict.Effective
                ? HedgeDisplayReason.NearestEffectiveWithMinimumDays
                : HedgeDisplayReason.NearestLimitedWithMinimumDays,
            result.DisplayReason);
    }

    [Fact]
    public void DisplayReason_WithoutAnyLongExpiry_IsTheNearestOne_AndNoneWithoutADefault()
    {
        var plan = Plan((new DateOnly(2026, 12, 16), 8, [Put(112_000, 1_200)]));
        var result = HedgePresentation.Present(plan, Fees, Policy);
        Assert.Equal(new DateOnly(2026, 12, 16), result.DisplayExpiry);
        Assert.True(result.DisplayReason is HedgeDisplayReason.NearestEffective or HedgeDisplayReason.NearestLimited);

        Assert.Equal(HedgeDisplayReason.None, HedgePresentation.DisplayReasonOf(result.Expiries, null));
    }

    [Theory]
    [InlineData(0.6, "کاهش زیان ۶۰٪")]
    [InlineData(-0.33, "افزایش زیان ۳۳٪")]
    [InlineData(0, "بدون تغییر زیان")]
    public void TheDropTable_SaysALossIncrease_NeverAnUnsignedPercent(double reduction, string expected)
    {
        Assert.Equal(expected, OptionHedgeTextComposer.ReductionText((decimal)reduction));
    }

    [Fact]
    public void FundUnderlyings_SayFundUnits_SharesSayShares()
    {
        Assert.Equal("پوشش ریسک {0} واحد صندوق {1} با اختیار فروش", OptionHedgeTextComposer.Units(OptionHedgeWording.Title, OptionUnderlyingClass.FundUnit));
        Assert.Equal("پوشش ریسک {0} سهم {1} با اختیار فروش", OptionHedgeTextComposer.Units(OptionHedgeWording.Title, OptionUnderlyingClass.Share));
        Assert.Contains("واحدهای صندوق تحت پوشش", OptionHedgeTextComposer.Units(OptionHedgeWording.Floor, OptionUnderlyingClass.FundUnit));
        Assert.All(OptionHedgeWording.All, text => Assert.DoesNotContain("[U", OptionHedgeTextComposer.Units(text, OptionUnderlyingClass.FundUnit)));
    }

    private static HedgePlan Plan(params (DateOnly Expiry, int Days, HedgePutQuote[] Puts)[] expiries) =>
        new ProtectivePutHedgeOptimizer(GoldenSolver.Create()).Optimize(
            Holding,
            Scale,
            expiries.Select(e => new HedgeExpiry(e.Expiry, e.Days, HedgeItemSet.Create(Scale, e.Puts))).ToList(),
            new SearchBudget(2_000_000, 200_000, TimeSpan.FromMinutes(5), TimeProvider.System));

    private static HedgePutQuote Put(long strike, long ask, long contracts = 10) =>
        OptionHedge188GoldenTests.Put($"P{strike}", strike, 1_000, (ask, contracts));
}
