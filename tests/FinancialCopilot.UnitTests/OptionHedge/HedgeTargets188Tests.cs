using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Hedging;

namespace FinancialCopilot.UnitTests.OptionHedge;

/// <summary>
/// Change 188 «hedge-targets» (BUG-131): reading a holding with entry price, budget and maximum loss (with or without a
/// hedge word or a symbol), and the target outcome per expiry. Domain goldens are hand-computed without fees:
/// 200,000 shares at 2,500 (entry 2,600, value 520M), puts 2,400 @ 120 and 2,000 @ 40, 1,000 contracts of 1,000 each.
/// </summary>
public sealed class HedgeTargets188Tests
{
    // ── Parser ───────────────────────────────────────────────────────────────────────────────────────────────

    [Theory] // the owner's sentence, Persian and ASCII digits
    [InlineData("۱ میلیون و ۹۰۰ هزار سهم وبملت قیمت خرید ۱۶۰۰ ریال بودجه ۳۰ میلیون تومان حداکثر زیان ۱۰ درصد")]
    [InlineData("1 میلیون و 900 هزار سهم وبملت قیمت خرید 1600 ریال بودجه 30 میلیون تومان حداکثر زیان 10 درصد")]
    public void OwnersSentence_IsAHedgeQuestion_WithEveryInput(string message)
    {
        var match = OptionHedgeIntentRules.TryMatch(message);

        Assert.NotNull(match);
        Assert.Equal("وبملت", match.SymbolText);
        Assert.False(match.Strong);
        Assert.Equal(1_900_000, match.Spec.Shares);
        Assert.Equal(1_600, match.Spec.EntryPrice!.Rial);
        Assert.Equal(300_000_000, match.Spec.Budget!.Rial);
        Assert.Equal(10m, match.Spec.LossPercent);
        Assert.Equal(HedgeBaseline.Entry, match.Spec.LossBaselineOrDefault);
    }

    [Theory]
    [InlineData("پوشش ریسک ۱ میلیون و ۹۰۰ هزار سهم وبملت", 1_900_000)]
    [InlineData("پوشش ریسک ۲ میلیارد و ۵۰۰ میلیون تومان وبملت ارزش روز", 0)]
    [InlineData("پوشش ریسک ۱ میلیون و ۲۰۰ هزار و ۵۰ سهم وبملت", 0)]
    public void CompoundNumbers_AreOneNumber(string message, long shares)
    {
        var match = OptionHedgeIntentRules.TryMatch(message);

        if (shares > 0)
        {
            Assert.Equal(shares, match!.Spec.Shares);
        }
        else if (message.Contains("میلیارد", StringComparison.Ordinal))
        {
            Assert.Equal(25_000_000_000, match!.Spec.Amount!.Rial);
        }
        else
        {
            // «و ۵۰» has no scale word: never added silently; the number is not placed and is asked.
            Assert.True(match is null || match.Spec.Problem == OptionHedgeSpec.UnplacedNumberProblem || match.Spec.Shares != 1_200_000);
        }
    }

    [Fact]
    public void ASecondHolding_IsAsked_NotOverwritten()
    {
        var match = OptionHedgeIntentRules.TryMatch("پوشش ریسک ۵۰ میلیون تومان ۱۰۰ هزار سهم وبملت");

        Assert.True(match is null || match.Spec.Problem == OptionHedgeSpec.UnplacedNumberProblem);
        Assert.False(match?.Spec.Shares == 100_000 && match.Spec.Problem is null);
    }

    [Fact]
    public void LossBaseline_IsToday_WithoutAnEntryPrice_AndAsWritten_WhenSaid()
    {
        Assert.Equal(HedgeBaseline.Current, OptionHedgeIntentRules.TryMatch("پوشش ریسک ۱۰۰ هزار سهم وبملت حداکثر زیان ۱۰ درصد")!.Spec.LossBaselineOrDefault);
        Assert.Equal(HedgeBaseline.Entry, OptionHedgeIntentRules.TryMatch("پوشش ریسک ۱۰۰ هزار سهم وبملت حداکثر زیان ۱۰ درصد از قیمت خرید")!.Spec.LossBaselineOrDefault);
    }

    [Theory]
    [InlineData("۱۰۰ هزار سهم وبملت بودجه ۳۰ میلیون تومان")] // a budget alone is too generic
    [InlineData("۱۰۰ هزار سهم وبملت دارم")]
    [InlineData("۱۰۰ هزار سهم وبملت بخرم یا نه حداکثر زیان ۱۰ درصد")] // advice word keeps its route
    public void WithoutAHedgeWordOrALossTarget_KeepsItsRoute(string message) =>
        Assert.Null(OptionHedgeIntentRules.TryMatch(message));

    [Fact] // owner, 2026-12-08: understood first, then the symbol is asked.
    public void WithoutASymbol_IsUnderstood_AndKeepsTheInputs()
    {
        var match = OptionHedgeIntentRules.TryMatch("۱ میلیون و ۹۰۰ هزار سهم قیمت خرید ۱۶۰۰ ریال حداکثر زیان ۱۰ درصد");

        Assert.NotNull(match);
        Assert.Equal(string.Empty, match.SymbolText);
        Assert.Equal(1_900_000, match.Spec.Shares);
        Assert.Equal(10m, match.Spec.LossPercent);
        Assert.Contains("sh=1900000", match.Spec.SlotParts, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("وبملت", "وبملت", null)]
    [InlineData("وبملت با بودجه ۳۰ میلیون تومان", "وبملت", 300_000_000L)]
    public void ASymbolAnswer_IsRead_WithAnyMoreInputs(string message, string symbol, long? budget)
    {
        var answer = OptionHedgeIntentRules.TryMatchSymbolAnswer(message);

        Assert.NotNull(answer);
        Assert.Equal(symbol, answer.Value.SymbolText);
        Assert.Equal(budget, answer.Value.Spec.Budget?.Rial);
        var earlier = OptionHedgeSpec.Parse("sh=1900000;ep=1600:r;lp=10");
        var merged = earlier.FollowedBy(answer.Value.Spec);
        Assert.Equal(1_900_000, merged.Shares);
        Assert.Equal(10m, merged.LossPercent);
    }

    [Theory]
    [InlineData("وبملت بخرم")]
    [InlineData("یک دو سه چهار")]
    public void NotASymbolAnswer(string message) => Assert.Null(OptionHedgeIntentRules.TryMatchSymbolAnswer(message));

    // ── Domain: target outcome (D4) and expiry (D5) ──────────────────────────────────────────────────────────

    private static readonly OptionTradingCosts NoFees = new(0m, 0m, 0m);
    private static readonly HedgeScale Scale = HedgeScale.For(NoFees);
    private static readonly DateOnly Expiry = new(2027, 2, 10);
    private static readonly HedgeEffectivenessPolicy Policy = HedgeEffectivenessPolicy.Default;

    private static HedgePlan Plan(HedgeRequest request, params (DateOnly Expiry, int Days, HedgePutQuote[] Puts)[] expiries) =>
        new ProtectivePutHedgeOptimizer(GoldenSolver.Create()).Optimize(
            request,
            Scale,
            expiries.Select(e => new HedgeExpiry(e.Expiry, e.Days, HedgeItemSet.Create(Scale, e.Puts))).ToList(),
            new SearchBudget(2_000_000, 200_000, TimeSpan.FromMinutes(5), TimeProvider.System));

    private static HedgePutQuote Put(long strike, long ask, long contracts = 1_000) =>
        OptionHedge188GoldenTests.Put($"P{strike}", strike, 1_000, (ask, contracts));

    private static ExpiryPresentation View(long? budget, decimal percent) =>
        HedgePresentation.Present(
            Plan(new HedgeRequest(200_000, 2_500, 2_600, budget, HedgeLossLimit.Percent(percent, HedgeBaseline.Entry)),
                (Expiry, 65, [Put(2_400, 120), Put(2_000, 40)])),
            NoFees, Policy).Expiries[0];

    [Fact]
    public void TargetMetWithinBudget_IsTheMainPlan()
    {
        var view = View(30_000_000, 15m);

        Assert.Equal(HedgeTargetStatus.Met, view.Target!.Status);
        Assert.Same(view.Target.TargetPlan, view.MainPlan);
        // 520M − 2,280x − 1,960(200,000 − x) ≤ 78M ⇒ x ≥ 156,250, so 157 contracts on 2,400 and 43 on 2,000: 18.84M + 1.72M.
        Assert.Equal(20_560_000m, view.MainPlan!.Assessment.CashRial);
    }

    [Fact]
    public void TargetAboveBudget_KeepsTheBudgetPlan_AndTheTargetPlanBeside()
    {
        var view = View(10_000_000, 15m);

        Assert.Equal(HedgeTargetStatus.MetAboveBudget, view.Target!.Status);
        Assert.Same(view.Target.BudgetPlan, view.MainPlan);
        Assert.True(view.MainPlan!.Assessment.CashRial <= 10_000_000m);
        Assert.Equal(20_560_000m, view.Target.TargetPlan!.Assessment.CashRial);
    }

    [Fact]
    public void UnreachableTarget_IsSaid_WithTheLowestLoss()
    {
        // The lowest loss from entry is 40M + 24M = 64M (12.3%) with every share on 2,400: 5% cannot be reached.
        var view = View(30_000_000, 5m);

        Assert.Equal(HedgeTargetStatus.Unreachable, view.Target!.Status);
        Assert.Null(view.Target.TargetPlan);
        Assert.NotNull(view.Target.LowestLossPlan);
        Assert.Same(view.Target.BudgetPlan, view.MainPlan);
    }

    [Fact]
    public void ShownExpiry_IsTheNearestMeetingTheTarget()
    {
        var near = new DateOnly(2027, 1, 10);
        var request = new HedgeRequest(200_000, 2_500, 2_600, null, HedgeLossLimit.Percent(15m, HedgeBaseline.Entry));
        var plan = Plan(request, (near, 33, [Put(2_400, 120, 100)]), (Expiry, 65, [Put(2_400, 120), Put(2_000, 40)]));

        var result = HedgePresentation.Present(plan, NoFees, Policy);

        Assert.NotEqual(HedgeTargetStatus.Met, result.Expiries[0].Target!.Status);
        Assert.Equal(Expiry, result.DisplayExpiry);
        Assert.Equal(HedgeDisplayReason.NearestMeetingTarget, result.DisplayReason);
    }

    [Fact]
    public void WithoutBudgetOrTarget_ThereIsNoTarget()
    {
        var view = HedgePresentation.Present(Plan(new HedgeRequest(200_000, 2_500), (Expiry, 65, [Put(2_400, 120)])), NoFees, Policy).Expiries[0];

        Assert.Null(view.Target);
    }
}
