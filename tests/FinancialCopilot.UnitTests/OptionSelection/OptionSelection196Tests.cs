using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;
using FinancialCopilot.Domain.Financial.Options.Selection;

namespace FinancialCopilot.UnitTests.OptionSelection;

/// <summary>
/// Feature 196 task 5.7: the selection engine. Formula expectations are computed by hand in the comments (C3), never
/// with the code under test.
/// </summary>
public sealed class OptionSelection196Tests
{
    // f_t = 0.1% of premium, f_e = 0.05% of strike, τ = 0.5% of the delivered share's value.
    private static readonly OptionTradingCosts Costs = new(0.001m, 0.0005m, 0.005m);
    private static readonly DateOnly Today = new(2026, 12, 8);

    // ── 5.1 formulas per side (C3) ─────────────────────────────────────────────────────────────

    [Fact]
    public void BreakEven_Call_IsStrikeWithExerciseFee_PlusPremiumWithTradeFee() =>
        // 1000 × 1.0005 + 50 × 1.001 = 1000.5 + 50.05
        Assert.Equal(1050.55m, SelectionFormulas.BreakEven(OptionRight.Call, 1000m, 50m, Costs));

    [Fact]
    public void BreakEven_Put_IsStrikeLessExerciseFeeAndTransferTax_LessPremiumWithTradeFee() =>
        // 1000 × (1 − 0.0005 − 0.005) − 50 × 1.001 = 994.5 − 50.05
        Assert.Equal(944.45m, SelectionFormulas.BreakEven(OptionRight.Put, 1000m, 50m, Costs));

    [Fact]
    public void EffectiveCost_Call_IsTimeValuePlusTradeFee_OverSpot() =>
        // S 1020, K 1000: intrinsic 20, time value 30, fee 0.05 → 30.05 / 1020
        Assert.Equal(30.05m / 1020m, SelectionFormulas.EffectiveCost(OptionRight.Call, 1020m, 1000m, 50m, Costs));

    [Fact]
    public void EffectiveCost_Put_UsesThePutIntrinsicValue() =>
        // S 980, K 1000: intrinsic 20, time value 30, fee 0.05 → 30.05 / 980
        Assert.Equal(30.05m / 980m, SelectionFormulas.EffectiveCost(OptionRight.Put, 980m, 1000m, 50m, Costs));

    [Fact]
    public void ExerciseCash_Call_IsExerciseValuePlusExerciseFee_PutNeedsNoCash()
    {
        // 3 contracts × 1000 shares × 1000 × 1.0005
        Assert.Equal(3_001_500m, SelectionFormulas.ExerciseCash(OptionRight.Call, 1000m, 1000, 3, Costs));
        Assert.Equal(0m, SelectionFormulas.ExerciseCash(OptionRight.Put, 1000m, 1000, 3, Costs));
    }

    [Theory]
    // Call exercised: 1100 − 1000 − 0.5 − 50.05 = 49.45
    [InlineData(OptionRight.Call, 1100, 49.45)]
    // Call: 1000.3 − 1000 − 0.5 < 0, lapses: −50.05
    [InlineData(OptionRight.Call, 1000.3, -50.05)]
    // Put exercised: 1000 − 900 − 0.5 − 5 − 50.05 = 44.45
    [InlineData(OptionRight.Put, 900, 44.45)]
    // Put: 1000 − 996 − 5.5 < 0, lapses
    [InlineData(OptionRight.Put, 996, -50.05)]
    public void ExpiryProfitLoss_ExercisesOnlyWhenThePayoffBeatsTheCosts(OptionRight right, double price, double expected) =>
        Assert.Equal((decimal)expected, SelectionFormulas.ExpiryProfitLoss(right, 1000m, 50m, (decimal)price, Costs));

    // ── 5.5 budget fill (C8) ───────────────────────────────────────────────────────────────────

    private static readonly BookLevel[] TwoLevels = [new(52m, 5), new(50m, 2)];

    [Fact]
    public void Fill_Trade_WalksTheBookCheapestFirst_AndNamesTheAllocation()
    {
        // 2 × 50.05 × 1000 = 100,100; then 52.052 × 1000 = 52,052 fits once in 99,900 → 3 contracts, 152,152.
        var fill = BudgetFill.Fill(OptionRight.Call, 1000m, 1000, TwoLevels, Costs, SelectionGoal.TradeProfit, new(null, 200_000m, null));
        Assert.Equal(3, fill.Contracts);
        Assert.Equal(152_152m, fill.PremiumCost);
        Assert.Equal(47_848m, fill.Remaining);
        Assert.Equal(FillStop.Allocation, fill.Stop);
    }

    [Fact]
    public void Fill_Trade_MaxLossBindsWhenLower()
    {
        // min(200,000, 120,000): 100,100 for 2, 19,900 left < 52,052 → 2 contracts.
        var fill = BudgetFill.Fill(OptionRight.Call, 1000m, 1000, TwoLevels, Costs, SelectionGoal.TradeProfit, new(null, 200_000m, 120_000m));
        Assert.Equal(2, fill.Contracts);
        Assert.Equal(FillStop.MaxLoss, fill.Stop);
    }

    [Fact]
    public void Fill_Trade_BookDepthStops()
    {
        var fill = BudgetFill.Fill(OptionRight.Call, 1000m, 1000, TwoLevels, Costs, SelectionGoal.TradeProfit, new(null, 10_000_000m, null));
        Assert.Equal(7, fill.Contracts);
        Assert.Equal(FillStop.BookDepth, fill.Stop);
    }

    [Fact]
    public void Fill_AcquireCall_CountsExerciseCashInsideTheAllocation()
    {
        // Per contract at 50: 50,050 + 1,000,500 = 1,050,550 → 2 (2,101,100). Left 1,098,900; at 52: 52,052 + 1,000,500
        // = 1,052,552 → 1. Total premium 152,152, exercise 3,001,500.
        var fill = BudgetFill.Fill(OptionRight.Call, 1000m, 1000, TwoLevels, Costs, SelectionGoal.AcquireUnderlying, new(null, 3_200_000m, null));
        Assert.Equal(3, fill.Contracts);
        Assert.Equal(152_152m, fill.PremiumCost);
        Assert.Equal(3_001_500m, fill.ExerciseCash);
        Assert.True(fill.PremiumCost + fill.ExerciseCash <= 3_200_000m);
    }

    [Fact]
    public void Fill_AcquireCall_StopsAtTheSharesAsked_RoundedUpToWholeContracts()
    {
        // BUG-140: 1,500 shares need 2 contracts of 1,000; the allocation would allow 3.
        var fill = BudgetFill.Fill(OptionRight.Call, 1000m, 1000, TwoLevels, Costs, SelectionGoal.AcquireUnderlying, new(null, 3_200_000m, null),
            sharesToAcquire: 1_500);
        Assert.Equal(2, fill.Contracts);
        Assert.Equal(FillStop.SharesTarget, fill.Stop);
        Assert.Equal(2_001_000m, fill.ExerciseCash);

        // A budget that cannot buy the shares asked keeps its own stop.
        var short_ = BudgetFill.Fill(OptionRight.Call, 1000m, 1000, TwoLevels, Costs, SelectionGoal.AcquireUnderlying, new(null, 1_100_000m, null),
            sharesToAcquire: 5_000);
        Assert.Equal(1, short_.Contracts);
        Assert.Equal(FillStop.Allocation, short_.Stop);
    }

    [Fact]
    public void Fill_AcquireCall_MaxLossLimitsThePremiumOnly()
    {
        // Premium cap 60,000: one contract at 50 (50,050); the second would need 100,100.
        var fill = BudgetFill.Fill(OptionRight.Call, 1000m, 1000, TwoLevels, Costs, SelectionGoal.AcquireUnderlying, new(null, 10_000_000m, 60_000m));
        Assert.Equal(1, fill.Contracts);
        Assert.Equal(FillStop.MaxLoss, fill.Stop);
    }

    [Fact]
    public void Fill_AcquirePut_IsLimitedByTheSharesHeld()
    {
        var fill = BudgetFill.Fill(OptionRight.Put, 1000m, 1000, TwoLevels, Costs, SelectionGoal.AcquireUnderlying, new(null, 10_000_000m, null), sharesHeld: 2_500);
        Assert.Equal(2, fill.Contracts);
        Assert.Equal(FillStop.HoldingShares, fill.Stop);
    }

    [Fact]
    public void Fill_PositionLimitStops()
    {
        var fill = BudgetFill.Fill(OptionRight.Call, 1000m, 1000, TwoLevels, Costs, SelectionGoal.TradeProfit, new(null, 10_000_000m, null), positionLimit: 4);
        Assert.Equal(4, fill.Contracts);
        Assert.Equal(FillStop.PositionLimit, fill.Stop);
    }

    [Fact]
    public void Fill_Property_EveryLimitHolds_NeverAboveDepth_MonotonicInAllocation()
    {
        var random = new Random(196);
        for (var run = 0; run < 2_000; run++)
        {
            var levels = Enumerable.Range(0, random.Next(1, 6))
                .Select(_ => new BookLevel(random.Next(1, 400) * 10m, random.Next(1, 50))).ToArray();
            var size = random.Next(1, 5) * 500;
            var strike = random.Next(5, 300) * 10m;
            var goal = random.Next(2) == 0 ? SelectionGoal.TradeProfit : SelectionGoal.AcquireUnderlying;
            decimal? capital = random.Next(3) == 0 ? null : random.Next(1, 5_000) * 100_000m;
            decimal? allocation = random.Next(4) == 0 && capital is not null ? null : random.Next(1, 3_000) * 100_000m;
            decimal? maxLoss = random.Next(2) == 0 ? null : random.Next(1, 1_000) * 100_000m;
            var limits = new SpendingLimits(capital, allocation, maxLoss);
            var fill = BudgetFill.Fill(OptionRight.Call, strike, size, levels, Costs, goal, limits);

            var cashLimit = new[] { capital, allocation, goal == SelectionGoal.TradeProfit ? maxLoss : null }.Where(x => x is not null).Min()!.Value;
            Assert.True(fill.PremiumCost + fill.ExerciseCash <= cashLimit);
            if (goal == SelectionGoal.AcquireUnderlying && maxLoss is { } loss) Assert.True(fill.PremiumCost <= loss);
            Assert.True(fill.Contracts <= levels.Sum(level => level.Contracts));
            Assert.True(fill.Contracts >= 0);

            var more = BudgetFill.Fill(OptionRight.Call, strike, size, levels, Costs, goal,
                limits with { Allocation = (allocation ?? capital!.Value) * 2, Capital = capital is null ? null : capital * 2 });
            Assert.True(more.Contracts >= fill.Contracts);
            Assert.Equal(fill, BudgetFill.Fill(OptionRight.Call, strike, size, levels, Costs, goal, limits));
        }
    }

    // ── 5.4 settlement terms (G6) ──────────────────────────────────────────────────────────────

    [Fact]
    public void Settlement_WithoutAnOwnerConfirmedVersion_NothingIsVerified()
    {
        var check = SettlementTerms.None.CheckForAcquisition(Today, needsTransferTax: false);
        Assert.False(check.IsVerified);
        Assert.Contains(SettlementTerm.ExerciseFeeRate, check.Unverified);

        var unconfirmed = new SettlementTerms([Version(confirmed: false)]);
        Assert.False(unconfirmed.CheckForAcquisition(Today, false).IsVerified);
    }

    [Fact]
    public void Settlement_ConfirmedVersionInForce_IsVerified_ExpiredIsNot()
    {
        var terms = new SettlementTerms([Version(confirmed: true) with { EffectiveTo = new DateOnly(2026, 12, 31) }]);
        Assert.True(terms.CheckForAcquisition(Today, true).IsVerified);
        Assert.False(terms.CheckForAcquisition(new DateOnly(2027, 1, 2), true).IsVerified);
    }

    [Fact]
    public void Settlement_OverlappingVersions_AreRejected() =>
        Assert.Throws<ArgumentException>(() => new SettlementTerms([Version(true), Version(true) with { Version = "b" }]));

    private static SettlementTermsVersion Version(bool confirmed) =>
        new("a", new DateOnly(2026, 1, 1), null, 0.0005m, 0.005m, true, "SEO instruction 1397/02/26", confirmed);

    // ── 5.6 engine ─────────────────────────────────────────────────────────────────────────────

    private static readonly DateOnly Expiry = new(2027, 1, 20);

    private static SelectionMarket Market(double? hv = 0.40) =>
        new("اهرم", 1000m, Today, 0.30m, hv, Costs, UnderlyingIsFundUnit: true);

    /// <summary>A call chain 800…1400 priced at 45% volatility; two ask levels of 10 contracts.</summary>
    private static List<SelectionContract> Chain(OptionRight right = OptionRight.Call, DateOnly? expiry = null)
    {
        var date = expiry ?? Expiry;
        var years = (date.DayNumber - Today.DayNumber) / 365.0;
        return Enumerable.Range(8, 7).Select(step =>
        {
            var strike = step * 100m;
            var price = Math.Max(1m, Math.Round((decimal)BlackScholesMerton.Price(right,
                PricingInputs.Create(1000, (double)strike, years, 0.45, Math.Log(1.3))), 0));
            return new SelectionContract(
                $"{(right == OptionRight.Call ? "ض" : "ط")}{strike:0}", new ListedOptionTerms(right, strike, 1000, date),
                [new BookLevel(price, 10), new BookLevel(price + 1, 10)], Math.Max(1m, price - 1), true,
                DateTimeOffset.UnixEpoch, price, 100, 1_000_000m, true);
        }).ToList();
    }

    private static ContractSelectionResult Run(List<SelectionContract> chain, SelectionRequest request, SettlementTerms? settlement = null) =>
        ContractSelector.Select(Market(), chain, request, settlement ?? SettlementTerms.None);

    private static SelectionRequest Trade(SpendingLimits? limits = null, decimal? move = null, bool goalStated = false, RiskLevel? appetite = null) =>
        new(OptionRight.Call, SelectionGoal.TradeProfit, goalStated, limits ?? SpendingLimits.None, move, null, appetite);

    [Fact]
    public void Engine_StatedMove_BeyondThreeSigma_IsComputedAndMarked()
    {
        var plain = Run(Chain(), Trade());
        Assert.All(plain.Expiries, expiry => { Assert.Null(expiry.StatedMoveInSigmas); Assert.False(expiry.StatedMoveUnusual); });

        var usual = Run(Chain(), Trade(move: 0.15m)).Expiries.Single();
        Assert.NotNull(usual.SigmaMove);
        Assert.Equal(Math.Round(0.15m / usual.SigmaMove!.Value, 2, MidpointRounding.AwayFromZero), usual.StatedMoveInSigmas);
        Assert.False(usual.StatedMoveUnusual);

        var far = Run(Chain(), Trade(move: 1.00m));
        Assert.True(far.Expiries.Single().StatedMoveUnusual);
        Assert.Contains(far.Candidates, candidate => candidate.UserScenario is not null);

        var fall = Run(Chain(), Trade(move: -0.90m)).Expiries.Single();
        Assert.True(fall.StatedMoveUnusual);
        Assert.True(fall.StatedMoveInSigmas < 0);
    }

    [Fact]
    public void Engine_UnusualMove_ThresholdComesFromThePolicy_AndNeedsHistoricalVolatility()
    {
        var loose = ContractSelector.Select(Market(), Chain(), Trade(move: 1.00m), SettlementTerms.None,
            SelectionPolicy.Default with { UnusualMoveSigmas = 10m });
        Assert.False(loose.Expiries.Single().StatedMoveUnusual);

        var noHv = ContractSelector.Select(Market(hv: null), Chain(), Trade(move: 1.00m), SettlementTerms.None);
        Assert.Null(noHv.Expiries.Single().StatedMoveInSigmas);
        Assert.False(noHv.Expiries.Single().StatedMoveUnusual);

        Assert.Throws<ArgumentException>(() => (SelectionPolicy.Default with { UnusualMoveSigmas = 0m }).Validated());
    }

    [Fact]
    public void Engine_AnalyzesEveryContract_WithoutABudget_AndNoSizing()
    {
        var result = Run(Chain(), Trade());
        Assert.Equal(7, result.Candidates.Count);
        Assert.All(result.Candidates, candidate => Assert.Null(candidate.Sizing));
        Assert.All(result.Candidates, candidate => Assert.NotNull(candidate.CostOfOneContract));
    }

    [Fact]
    public void Engine_CapitalOnly_GivesHypotheticalRows_NeverSizing()
    {
        var result = Run(Chain(), Trade(new SpendingLimits(10_000_000_000m, null, null)));
        var candidate = result.Candidates.First(c => c.Executable);
        Assert.Null(candidate.Sizing);
        Assert.Equal([0.10m, 0.25m, 0.50m, 1.00m], candidate.Hypothetical.Select(row => row.Share));
    }

    [Fact]
    public void Engine_Allocation_SizesEveryExecutableContract()
    {
        var result = Run(Chain(), Trade(new SpendingLimits(null, 50_000_000m, null)));
        Assert.All(result.Candidates.Where(c => c.Executable), candidate => Assert.NotNull(candidate.Sizing));
    }

    [Fact]
    public void Engine_WithoutAMove_NoScenarioLeader()
    {
        var result = Run(Chain(), Trade());
        Assert.DoesNotContain(result.Leaders, leader => leader.Objective == SelectionObjective.BestScenarioReturn);
        Assert.Contains(result.Leaders, leader => leader.Objective == SelectionObjective.NearestBreakEven);
    }

    [Fact]
    public void Engine_WithAMove_NamesAScenarioLeader()
    {
        var result = Run(Chain(), Trade(move: 0.15m));
        Assert.Contains(result.Leaders, leader => leader.Objective == SelectionObjective.BestScenarioReturn);
    }

    [Fact]
    public void Engine_FarOutOfTheMoney_IsAggressive_AndLeadsNothingWithoutAScenario()
    {
        var result = Run(Chain(), Trade());
        var far = result.Candidates.Where(c => c.FarOutOfTheMoney).ToArray();
        Assert.NotEmpty(far);
        Assert.All(far, candidate => Assert.Equal(RiskGroup.Aggressive, candidate.Group));
        Assert.DoesNotContain(result.Leaders, leader => far.Any(c => c.Symbol == leader.Symbol));
    }

    [Fact]
    public void Engine_NearExpiryChain_StillSplitsIntoThreeGroups_WithVeryHighTimeRisk()
    {
        var result = Run(Chain(expiry: new DateOnly(2026, 12, 13)), Trade());
        Assert.Equal(RiskLevel.VeryHigh, Assert.Single(result.Expiries).TimeRisk);
        Assert.Contains(result.Candidates, c => c.Group == RiskGroup.Conservative);
        Assert.Contains(result.Candidates, c => c.Group == RiskGroup.Aggressive);
    }

    [Fact]
    public void Engine_StaleBook_IsShownLabeled_NotExecutable_NotALeader()
    {
        var chain = Chain();
        chain[3] = chain[3] with { BookCurrent = false };
        var result = Run(chain, Trade());
        var stale = result.Candidates.Single(c => c.Symbol == chain[3].Symbol);
        Assert.Contains(ContractDataIssue.StaleBook, stale.Issues);
        Assert.False(stale.Executable);
        Assert.NotNull(stale.BreakEven); // from the last price, labeled by the issue
        Assert.DoesNotContain(result.Leaders, leader => leader.Symbol == stale.Symbol);
    }

    [Fact]
    public void Engine_NoAsk_KeepsTheContract_WithTheIssue()
    {
        var chain = Chain();
        chain[2] = chain[2] with { Asks = [] };
        var candidate = Run(chain, Trade()).Candidates.Single(c => c.Symbol == chain[2].Symbol);
        Assert.Contains(ContractDataIssue.NoAsk, candidate.Issues);
        Assert.Null(candidate.Ask);
        Assert.False(candidate.Executable);
    }

    [Fact]
    public void Engine_NoHistoricalVolatility_NoSigma_NoTheoretical_NothingInvented()
    {
        var result = ContractSelector.Select(Market(hv: null), Chain(), Trade(), SettlementTerms.None);
        Assert.All(result.Candidates, c =>
        {
            Assert.Null(c.BreakEvenSigma);
            Assert.Null(c.Theoretical);
            Assert.Contains(ContractDataIssue.NoHistoricalVolatility, c.Issues);
        });
    }

    [Fact]
    public void Engine_ExpiredAndUntradable_AreCountedOut()
    {
        var chain = Chain();
        chain.Add(chain[0] with { Symbol = "ضقدیم", Terms = chain[0].Terms with { ExpiryDate = new DateOnly(2026, 12, 1) } });
        chain.Add(chain[0] with { Symbol = "ضبسته", Tradable = false });
        var result = Run(chain, Trade());
        Assert.Equal(1, result.Excluded[ContractExclusion.Expired]);
        Assert.Equal(1, result.Excluded[ContractExclusion.NotTradable]);
    }

    [Fact]
    public void Engine_Acquisition_WithoutVerifiedTerms_IsNotExecutable_AndNotSized()
    {
        var request = new SelectionRequest(OptionRight.Call, SelectionGoal.AcquireUnderlying, true, new SpendingLimits(5_000_000_000m, null, null));
        var result = Run(Chain(), request);
        Assert.False(result.AcquisitionExecutable);
        Assert.All(result.Candidates, c => Assert.Null(c.Sizing));
        Assert.All(result.Candidates, c => Assert.Null(c.EffectiveSharePrice));
    }

    [Fact]
    public void Engine_Acquisition_WithVerifiedTerms_SizesAgainstCapital()
    {
        var request = new SelectionRequest(OptionRight.Call, SelectionGoal.AcquireUnderlying, true, new SpendingLimits(5_000_000_000m, null, null));
        var result = Run(Chain(), request, new SettlementTerms([Version(true)]));
        Assert.True(result.AcquisitionExecutable);
        Assert.All(result.Candidates.Where(c => c.Executable), c =>
        {
            Assert.NotNull(c.Sizing);
            Assert.True(c.Sizing!.PremiumCost + c.Sizing.ExerciseCash <= 5_000_000_000m);
        });
    }

    [Fact]
    public void PostExercise_HandComputed_KeptApartFromTheOptionMaxLoss()
    {
        // 3 contracts × 1000 shares at K 1000: premium 150,150 (50 × 1.001 × 3000), exercise cash 3,001,500 (3000 × 1000 × 1.0005).
        var fill = new BudgetFillResult(3, 150_150m, 50m, 3_001_500m, 0m, FillStop.Allocation);
        var risk = PostExerciseRisk.For(OptionRight.Call, 1000, fill, 1000m, [-0.20m, 0m], 1_150m)!;

        Assert.Equal(3_000, risk.Shares);
        Assert.Equal(3_151_650m, risk.CashInvested);
        Assert.Equal(1_050.55m, risk.EffectivePrice);
        Assert.Equal(3_151_650m, risk.MaximumLoss);
        Assert.Equal(-751_650m, risk.Grid[0].ValueChange);   // 3000 × 800 − 3,151,650
        Assert.Equal(-151_650m, risk.Grid[1].ValueChange);   // the premium and fees at an unchanged price
        Assert.Equal(298_350m, risk.UserScenario!.ValueChange);
        Assert.Equal(0.15m, risk.UserScenario.Move);
        Assert.NotEqual(fill.PremiumCost, risk.MaximumLoss);
    }

    [Fact]
    public void PostExercise_OnlyForACallFillWithContracts()
    {
        var fill = new BudgetFillResult(3, 150_150m, 50m, 3_001_500m, 0m, FillStop.Allocation);
        Assert.Null(PostExerciseRisk.For(OptionRight.Put, 1000, fill with { ExerciseCash = 0m }, 1000m, [0m], null));
        Assert.Null(PostExerciseRisk.For(OptionRight.Call, 1000, fill with { Contracts = 0, PremiumCost = 0m, ExerciseCash = 0m }, 1000m, [0m], null));
        Assert.Null(PostExerciseRisk.For(OptionRight.Call, 1000, fill, 1000m, [0m], null)!.UserScenario);
    }

    [Fact]
    public void Engine_Acquisition_WithVerifiedTerms_ShowsTheRiskAfterExercise_TradeHasNone()
    {
        var request = new SelectionRequest(OptionRight.Call, SelectionGoal.AcquireUnderlying, true,
            new SpendingLimits(5_000_000_000m, null, null), ExpectedMove: 0.10m);
        var result = Run(Chain(), request, new SettlementTerms([Version(true)]));
        var sized = result.Candidates.Where(c => c.Sizing is { Contracts: > 0 }).ToArray();
        Assert.NotEmpty(sized);
        Assert.All(sized, c =>
        {
            var after = Assert.IsType<PostExerciseRisk>(c.AfterExercise);
            Assert.Equal(c.Sizing!.Contracts * c.Terms.ContractSize, after.Shares);
            Assert.Equal(c.Sizing.PremiumCost + c.Sizing.ExerciseCash, after.CashInvested);
            Assert.NotNull(after.UserScenario);
            Assert.Equal(SelectionPolicy.Default.ScenarioGrid.Count, after.Grid.Count);
        });

        var trade = Run(Chain(), Trade(new SpendingLimits(null, 50_000_000m, null)));
        Assert.All(trade.Candidates, c => Assert.Null(c.AfterExercise));
    }

    [Fact]
    public void Fit_NeedsAStatedGoal_AndAQuantitativeCriterion()
    {
        Assert.Equal("goal_not_stated", Run(Chain(), Trade(new SpendingLimits(null, 50_000_000m, null))).Fit.NotShownReason);
        Assert.Equal("no_quantitative_criterion", Run(Chain(), Trade(goalStated: true)).Fit.NotShownReason);
        var fit = Run(Chain(), Trade(new SpendingLimits(null, 50_000_000m, null), move: 0.15m, goalStated: true)).Fit;
        Assert.NotNull(fit.Symbol);
        Assert.Equal(SelectionObjective.BestScenarioReturn, fit.Objective);
        Assert.Contains("within_money_limits", fit.Criteria);
    }

    [Fact]
    public void Fit_RespectsTheRiskAppetite()
    {
        var result = Run(Chain(), Trade(new SpendingLimits(null, 50_000_000m, null), goalStated: true, appetite: RiskLevel.Medium));
        if (result.Fit.Symbol is { } symbol)
            Assert.True(result.Candidates.Single(c => c.Symbol == symbol).Risk.Level <= RiskLevel.Medium);
        else
            Assert.Equal("no_contract_meets_the_criteria", result.Fit.NotShownReason);
    }

    [Fact]
    public void Engine_IsDeterministic_AndOrderIndependent()
    {
        var chain = Chain();
        var request = Trade(new SpendingLimits(null, 50_000_000m, null), move: 0.1m, goalStated: true);
        var first = Run(chain, request);
        var reversed = Run(Enumerable.Reverse(chain).ToList(), request);
        Assert.Equal(first.Leaders, reversed.Leaders);
        Assert.Equal(first.Fit.Symbol, reversed.Fit.Symbol);
        Assert.Equal(first.Candidates.Select(c => c.Symbol), reversed.Candidates.Select(c => c.Symbol));
    }

    [Fact]
    public void Engine_PutChain_ClassifiesByAbsoluteDelta_LikeCalls()
    {
        var result = ContractSelector.Select(Market(), Chain(OptionRight.Put),
            new SelectionRequest(OptionRight.Put, SelectionGoal.TradeProfit, false, SpendingLimits.None), SettlementTerms.None);
        Assert.All(result.Candidates.Where(c => c.Delta is not null), c => Assert.True(c.Delta < 0));
        // Deep in-the-money puts (high strikes) are the safest group; far OTM (low strikes) aggressive.
        Assert.Equal(RiskGroup.Conservative, result.Candidates.Single(c => c.Terms.Strike == 1400m).Group);
        Assert.Equal(RiskGroup.Aggressive, result.Candidates.Single(c => c.Terms.Strike == 800m).Group);
    }

    [Fact]
    public void Policy_RejectsInvalidThresholds() =>
        Assert.Throws<ArgumentException>(() => (SelectionPolicy.Default with { DeltaLow = 0.2m }).Validated());
}
