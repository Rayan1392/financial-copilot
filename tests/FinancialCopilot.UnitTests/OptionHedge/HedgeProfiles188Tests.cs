using FinancialCopilot.Domain.Financial.Options;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Hedging;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.UnitTests.OptionHedge;

/// <summary>
/// Change 188 «hedge-profiles-and-explainability»: profiles (OQ-618), the very-high cost level (OQ-619), the longer-expiry
/// fact (OQ-620), exercise floor, time value and implied volatility. The اهرم chain is shaped like the advisor's 2026-12-16
/// case (39,500 units at 125,997 rial, طهرم۱۰۴۵ strike 140,000 at 22,899 rial, 35 days; a 63-day expiry about 43% a
/// year); only that contract's figures come from the answer, the other strikes are test data.
/// </summary>
public sealed class HedgeProfiles188Tests
{
    private static readonly OptionTradingCosts Fees = new(0.00103m, 0.0005m, 0m);
    private static readonly HedgeScale Scale = HedgeScale.For(Fees);
    private static readonly HedgeEffectivenessPolicy Policy = HedgeEffectivenessPolicy.Default;
    private static readonly HedgeRequest Ahrom = new(39_500, 125_997);
    private static readonly DateOnly Dey30 = new(2027, 1, 20);
    private static readonly DateOnly Bahman28 = new(2027, 2, 17);

    private static HedgePutQuote Put(string symbol, long strike, long ask, long contracts = 60) =>
        OptionHedge188GoldenTests.Put(symbol, strike, 1_000, (ask, contracts));

    private static HedgePlan Plan(HedgeRequest request, params (DateOnly Expiry, int Days, HedgePutQuote[] Puts)[] expiries) =>
        new ProtectivePutHedgeOptimizer(GoldenSolver.Create()).Optimize(
            request,
            Scale,
            expiries.Select(e => new HedgeExpiry(e.Expiry, e.Days, HedgeItemSet.Create(Scale, e.Puts))).ToList(),
            new SearchBudget(2_000_000, 200_000, TimeSpan.FromMinutes(5), TimeProvider.System));

    private static HedgePlan AhromPlan() => Plan(
        Ahrom,
        (Dey30, 35,
        [
            Put("طهرم۱۰۴۵", 140_000, 22_899),
            Put("طهرم۱۰۴۴", 130_000, 15_200),
            Put("طهرم۱۰۴۳", 126_000, 12_300),
            Put("طهرم۱۰۴۲", 120_000, 8_400),
            Put("طهرم۱۰۴۱", 110_000, 4_300)
        ]),
        (Bahman28, 63,
        [
            Put("طهرم۱۱۴۵", 140_000, 23_240),
            Put("طهرم۱۱۴۳", 126_000, 15_900),
            Put("طهرم۱۱۴۱", 110_000, 7_100)
        ]));

    [Fact]
    public void TheAhromCase_KeepsItsMainPlan_AndNamesTheLongerExpiry()
    {
        var result = HedgePresentation.Present(AhromPlan(), Fees, Policy);
        var dey = result.Expiries.Single(expiry => expiry.Expiry == Dey30);

        // AC-9 / OQ-617: the main plan rule is unchanged: 39 × طهرم۱۰۴۵ at the nearest expiry with ≥ 14 days.
        Assert.Equal(Dey30, result.DisplayExpiry);
        var main = Assert.Single(dey.MainPlan!.Legs);
        Assert.Equal(("طهرم۱۰۴۵", 39L), (main.ContractSymbol, main.Contracts));
        Assert.Equal(HedgeVerdict.Effective, dey.MainPlan.Assessment.Verdict);
        Assert.Equal(HedgeCostLevel.VeryHigh, dey.MainPlan.Assessment.CostLevel);

        // The answer's own figures: cash ≈ 89.4 M toman, cost if unchanged ≈ 7% (35 M toman), exercise floor above today, time value.
        Assert.Equal(894m, Math.Round(dey.MainPlan.Assessment.CashRial / 1_000_000m));
        Assert.Equal(0.07m, Math.Round(dey.MainPlan.Assessment.CostIfUnchangedRatio, 2));
        Assert.True(dey.MainPlan.Assessment.ExerciseFloorRial > Ahrom.CurrentPriceRial);
        Assert.Equal((22_899m - 14_003m) * 39_000, dey.MainPlan.Assessment.TimeValueRial);

        // OQ-620: 63 days ≥ 1.5 × 35 for at most 10% more cost if unchanged.
        var longer = Assert.IsType<HedgeLongerExpiry>(result.LongerExpiry);
        Assert.Equal(Bahman28, longer.Expiry);
        Assert.True(longer.Plan.Assessment.CostIfUnchangedRial <= dey.MainPlan.Assessment.CostIfUnchangedRial * 1.10m);
    }

    [Fact]
    public void Profiles_AreNonDominated_AndFollowTheirRules()
    {
        var result = HedgePresentation.Present(AhromPlan(), Fees, Policy);

        foreach (var expiry in result.Expiries.Where(expiry => expiry.Profiles is not null))
        {
            var profiles = expiry.Profiles!;
            var useful = expiry.Candidates.Where(c => c.Assessment.Verdict != HedgeVerdict.NotEffective).ToList();
            foreach (var profile in profiles.Distinct)
            {
                // AC-2: a candidate of this expiry, not «مؤثر نیست», and dominated by none.
                Assert.Contains(profile, expiry.Candidates);
                Assert.NotEqual(HedgeVerdict.NotEffective, profile.Assessment.Verdict);
                Assert.DoesNotContain(useful, other => !ReferenceEquals(other, profile) &&
                    other.Assessment.CostIfUnchangedRial <= profile.Assessment.CostIfUnchangedRial &&
                    other.Assessment.StressReduction >= profile.Assessment.StressReduction &&
                    (other.Assessment.CostIfUnchangedRial < profile.Assessment.CostIfUnchangedRial ||
                     other.Assessment.StressReduction > profile.Assessment.StressReduction));
            }

            // AC-3: the maximum is the largest stress reduction; balanced keeps ≥ 90% of it at the lowest such cost.
            var maximum = profiles.MaximumProtection.Assessment.StressReduction;
            Assert.Equal(useful.Max(c => c.Assessment.StressReduction), maximum);
            Assert.True(profiles.Balanced.Assessment.StressReduction >= maximum * Policy.BalancedProtectionShare);
            Assert.DoesNotContain(useful, c => c.Assessment.StressReduction >= maximum * Policy.BalancedProtectionShare &&
                                               c.Assessment.CostIfUnchangedRial < profiles.Balanced.Assessment.CostIfUnchangedRial);
            Assert.True(profiles.CostEfficient.Assessment.CostIfUnchangedRial <= profiles.Balanced.Assessment.CostIfUnchangedRial);
            Assert.True(profiles.Balanced.Assessment.CostIfUnchangedRial <= profiles.MaximumProtection.Assessment.CostIfUnchangedRial);
        }
    }

    [Fact]
    public void AnExpiryWithOneUsefulPlan_HasThreeIdenticalProfiles_ShownOnce()
    {
        // One contract fits the holding, so the engine has a single hedge.
        var plan = Plan(new HedgeRequest(1_000, 100_000), (Dey30, 35, [Put("P100", 100_000, 2_000, 10)]));

        var profiles = HedgePresentation.Present(plan, Fees, Policy).Expiries.Single().Profiles!;

        Assert.Same(profiles.MaximumProtection, profiles.Balanced);
        Assert.Same(profiles.Balanced, profiles.CostEfficient);
        Assert.Single(profiles.Distinct);
    }

    [Fact]
    public void NoProfiles_WhenNoPlanIsEffectiveOrLimited()
    {
        // A far strike: floor 60% of today and little effect in a 30% drop.
        var plan = Plan(new HedgeRequest(10_000, 100_000), (Dey30, 35, [Put("P60", 60_000, 50, 10)]));

        Assert.Null(HedgePresentation.Present(plan, Fees, Policy).Expiries.Single().Profiles);
    }

    [Fact]
    public void TheLongerExpiry_IsNotNamed_WhenItCostsMoreThanTheFactor()
    {
        var plan = Plan(
            Ahrom,
            (Dey30, 35, [Put("طهرم۱۰۴۵", 140_000, 22_899)]),
            (Bahman28, 63, [Put("طهرم۱۱۴۵", 140_000, 27_000)]));

        Assert.Null(HedgePresentation.Present(plan, Fees, Policy).LongerExpiry);
    }

    [Theory]
    [InlineData(0.25, false)]
    [InlineData(0.45, false)]
    [InlineData(0.61, true)]
    public void VeryHigh_StartsAboveSixtyPercentAYear_AndKeepsTheTier(double annualTarget, bool veryHigh)
    {
        // Out-of-the-money one-contract hedge whose cost if unchanged is the ask: annual = ask ÷ price × 365 ÷ days.
        var days = 73;
        var ask = (long)Math.Round(100_000 * annualTarget * days / 365 / 1.00103);
        var assessment = HedgeAssessor.Assess(new HedgeRequest(1_000, 100_000), Fees, Dey30, days,
            [new HedgeAssessedLeg("P99", 99_000, ask, 1_000, 1)], Policy);

        Assert.Equal(veryHigh, assessment.CostLevel == HedgeCostLevel.VeryHigh);
        if (assessment.Verdict == HedgeVerdict.Effective && assessment.CostLevel != HedgeCostLevel.Reasonable)
        {
            Assert.Equal(1, HedgePresentation.TierOf(assessment));
        }
    }

    [Fact]
    public void ImpliedVolatility_RoundTripsTheModelPrice_AndIsNullWithoutASolution()
    {
        const double spot = 125_997, strike = 130_000, sigma = 0.8;
        var market = new HedgeMarketReference(0.40m, 0.30m);
        var years = PricingConventions.YearsFromCalendarDays(35);
        var rate = PricingConventions.ContinuousRateFromAnnualEffective(0.30);
        PricingInputs.TryCreate(spot, strike, years, sigma, rate, 0, out var inputs);
        var ask = (long)Math.Round(BlackScholesMerton.Price(OptionRight.Put, inputs!));

        var implied = HedgeAssessor.ImpliedVolatility((decimal)spot, 35, [new HedgeAssessedLeg("P", (long)strike, ask, 1_000, 3)], market);
        Assert.NotNull(implied);
        Assert.InRange((double)implied!.Value, sigma - 0.005, sigma + 0.005);

        // An ask below the European lower bound has no implied volatility.
        Assert.Null(HedgeAssessor.ImpliedVolatility((decimal)spot, 35, [new HedgeAssessedLeg("P", 140_000, 5_000, 1_000, 3)], market));
    }

    [Fact]
    public void TimeValue_IsNeverNegative_ForAPutBelowItsIntrinsicValue()
    {
        Assert.Equal(0m, HedgeAssessor.TimeValue(125_997m, [new HedgeAssessedLeg("P", 140_000, 13_000, 1_000, 2)]));
        Assert.Equal(2_000m * 1_000 * 2, HedgeAssessor.TimeValue(100_000m, [new HedgeAssessedLeg("P", 95_000, 2_000, 1_000, 2)]));
    }
}
