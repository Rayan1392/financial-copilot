using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Hedging;

namespace FinancialCopilot.Application.FinancialData.Options.Hedging;

/// <summary>
/// Maps the Domain presentation (<see cref="HedgePresentation"/>) of an engine plan to the version-2 payload
/// (change investor-centric-hedge-answer). Figures are rounded only here: money to the rial, ratios to four decimals.
/// </summary>
internal sealed class OptionHedgeInsightMapper(
    HedgePlan plan,
    OptionTradingCosts costs,
    OptionHedgeEffectivenessOptions options,
    IReadOnlyList<OptionHedgeContractRow> rows,
    Func<HedgeSolution?, IReadOnlyList<OptionHedgeOutcomeView>> outcomes,
    HedgeMarketReference? market = null)
{
    /// <summary>D7: the payoff chart spans −60% … +40% of today's price in 2.5% steps (OQ-433), plus the kinks.</summary>
    private const decimal PayoffFrom = -0.60m;
    private const decimal PayoffTo = 0.40m;
    private const decimal PayoffStep = 0.025m;

    public OptionHedgeInsight Map(string emptiness)
    {
        var policy = options.ToPolicy();
        var presentation = HedgePresentation.Present(plan, costs, policy, market);
        var expiries = presentation.Expiries.Select(Expiry).ToList();
        var display = presentation.Expiries.FirstOrDefault(expiry => expiry.Expiry == presentation.DisplayExpiry);
        var verdict = emptiness != OptionHedgeCodes.EmptinessNone || presentation.Expiries.All(expiry => expiry.Verdict is null)
            ? VerdictNone
            : display?.Verdict is { } shown ? Code(shown) : Code(HedgeVerdict.NotEffective);
        return new OptionHedgeInsight(
            verdict,
            presentation.DisplayExpiry,
            (decimal)plan.Request.HoldingShares * plan.Request.CurrentPriceRial,
            new OptionHedgePolicyView(
                policy.MinimumCoverage,
                policy.MinimumFloorRatio,
                policy.MaximumAnnualCost,
                policy.MinimumStressReduction,
                policy.LimitedStressReduction,
                policy.StressDrop,
                options.WideSpread,
                policy.VeryHighAnnualCost,
                policy.BalancedProtectionShare),
            expiries,
            ReasonCode(presentation.DisplayReason),
            HedgePresentation.MinimumDisplayDays,
            Targets(),
            presentation.LongerExpiry is { } longer
                ? new OptionHedgeLongerExpiryView(
                    longer.Expiry,
                    longer.DaysToExpiry,
                    Money(longer.Plan.Assessment.CostIfUnchangedRial),
                    Ratio(longer.Plan.Assessment.CostIfUnchangedRatio),
                    Money(longer.Plan.Assessment.CashRial))
                : null);

        OptionHedgeExpiryInsight Expiry(ExpiryPresentation view)
        {
            OptionHedgePlanView? Full(HedgeCandidate? candidate) => candidate is null ? null : Plan(view, candidate, detailed: true);
            return new OptionHedgeExpiryInsight(
                view.Expiry,
                view.DaysToExpiry,
                view.Verdict is { } value ? Code(value) : VerdictNone,
                Shortfalls(view.MainPlan?.Assessment ?? view.Strongest?.Assessment, policy),
                Full(view.MainPlan),
                Full(view.Strongest),
                view.Alternatives.Select(candidate => Plan(view, candidate, detailed: true)).ToList(),
                view.ParetoPoints.Select(candidate => Plan(view, candidate, detailed: false)).ToList(),
                Entry(view),
                view.Target is { } target
                    ? new OptionHedgeTargetView(
                        TargetCode(target.Status),
                        Full(target.TargetPlan),
                        Full(target.BudgetPlan),
                        Full(target.LowestLossPlan))
                    : null,
                Profiles(view));
        }

        // Change «hedge-profiles-and-explainability» (OQ-618): each distinct plan once, with all the profiles it stands for.
        IReadOnlyList<OptionHedgeProfileView>? Profiles(ExpiryPresentation view)
        {
            if (view.Profiles is not { } profiles)
            {
                return null;
            }

            return profiles.Distinct
                .Select(candidate => new OptionHedgeProfileView(
                    new[]
                    {
                        (profiles.MaximumProtection, OptionHedgeProfiles.MaximumProtection),
                        (profiles.Balanced, OptionHedgeProfiles.Balanced),
                        (profiles.CostEfficient, OptionHedgeProfiles.CostEfficient)
                    }.Where(pair => ReferenceEquals(pair.Item1, candidate)).Select(pair => pair.Item2).ToList(),
                    Plan(view, candidate, detailed: true, payoff: false)))
                .ToList();
        }
    }

    /// <summary>Change «hedge-targets»: the budget and loss target as the engine used them; null when neither was given.</summary>
    private OptionHedgeTargetsView? Targets()
    {
        var request = plan.Request;
        if (request.BudgetRial is null && request.LossLimit is null)
        {
            return null;
        }

        var limit = request.LossLimit;
        var baselinePrice = limit is null ? null : request.PriceOf(limit.Baseline);
        decimal? lossToday = limit is { Baseline: HedgeBaseline.Entry } && request.EntryPriceRial is { } entry && entry > request.CurrentPriceRial
            ? Ratio((decimal)(entry - request.CurrentPriceRial) / entry)
            : null;
        return new OptionHedgeTargetsView(
            request.BudgetRial,
            limit?.BasisPoints is { } bp ? bp / 100m : null,
            limit?.AmountRial,
            limit is null ? null : OptionHedgeCodes.Of(limit.Baseline),
            baselinePrice,
            lossToday);
    }

    public static string? TargetCode(HedgeTargetStatus? status) => status switch
    {
        HedgeTargetStatus.Met => OptionHedgeTargetStatuses.Met,
        HedgeTargetStatus.MetAboveBudget => OptionHedgeTargetStatuses.MetAboveBudget,
        HedgeTargetStatus.Unreachable => OptionHedgeTargetStatuses.Unreachable,
        HedgeTargetStatus.Undetermined => OptionHedgeTargetStatuses.Undetermined,
        _ => null
    };

    public const string VerdictNone = OptionHedgeInsightCodes.None;

    public static string Code(HedgeVerdict verdict) => verdict switch
    {
        HedgeVerdict.Effective => OptionHedgeInsightCodes.Effective,
        HedgeVerdict.Limited => OptionHedgeInsightCodes.Limited,
        _ => OptionHedgeInsightCodes.NotEffective
    };

    public static string? ReasonCode(HedgeDisplayReason reason) => reason switch
    {
        HedgeDisplayReason.NearestEffectiveWithMinimumDays => OptionHedgeDisplayReasons.NearestEffectiveWithMinimumDays,
        HedgeDisplayReason.NearestLimitedWithMinimumDays => OptionHedgeDisplayReasons.NearestLimitedWithMinimumDays,
        HedgeDisplayReason.NearestEffective => OptionHedgeDisplayReasons.NearestEffective,
        HedgeDisplayReason.NearestLimited => OptionHedgeDisplayReasons.NearestLimited,
        HedgeDisplayReason.NearestMeetingTarget => OptionHedgeDisplayReasons.NearestMeetingTarget,
        _ => null
    };

    public static string Code(HedgeShortfall shortfall) => shortfall switch
    {
        HedgeShortfall.Illiquid => "illiquid",
        HedgeShortfall.FarStrike => "far_strike",
        HedgeShortfall.Expensive => "expensive",
        _ => "weak_effect"
    };

    public static string Code(HedgeCandidateKind kind) => kind switch
    {
        HedgeCandidateKind.MaximumProtection => "maximum_protection",
        HedgeCandidateKind.ZeroLoss => "zero_loss",
        HedgeCandidateKind.Budget => "budget",
        HedgeCandidateKind.LossLimit => "loss_limit",
        _ => "frontier"
    };

    private static IReadOnlyList<OptionHedgeShortfallView> Shortfalls(HedgeAssessment? assessment, HedgeEffectivenessPolicy policy) =>
        assessment is null
            ? []
            : assessment.Shortfalls.Select(shortfall => shortfall switch
            {
                HedgeShortfall.Illiquid => new OptionHedgeShortfallView(Code(shortfall), Ratio(assessment.Coverage), policy.MinimumCoverage),
                HedgeShortfall.FarStrike => new OptionHedgeShortfallView(Code(shortfall), Ratio(assessment.FloorRatio), policy.MinimumFloorRatio),
                HedgeShortfall.Expensive => new OptionHedgeShortfallView(Code(shortfall), Ratio(assessment.AnnualCostRatio), policy.MaximumAnnualCost),
                _ => new OptionHedgeShortfallView(Code(shortfall), Ratio(assessment.StressReduction), policy.MinimumStressReduction)
            }).ToList();

    private OptionHedgePlanView Plan(ExpiryPresentation view, HedgeCandidate candidate, bool detailed, bool payoff = true)
    {
        var a = candidate.Assessment;
        var expiryPlan = plan.Expiries.First(expiry => expiry.Expiry == view.Expiry);
        var legs = expiryPlan.Items.Items
            .Select((item, index) => (item, n: candidate.Hedge.Contracts[index]))
            .Where(pair => pair.n > 0)
            .Select(pair => new OptionHedgeLegView(pair.item.ContractSymbol, pair.item.Level, pair.item.StrikeRial, pair.n, pair.item.AskRial, pair.item.Size))
            .ToList();
        var symbols = candidate.Legs.Select(leg => leg.ContractSymbol).ToHashSet(StringComparer.Ordinal);
        var warnings = rows.Any(row => row.Expiry == view.Expiry && symbols.Contains(row.ContractSymbol) && row.RelativeSpread > options.WideSpread)
            ? new[] { "wide_spread" }
            : [];
        return new OptionHedgePlanView(
            Code(candidate.Kind),
            candidate.Baseline is { } baseline ? OptionHedgeCodes.Of(baseline) : null,
            candidate.SamplePercent,
            OptionHedgeCodes.Of(candidate.Status),
            Code(a.Verdict),
            a.Shortfalls.Select(Code).ToList(),
            legs,
            a.CoveredShares,
            Ratio(a.Coverage),
            Money(a.CashRial),
            Money(a.CostIfUnchangedRial),
            Ratio(a.CostIfUnchangedRatio),
            Ratio(a.AnnualCostRatio),
            Math.Round(a.FloorPerShareRial, 2, MidpointRounding.AwayFromZero),
            Ratio(a.FloorRatio),
            a.BreakevenDrop is { } drop ? Ratio(drop) : null,
            Ratio(a.StressReduction),
            outcomes(candidate.Hedge),
            warnings,
            detailed
                ? a.Scenarios.Select(s => new OptionHedgeDropView(s.Drop, Money(s.PriceRial), Money(s.UnhedgedProfitLossRial), Money(s.HedgedProfitLossRial), Ratio(s.Reduction))).ToList()
                : null,
            detailed && payoff ? Payoff(view.Expiry, candidate) : null,
            Shortfalls(a, options.ToPolicy()),
            new OptionHedgeCashBreakdownView(
                Money(a.IfUnchanged.PremiumRial),
                Money(a.IfUnchanged.TradeFeeRial),
                Money(a.IfUnchanged.ExerciseValueRial),
                Money(a.IfUnchanged.ExerciseCostsRial)),
            a.CostLevel switch
            {
                HedgeCostLevel.VeryHigh => OptionHedgeInsightCodes.CostVeryHigh,
                HedgeCostLevel.High => OptionHedgeInsightCodes.CostHigh,
                _ => OptionHedgeInsightCodes.CostReasonable
            },
            a.FairPremiumRatio is { } fair ? Ratio(fair) : null,
            a.FairPremiumRatio is not null && market is not null ? Ratio(market.Volatility) : null,
            a.UpsideBreakevenPriceRial is { } up ? Math.Round(up, 2, MidpointRounding.AwayFromZero) : null,
            a.UpsideBreakevenPriceRial is { } rise && plan.Request.CurrentPriceRial > 0
                ? Ratio((rise / plan.Request.CurrentPriceRial) - 1)
                : null,
            a.PriceLocked,
            Math.Round(a.ExerciseFloorRial, 2, MidpointRounding.AwayFromZero),
            Money(a.TimeValueRial),
            a.ImpliedVolatility is { } iv ? Ratio(iv) : null);
    }

    private IReadOnlyList<OptionHedgePayoffPoint> Payoff(DateOnly expiry, HedgeCandidate candidate)
    {
        var request = plan.Request;
        var spot = (decimal)request.CurrentPriceRial;
        var position = HedgeAssessor.PositionOf(request, expiry, candidate.Legs);
        var prices = new SortedSet<decimal>();
        for (var move = PayoffFrom; move <= PayoffTo; move += PayoffStep)
        {
            prices.Add(Math.Round(spot * (1 + move), 2, MidpointRounding.AwayFromZero));
        }

        var low = spot * (1 + PayoffFrom);
        var high = spot * (1 + PayoffTo);
        foreach (var kink in candidate.Legs.Select(leg => costs.PutFloor(leg.StrikeRial))
                     .Append(candidate.Assessment.BreakevenDrop is { } drop ? spot * (1 - drop) : -1))
        {
            if (kink >= low && kink <= high)
            {
                prices.Add(Math.Round(kink, 2, MidpointRounding.AwayFromZero));
            }
        }

        return prices
            .Where(price => price > 0)
            .Select(price => new OptionHedgePayoffPoint(
                price,
                Money(request.HoldingShares * (price - spot)),
                Money(StrategyScenarioCalculator.ProfitLossAtExpiry(position, costs, price))))
            .ToList();
    }

    /// <summary>D5: capital preservation against the entry price and today's profit, from the engine's zero-loss results.</summary>
    private OptionHedgeEntryInsight? Entry(ExpiryPresentation view)
    {
        var request = plan.Request;
        if (request.EntryPriceRial is not { } entry)
        {
            return null;
        }

        var expiryPlan = plan.Expiries.First(expiry => expiry.Expiry == view.Expiry);
        HedgeCandidate? Same(HedgeSolveResult result) => result.Solution is { IsEmpty: false } hedge
            ? view.Candidates.FirstOrDefault(candidate => candidate.Hedge.Contracts.SequenceEqual(hedge.Contracts))
            : null;
        bool? Possible(HedgeSolveResult result) => result.Status switch
        {
            HedgeSolveStatus.Optimal or HedgeSolveStatus.WithinGap => true,
            HedgeSolveStatus.Infeasible => false,
            _ => null
        };

        var entryZero = expiryPlan.ZeroLoss.First(zero => zero.Baseline == HedgeBaseline.Entry).Result;
        var main = view.MainPlan;
        var capitalPossible = Possible(entryZero);
        var capitalPlan = Same(entryZero);
        decimal? minimumLoss = null;
        // AC-1: only a full cover has a worst case above the zero price; a partial one would restate the zero-price loss.
        if (capitalPossible == false && expiryPlan.MaximumProtection is { Status: HedgeSolveStatus.Optimal, Solution: { } best } &&
            best.CoveredShares >= request.HoldingShares)
        {
            minimumLoss = Money(plan.Scale.ToRial(plan.Scale.HoldingValue(request.HoldingShares, entry) - best.Benefit));
        }

        var capital = new OptionHedgeCapitalView(
            capitalPossible,
            main is not null && plan.SignedLoss(main.Hedge, HedgeBaseline.Entry) <= 0,
            capitalPlan is null ? null : Plan(view, capitalPlan, detailed: false),
            minimumLoss);

        OptionHedgeProfitView? profit = null;
        if (request.CurrentPriceRial > entry)
        {
            var profitRial = (decimal)request.HoldingShares * (request.CurrentPriceRial - entry);
            decimal? kept = null;
            if (main is not null && main.Assessment.CoveredShares >= request.HoldingShares)
            {
                var loss = Math.Max(0, plan.Scale.ToRial(plan.SignedLoss(main.Hedge, HedgeBaseline.Current)));
                kept = Ratio(Math.Clamp((profitRial - loss) / profitRial, 0, 1));
            }

            var currentZero = expiryPlan.ZeroLoss.First(zero => zero.Baseline == HedgeBaseline.Current).Result;
            var fullPlan = Same(currentZero);
            profit = new OptionHedgeProfitView(Money(profitRial), kept, Possible(currentZero), fullPlan is null ? null : Plan(view, fullPlan, detailed: false));
        }

        return new OptionHedgeEntryInsight(capital, profit);
    }

    private static decimal Money(decimal rial) => Math.Round(rial, 0, MidpointRounding.AwayFromZero);

    private static decimal Ratio(decimal value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);
}
