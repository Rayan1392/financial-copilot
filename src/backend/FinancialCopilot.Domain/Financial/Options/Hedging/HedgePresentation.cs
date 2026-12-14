using FinancialCopilot.Domain.Financial.Options.Analytics;

namespace FinancialCopilot.Domain.Financial.Options.Hedging;

/*
 * Feature 188 change «investor-centric-hedge-answer» (D3, D4, D6): what the investor sees first. Candidates are only the
 * engine's own results of an expiry; this layer assesses each one (HedgeAssessor) and picks the main plan, the default
 * expiry and whether a cost–protection view is worth drawing. It never builds a new hedge.
 */

/// <summary>Which engine result a candidate is.</summary>
public enum HedgeCandidateKind
{
    MaximumProtection,
    ZeroLoss,
    Budget,
    LossLimit,
    Frontier
}

/// <summary>One engine result of an expiry with its assessment.</summary>
/// <param name="Baseline">The baseline of a zero-loss result; null otherwise.</param>
/// <param name="SamplePercent">The frontier sample; null for other kinds.</param>
public sealed record HedgeCandidate(
    HedgeCandidateKind Kind,
    HedgeBaseline? Baseline,
    int? SamplePercent,
    bool IsMaximumProtectionSample,
    HedgeSolveStatus Status,
    HedgeSolution Hedge,
    IReadOnlyList<HedgeAssessedLeg> Legs,
    HedgeAssessment Assessment);

/// <summary>The presentation of one expiry.</summary>
/// <param name="MainPlan">D3: the user's constraint, else the strongest effective, else the strongest limited result; null when none.</param>
/// <param name="Strongest">The candidate removing the most loss in the stress drop, whatever its verdict.</param>
/// <param name="Verdict">The main plan's verdict; <see cref="HedgeVerdict.NotEffective"/> without one; null without candidates.</param>
/// <param name="Shortfalls">The main plan's failed gates, or the strongest candidate's when there is no main plan.</param>
/// <param name="Alternatives">At most two besides the main plan: a cheaper one and a stronger one (D6).</param>
/// <param name="ParetoPoints">The meaningful cost–protection points (D6); empty when fewer than three.</param>
public sealed record ExpiryPresentation(
    DateOnly Expiry,
    int DaysToExpiry,
    IReadOnlyList<HedgeCandidate> Candidates,
    HedgeCandidate? MainPlan,
    HedgeCandidate? Strongest,
    HedgeVerdict? Verdict,
    IReadOnlyList<HedgeShortfall> Shortfalls,
    IReadOnlyList<HedgeCandidate> Alternatives,
    IReadOnlyList<HedgeCandidate> ParetoPoints,
    HedgeTargetResult? Target = null);

/// <summary>Change «hedge-targets» (BUG-131) D4: how the user's maximum-loss target fares at one expiry.</summary>
public enum HedgeTargetStatus
{
    /// <summary>A hedge keeps the worst loss within the target, and its cash fits the budget (or no budget was given).</summary>
    Met,

    /// <summary>A hedge meets the target, but its cash is above the budget.</summary>
    MetAboveBudget,

    /// <summary>Proven: no hedge at this expiry keeps the worst loss within the target.</summary>
    Unreachable,

    /// <summary>The search stopped before it could decide; never shown as unreachable.</summary>
    Undetermined
}

/// <summary>
/// Change «hedge-targets» D4: the user's budget and maximum-loss target at one expiry, from engine results only.
/// <see cref="Status"/> is null when only a budget was given. <see cref="TargetPlan"/> is the cheapest hedge that meets the
/// target; <see cref="BudgetPlan"/> the most protective within the budget; <see cref="LowestLossPlan"/> the maximum protection.
/// </summary>
public sealed record HedgeTargetResult(
    HedgeTargetStatus? Status,
    HedgeCandidate? TargetPlan,
    HedgeCandidate? BudgetPlan,
    HedgeCandidate? LowestLossPlan);

/// <summary>Change «hedge-answer-clarity» D1: why <see cref="HedgePresentationResult.DisplayExpiry"/> was chosen.</summary>
public enum HedgeDisplayReason
{
    /// <summary>No expiry has an effective or limited plan.</summary>
    None,

    /// <summary>The nearest expiry with at least <see cref="HedgePresentation.MinimumDisplayDays"/> days and an effective plan.</summary>
    NearestEffectiveWithMinimumDays,

    /// <summary>As above with a limited plan, no effective one in that pool.</summary>
    NearestLimitedWithMinimumDays,

    /// <summary>No expiry has the minimum days: the nearest with an effective plan.</summary>
    NearestEffective,

    /// <summary>No expiry has the minimum days: the nearest with a limited plan.</summary>
    NearestLimited,

    /// <summary>Change «hedge-targets» D5: the nearest expiry (minimum days when any) where the user's target is met within budget.</summary>
    NearestMeetingTarget
}

/// <summary>The whole presentation: every expiry in date order and the default one (D4, OQ-429) with its reason.</summary>
public sealed record HedgePresentationResult(IReadOnlyList<ExpiryPresentation> Expiries, DateOnly? DisplayExpiry)
{
    public HedgeDisplayReason DisplayReason => HedgePresentation.DisplayReasonOf(Expiries, DisplayExpiry);
}

public static class HedgePresentation
{
    /// <summary>
    /// D4: the default expiry is chosen among expiries with at least this many days, when any exists. Rationale (change
    /// «hedge-cost-and-wording» D5): a protection of a few days covers almost none of an investor's horizon, leaves no
    /// time to act before exercise and settlement, and its annualised cost is not comparable with longer ones. Nearer
    /// expiries are still shown as facts beside it, never ranked (OQ-443).
    /// </summary>
    public const int MinimumDisplayDays = 14;

    /// <summary>D6: at least this many meaningful points to draw the cost–protection view.</summary>
    public const int MinimumParetoPoints = 3;

    /// <summary>D6: consecutive points differ by at least 1 point of loss reduction …</summary>
    public const decimal ParetoReductionStep = 0.01m;

    /// <summary>… or by at least 10% in cost if unchanged …</summary>
    public const decimal ParetoCostStep = 0.10m;

    /// <summary>… and the points together span at least 10 points of loss reduction.</summary>
    public const decimal ParetoReductionSpan = 0.10m;

    public static HedgePresentationResult Present(
        HedgePlan plan, OptionTradingCosts costs, HedgeEffectivenessPolicy policy, HedgeMarketReference? market = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(costs);
        ArgumentNullException.ThrowIfNull(policy);
        var expiries = plan.Expiries
            .OrderBy(expiry => expiry.Expiry)
            .Select(expiry => PresentExpiry(plan.Request, expiry, costs, policy, market))
            .ToList();
        return new HedgePresentationResult(expiries, DisplayExpiryOf(expiries));
    }

    /// <summary>
    /// D4: the nearest expiry (≥ 14 days when any has them) whose verdict is effective, else limited, else none.
    /// Change «hedge-targets» D5: with a loss target, the nearest such expiry where the target is met within budget comes first.
    /// </summary>
    public static DateOnly? DisplayExpiryOf(IReadOnlyList<ExpiryPresentation> expiries)
    {
        ArgumentNullException.ThrowIfNull(expiries);
        var ordered = expiries.OrderBy(expiry => expiry.Expiry).ToList();
        var pool = PoolOf(ordered);
        return (pool.FirstOrDefault(MeetsTarget)
                ?? pool.FirstOrDefault(expiry => expiry.MainPlan is { } main && TierOf(main.Assessment) == 0)
                ?? pool.FirstOrDefault(expiry => expiry.MainPlan is { } main && TierOf(main.Assessment) == 1))?.Expiry;
    }

    /// <summary>D1 (hedge-answer-clarity): the rule <see cref="DisplayExpiryOf"/> applied to reach <paramref name="display"/>.</summary>
    public static HedgeDisplayReason DisplayReasonOf(IReadOnlyList<ExpiryPresentation> expiries, DateOnly? display)
    {
        ArgumentNullException.ThrowIfNull(expiries);
        var shown = expiries.FirstOrDefault(expiry => expiry.Expiry == display);
        if (shown is null)
        {
            return HedgeDisplayReason.None;
        }

        if (MeetsTarget(shown) && ReferenceEquals(PoolOf(expiries.OrderBy(expiry => expiry.Expiry).ToList()).FirstOrDefault(MeetsTarget), shown))
        {
            return HedgeDisplayReason.NearestMeetingTarget;
        }

        var withMinimumDays = expiries.Any(expiry => expiry.DaysToExpiry >= MinimumDisplayDays);
        var effectiveAndReasonable = shown.MainPlan is { } main && TierOf(main.Assessment) == 0;
        return (withMinimumDays, effectiveAndReasonable) switch
        {
            (true, true) => HedgeDisplayReason.NearestEffectiveWithMinimumDays,
            (true, _) => HedgeDisplayReason.NearestLimitedWithMinimumDays,
            (false, true) => HedgeDisplayReason.NearestEffective,
            _ => HedgeDisplayReason.NearestLimited
        };
    }

    /// <summary>Change «hedge-targets» D5: true when the user's target is met within budget at this expiry.</summary>
    public static bool MeetsTarget(ExpiryPresentation expiry) =>
        expiry.MainPlan is not null && expiry.Target is { Status: HedgeTargetStatus.Met };

    private static List<ExpiryPresentation> PoolOf(List<ExpiryPresentation> ordered) =>
        ordered.Any(expiry => expiry.DaysToExpiry >= MinimumDisplayDays)
            ? ordered.Where(expiry => expiry.DaysToExpiry >= MinimumDisplayDays).ToList()
            : ordered;

    public static ExpiryPresentation PresentExpiry(
        HedgeRequest request, ExpiryHedgePlan expiry, OptionTradingCosts costs, HedgeEffectivenessPolicy policy, HedgeMarketReference? market = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(expiry);
        var candidates = new List<HedgeCandidate>();

        void Add(HedgeCandidateKind kind, HedgeSolveResult? result, HedgeBaseline? baseline = null)
        {
            if (result is { Solution: { IsEmpty: false } hedge, Status: HedgeSolveStatus.Optimal or HedgeSolveStatus.WithinGap })
            {
                AddHedge(kind, result.Status, hedge, baseline, null, false);
            }
        }

        void AddHedge(HedgeCandidateKind kind, HedgeSolveStatus status, HedgeSolution hedge, HedgeBaseline? baseline, int? sample, bool isMaximumSample)
        {
            if (candidates.Any(other => other.Hedge.Contracts.SequenceEqual(hedge.Contracts)))
            {
                return;
            }

            var legs = HedgeAssessor.LegsOf(expiry.Items, hedge);
            var assessment = HedgeAssessor.Assess(request, costs, expiry.Expiry, expiry.DaysToExpiry, legs, policy, market);
            candidates.Add(new HedgeCandidate(kind, baseline, sample, isMaximumSample, status, hedge, legs, assessment));
        }

        Add(HedgeCandidateKind.Budget, expiry.BudgetResult);
        Add(HedgeCandidateKind.LossLimit, expiry.LossLimitResult);
        Add(HedgeCandidateKind.MaximumProtection, expiry.MaximumProtection);
        foreach (var zero in expiry.ZeroLoss)
        {
            Add(HedgeCandidateKind.ZeroLoss, zero.Result, zero.Baseline);
        }

        foreach (var point in expiry.Frontier.Where(point => !point.Hedge.IsEmpty))
        {
            AddHedge(
                HedgeCandidateKind.Frontier,
                point.Certified ? HedgeSolveStatus.Optimal : HedgeSolveStatus.WithinGap,
                point.Hedge,
                null,
                point.SamplePercent,
                point.IsMaximumProtectionSample);
        }

        var strongest = candidates.Count == 0 ? null : candidates.OrderBy(StrongestFirst).ThenBy(candidate => IndexIn(candidates, candidate)).First();
        var target = TargetOf(request, expiry, candidates);
        var main = MainPlanOf(candidates, target);
        var verdict = candidates.Count == 0 ? (HedgeVerdict?)null : main?.Assessment.Verdict ?? HedgeVerdict.NotEffective;
        var shortfalls = main?.Assessment.Shortfalls ?? strongest?.Assessment.Shortfalls ?? [];
        return new ExpiryPresentation(
            expiry.Expiry,
            expiry.DaysToExpiry,
            candidates,
            main,
            strongest,
            verdict,
            shortfalls,
            AlternativesOf(candidates, main, strongest),
            ParetoPointsOf(candidates),
            target);
    }

    /// <summary>Change «hedge-targets» D4: the budget and target outcome of one expiry; null when neither was given.</summary>
    private static HedgeTargetResult? TargetOf(HedgeRequest request, ExpiryHedgePlan expiry, IReadOnlyList<HedgeCandidate> candidates)
    {
        if (request.BudgetRial is null && request.LossLimit is null)
        {
            return null;
        }

        HedgeCandidate? Matching(HedgeSolveResult? result) =>
            result is { Solution: { IsEmpty: false } hedge, Status: HedgeSolveStatus.Optimal or HedgeSolveStatus.WithinGap }
                ? candidates.FirstOrDefault(candidate => candidate.Hedge.Contracts.SequenceEqual(hedge.Contracts))
                : null;

        var budgetPlan = Matching(expiry.BudgetResult);
        var lowest = Matching(expiry.MaximumProtection);
        if (request.LossLimit is null)
        {
            return new HedgeTargetResult(null, null, budgetPlan, lowest);
        }

        var targetPlan = Matching(expiry.LossLimitResult);
        var status = expiry.LossLimitResult switch
        {
            { Status: HedgeSolveStatus.Infeasible } => HedgeTargetStatus.Unreachable,
            _ when targetPlan is null => HedgeTargetStatus.Undetermined,
            _ when request.BudgetRial is { } budget && targetPlan.Assessment.CashRial > budget => HedgeTargetStatus.MetAboveBudget,
            _ => HedgeTargetStatus.Met
        };
        return new HedgeTargetResult(status, targetPlan, budgetPlan, lowest);
    }

    /// <summary>
    /// D3: the user's budget or loss-limit result; else the strongest effective; else the strongest limited.
    /// Change «hedge-targets» D4: a target met within budget makes its cheapest hedge the main plan; otherwise the budget plan.
    /// </summary>
    private static HedgeCandidate? MainPlanOf(IReadOnlyList<HedgeCandidate> candidates, HedgeTargetResult? target)
    {
        if (target is { Status: HedgeTargetStatus.Met, TargetPlan: { } met })
        {
            return met;
        }

        if (target?.BudgetPlan is { } withinBudget)
        {
            return withinBudget;
        }

        var constraint = candidates.FirstOrDefault(candidate => candidate.Kind is HedgeCandidateKind.Budget or HedgeCandidateKind.LossLimit);
        if (constraint is not null)
        {
            return constraint;
        }

        foreach (var tier in new[] { 0, 1 })
        {
            var best = candidates
                .Where(candidate => TierOf(candidate.Assessment) == tier)
                .OrderBy(StrongestFirst)
                .ThenBy(candidate => IndexIn(candidates, candidate))
                .FirstOrDefault();
            if (best is not null)
            {
                return best;
            }
        }

        return null;
    }

    /// <summary>D6: a cheaper useful candidate and a stronger one, besides the main plan.</summary>
    private static IReadOnlyList<HedgeCandidate> AlternativesOf(IReadOnlyList<HedgeCandidate> candidates, HedgeCandidate? main, HedgeCandidate? strongest)
    {
        if (main is null)
        {
            return [];
        }

        var alternatives = new List<HedgeCandidate>();
        var cheaper = candidates
            .Where(candidate => !ReferenceEquals(candidate, main) && candidate.Assessment.Verdict != HedgeVerdict.NotEffective)
            .Where(candidate => candidate.Assessment.CostIfUnchangedRial < main.Assessment.CostIfUnchangedRial * (1 - ParetoCostStep))
            .OrderBy(candidate => candidate.Assessment.CostIfUnchangedRial)
            .ThenBy(StrongestFirst)
            .FirstOrDefault();
        if (cheaper is not null)
        {
            alternatives.Add(cheaper);
        }

        if (strongest is not null && !ReferenceEquals(strongest, main) && !ReferenceEquals(strongest, cheaper)
            && strongest.Assessment.StressReduction >= main.Assessment.StressReduction + ParetoReductionStep)
        {
            alternatives.Add(strongest);
        }

        return alternatives;
    }

    /// <summary>
    /// D6: effective or limited candidates in cost order, each kept only when it removes more of the stress loss than the
    /// last kept one and differs from it by a step; drawn only with at least three points and a span of ten points.
    /// </summary>
    private static IReadOnlyList<HedgeCandidate> ParetoPointsOf(IReadOnlyList<HedgeCandidate> candidates)
    {
        var kept = new List<HedgeCandidate>();
        foreach (var candidate in candidates
                     .Where(candidate => candidate.Assessment.Verdict != HedgeVerdict.NotEffective)
                     .OrderBy(candidate => candidate.Assessment.CostIfUnchangedRial)
                     .ThenBy(StrongestFirst))
        {
            if (kept.Count == 0)
            {
                kept.Add(candidate);
                continue;
            }

            var last = kept[^1].Assessment;
            var reductionStep = candidate.Assessment.StressReduction - last.StressReduction;
            if (reductionStep <= 0)
            {
                continue;
            }

            var costStep = last.CostIfUnchangedRial <= 0
                ? decimal.MaxValue
                : (candidate.Assessment.CostIfUnchangedRial - last.CostIfUnchangedRial) / last.CostIfUnchangedRial;
            if (reductionStep >= ParetoReductionStep || costStep >= ParetoCostStep)
            {
                kept.Add(candidate);
            }
        }

        var span = kept.Count == 0 ? 0 : kept[^1].Assessment.StressReduction - kept[0].Assessment.StressReduction;
        return kept.Count >= MinimumParetoPoints && span >= ParetoReductionSpan ? kept : [];
    }

    /// <summary>
    /// Change «hedge-cost-and-wording» D1: the order in which plans and expiries are preferred, unchanged by splitting the
    /// verdict. 0 = effective at a reasonable cost; 1 = effective at a high cost, or limited (what «محدود» meant before);
    /// 2 = not effective. So a costly deep in-the-money hedge still never displaces a reasonably priced effective one.
    /// </summary>
    public static int TierOf(HedgeAssessment assessment)
    {
        ArgumentNullException.ThrowIfNull(assessment);
        return assessment.Verdict switch
        {
            HedgeVerdict.Effective when assessment.CostLevel == HedgeCostLevel.Reasonable => 0,
            HedgeVerdict.Effective or HedgeVerdict.Limited => 1,
            _ => 2
        };
    }

    /// <summary>Largest stress reduction first, then lower cost if unchanged.</summary>
    private static (decimal, decimal) StrongestFirst(HedgeCandidate candidate) =>
        (-candidate.Assessment.StressReduction, candidate.Assessment.CostIfUnchangedRial);

    private static int IndexIn(IReadOnlyList<HedgeCandidate> candidates, HedgeCandidate candidate)
    {
        for (var index = 0; index < candidates.Count; index++)
        {
            if (ReferenceEquals(candidates[index], candidate))
            {
                return index;
            }
        }

        return int.MaxValue;
    }
}
