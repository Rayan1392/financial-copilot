using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.Domain.Financial.Options.Hedging;

/*
 * Feature 188 change «investor-centric-hedge-answer» (D1–D2): the economic assessment of a hedge the engine found. The
 * engine minimises the worst-case (zero-price) loss; this layer judges a hedge at expiry the way an investor would: what
 * it costs if the price does not move, where its floor is, how much of the loss it removes in ordinary drops, and
 * whether that is worth it under the configured thresholds (OQ-428). It never changes a hedge and never solves.
 */

/// <summary>Verdict of a hedge under <see cref="HedgeEffectivenessPolicy"/> (D2, OQ-431).</summary>
public enum HedgeVerdict
{
    /// <summary>Every gate passes.</summary>
    Effective,

    /// <summary>Enough shares are covered and the stress drop is at least partly reduced, but the floor or the cost fails.</summary>
    Limited,

    NotEffective
}

/// <summary>A failed gate (D2), in the order the answer names them.</summary>
public enum HedgeShortfall
{
    /// <summary>G1: too few shares can be covered from the book.</summary>
    Illiquid,

    /// <summary>G2: the effective floor is too far below today's price.</summary>
    FarStrike,

    /// <summary>G3: the annualised cost if the price does not move is too high.</summary>
    Expensive,

    /// <summary>G4: too little of the loss in the stress drop is removed.</summary>
    WeakEffect
}

/// <summary>The thresholds of the verdict (OQ-428) and the drops shown (OQ-433). Fractions: 0.30 = 30%.</summary>
public sealed record HedgeEffectivenessPolicy
{
    public HedgeEffectivenessPolicy(
        decimal minimumCoverage,
        decimal minimumFloorRatio,
        decimal maximumAnnualCost,
        decimal minimumStressReduction,
        decimal limitedStressReduction,
        decimal stressDrop,
        IReadOnlyList<decimal> drops)
    {
        ArgumentNullException.ThrowIfNull(drops);
        RequireFraction(minimumCoverage, nameof(minimumCoverage), allowZero: true);
        RequireFraction(minimumFloorRatio, nameof(minimumFloorRatio), allowZero: true);
        if (maximumAnnualCost <= 0 || maximumAnnualCost > 10)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumAnnualCost), "The annual cost limit must be in (0, 10].");
        }

        RequireFraction(minimumStressReduction, nameof(minimumStressReduction), allowZero: true);
        RequireFraction(limitedStressReduction, nameof(limitedStressReduction), allowZero: true);
        if (limitedStressReduction > minimumStressReduction)
        {
            throw new ArgumentOutOfRangeException(nameof(limitedStressReduction), "The limited reduction must not exceed the effective one.");
        }

        RequireDrop(stressDrop, nameof(stressDrop));
        if (drops.Count is 0 or > 8)
        {
            throw new ArgumentOutOfRangeException(nameof(drops), "Between one and eight drops are shown.");
        }

        foreach (var drop in drops)
        {
            RequireDrop(drop, nameof(drops));
        }

        MinimumCoverage = minimumCoverage;
        MinimumFloorRatio = minimumFloorRatio;
        MaximumAnnualCost = maximumAnnualCost;
        MinimumStressReduction = minimumStressReduction;
        LimitedStressReduction = limitedStressReduction;
        StressDrop = stressDrop;
        Drops = drops.Distinct().Order().ToArray();
    }

    /// <summary>The proposal's defaults (OQ-428, OQ-433).</summary>
    public static HedgeEffectivenessPolicy Default { get; } = new(0.50m, 0.80m, 0.30m, 0.60m, 0.30m, 0.30m, [0.10m, 0.20m, 0.30m, 0.50m]);

    /// <summary>G1: covered shares ÷ holding.</summary>
    public decimal MinimumCoverage { get; }

    /// <summary>G2: effective floor ÷ today's price.</summary>
    public decimal MinimumFloorRatio { get; }

    /// <summary>G3: cost if unchanged ÷ value × 365 ÷ days.</summary>
    public decimal MaximumAnnualCost { get; }

    /// <summary>G4: loss reduction in <see cref="StressDrop"/> for «مؤثر».</summary>
    public decimal MinimumStressReduction { get; }

    /// <summary>Loss reduction in <see cref="StressDrop"/> still counted as «محدود».</summary>
    public decimal LimitedStressReduction { get; }

    /// <summary>The drop the effect is judged at (0.30 = a 30% fall by expiry).</summary>
    public decimal StressDrop { get; }

    /// <summary>The drops of the scenario table, ascending.</summary>
    public IReadOnlyList<decimal> Drops { get; }

    private static void RequireFraction(decimal value, string name, bool allowZero)
    {
        if (value > 1 || value < 0 || (!allowZero && value == 0))
        {
            throw new ArgumentOutOfRangeException(name, "A fraction must be in [0, 1].");
        }
    }

    private static void RequireDrop(decimal drop, string name)
    {
        if (drop <= 0 || drop >= 1)
        {
            throw new ArgumentOutOfRangeException(name, "A drop must be in (0, 1).");
        }
    }
}

/// <summary>One put bought by a hedge: strike and ask per share in rial, contract size, contracts.</summary>
public sealed record HedgeAssessedLeg(string ContractSymbol, long StrikeRial, long AskRial, long ContractSize, long Contracts);

/// <summary>The hedge at expiry after a drop: P&amp;L in rial without and with the hedge, and the share of the loss removed.</summary>
/// <param name="Reduction">1 − hedged loss ÷ unhedged loss; negative when the hedge costs more than it pays at this drop.</param>
public sealed record HedgeDropScenario(decimal Drop, decimal PriceRial, decimal UnhedgedProfitLossRial, decimal HedgedProfitLossRial, decimal Reduction);

/// <summary>
/// Change «hedge-answer-clarity» D4: why the cash paid today differs from the loss if the price does not move, with the
/// engine's own fees, relative to today's price and assuming successful exercise and settlement.
/// <c>Premium + TradeFee − (ExerciseValue − ExerciseCosts) = CostIfUnchanged</c>.
/// </summary>
/// <param name="PremiumRial">Σ ask × shares.</param>
/// <param name="TradeFeeRial">Σ trade fee on the premium; premium + fee = cash today.</param>
/// <param name="ExerciseValueRial">Σ (strike − today's price) × shares of the puts worth exercising at today's price.</param>
/// <param name="ExerciseCostsRial">Exercise fee and transfer tax of those puts.</param>
public sealed record HedgeCashBreakdown(decimal PremiumRial, decimal TradeFeeRial, decimal ExerciseValueRial, decimal ExerciseCostsRial)
{
    public decimal CashRial => PremiumRial + TradeFeeRial;

    public decimal NetExerciseRial => ExerciseValueRial - ExerciseCostsRial;

    public decimal CostIfUnchangedRial => CashRial - NetExerciseRial;
}

/// <summary>The economic figures of one hedge at expiry (D1) and its verdict (D2).</summary>
public sealed record HedgeAssessment(
    long CoveredShares,
    decimal Coverage,
    decimal CashRial,
    decimal CostIfUnchangedRial,
    decimal CostIfUnchangedRatio,
    decimal AnnualCostRatio,
    decimal FloorPerShareRial,
    decimal FloorRatio,
    decimal? BreakevenDrop,
    decimal StressReduction,
    IReadOnlyList<HedgeDropScenario> Scenarios,
    HedgeVerdict Verdict,
    IReadOnlyList<HedgeShortfall> Shortfalls,
    HedgeCashBreakdown IfUnchanged);

/// <summary>Assesses hedges at expiry, exactly, with the Feature 171/188 exercise rules and fees.</summary>
public static class HedgeAssessor
{
    /// <summary>The legs of an engine hedge: each item with contracts, in item order.</summary>
    public static IReadOnlyList<HedgeAssessedLeg> LegsOf(HedgeItemSet items, HedgeSolution hedge)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(hedge);
        return items.Items
            .Select((item, index) => (item, n: hedge.Contracts[index]))
            .Where(pair => pair.n > 0)
            .Select(pair => new HedgeAssessedLeg(pair.item.ContractSymbol, pair.item.StrikeRial, pair.item.AskRial, pair.item.Size, pair.n))
            .ToList();
    }

    /// <summary>The hedge's position at expiry: the shares from today's price plus the puts at their asks.</summary>
    public static StrategyPosition PositionOf(HedgeRequest request, DateOnly expiry, IReadOnlyList<HedgeAssessedLeg> legs)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(legs);
        return StrategyPosition.Create(
            new StrategyShareLeg(request.HoldingShares, request.CurrentPriceRial),
            legs.Select(leg => new StrategyOptionLeg(
                leg.ContractSymbol,
                new ListedOptionTerms(OptionRight.Put, leg.StrikeRial, (int)leg.ContractSize, expiry),
                OptionStance.Long,
                leg.Contracts,
                leg.AskRial)));
    }

    public static HedgeAssessment Assess(
        HedgeRequest request,
        OptionTradingCosts costs,
        DateOnly expiry,
        int daysToExpiry,
        IReadOnlyList<HedgeAssessedLeg> legs,
        HedgeEffectivenessPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(costs);
        ArgumentNullException.ThrowIfNull(legs);
        ArgumentNullException.ThrowIfNull(policy);
        if (legs.Count == 0)
        {
            throw new ArgumentException("A hedge needs at least one put.", nameof(legs));
        }

        var q = request.HoldingShares;
        var spot = (decimal)request.CurrentPriceRial;
        var value = q * spot;
        var position = PositionOf(request, expiry, legs);
        decimal AtExpiry(decimal price) => StrategyScenarioCalculator.ProfitLossAtExpiry(position, costs, price);

        var covered = legs.Sum(leg => leg.ContractSize * leg.Contracts);
        var coverage = q == 0 ? 0 : (decimal)covered / q;
        var cash = legs.Sum(leg => costs.PremiumPaid(leg.AskRial) * leg.ContractSize * leg.Contracts);
        var costIfUnchanged = -AtExpiry(spot);
        var ifUnchanged = BreakdownAt(spot, legs, costs);
        var costRatio = value == 0 ? 0 : costIfUnchanged / value;
        var annual = costRatio * 365m / Math.Max(1, daysToExpiry);
        var floor = covered == 0
            ? 0
            : legs.Sum(leg => costs.PutEffectiveSalePrice(leg.StrikeRial, leg.AskRial) * leg.ContractSize * leg.Contracts) / covered;

        HedgeDropScenario Scenario(decimal drop)
        {
            var price = spot * (1 - drop);
            var unhedged = -value * drop;
            var hedged = AtExpiry(price);
            var reduction = unhedged >= 0 ? 0 : 1 - (Math.Max(0, -hedged) / -unhedged);
            return new HedgeDropScenario(drop, price, unhedged, hedged, reduction);
        }

        var scenarios = policy.Drops.Select(Scenario).ToList();
        var stress = Scenario(policy.StressDrop).Reduction;
        var breakeven = BreakevenPrice(legs, costs) is { } price ? 1 - (price / spot) : (decimal?)null;

        var shortfalls = new List<HedgeShortfall>();
        if (coverage < policy.MinimumCoverage) shortfalls.Add(HedgeShortfall.Illiquid);
        if (spot == 0 || floor / spot < policy.MinimumFloorRatio) shortfalls.Add(HedgeShortfall.FarStrike);
        if (annual > policy.MaximumAnnualCost) shortfalls.Add(HedgeShortfall.Expensive);
        if (stress < policy.MinimumStressReduction) shortfalls.Add(HedgeShortfall.WeakEffect);
        var verdict = shortfalls.Count == 0
            ? HedgeVerdict.Effective
            : !shortfalls.Contains(HedgeShortfall.Illiquid) && stress >= policy.LimitedStressReduction
                ? HedgeVerdict.Limited
                : HedgeVerdict.NotEffective;

        return new HedgeAssessment(
            covered,
            coverage,
            cash,
            costIfUnchanged,
            costRatio,
            annual,
            floor,
            spot == 0 ? 0 : floor / spot,
            breakeven,
            stress,
            scenarios,
            verdict,
            shortfalls,
            ifUnchanged);
    }

    /// <summary>
    /// D4: the cash and the exercise proceeds at <paramref name="price"/> with the exercise rule of
    /// <see cref="StrategyScenarioCalculator"/> (a put is exercised when strike − price exceeds its fee and tax).
    /// </summary>
    public static HedgeCashBreakdown BreakdownAt(decimal price, IReadOnlyList<HedgeAssessedLeg> legs, OptionTradingCosts costs)
    {
        ArgumentNullException.ThrowIfNull(legs);
        ArgumentNullException.ThrowIfNull(costs);
        decimal premium = 0, fee = 0, value = 0, exerciseCosts = 0;
        foreach (var leg in legs)
        {
            var shares = (decimal)leg.ContractSize * leg.Contracts;
            premium += leg.AskRial * shares;
            fee += costs.TradeRate * leg.AskRial * shares;
            var legCosts = (costs.ExerciseRate + costs.TransferTaxAtExercise) * leg.StrikeRial;
            if (leg.StrikeRial - price - legCosts > 0)
            {
                value += (leg.StrikeRial - price) * shares;
                exerciseCosts += legCosts * shares;
            }
        }

        return new HedgeCashBreakdown(premium, fee, value, exerciseCosts);
    }

    /// <summary>
    /// The highest price at expiry at which the puts' own P&amp;L is ≥ 0, so the hedged position does at least as well as
    /// the unhedged one; null when the puts never pay back their cost. A put pays F − S below its floor F = K(1 − f_e − τ)
    /// (exercise rule of <see cref="StrategyScenarioCalculator"/>), so the puts' P&amp;L is piecewise linear and falling.
    /// </summary>
    public static decimal? BreakevenPrice(IReadOnlyList<HedgeAssessedLeg> legs, OptionTradingCosts costs)
    {
        ArgumentNullException.ThrowIfNull(legs);
        ArgumentNullException.ThrowIfNull(costs);
        var paid = legs.Sum(leg => costs.PremiumPaid(leg.AskRial) * leg.ContractSize * leg.Contracts);
        var floors = legs
            .Select(leg => (Floor: costs.PutFloor(leg.StrikeRial), Shares: (decimal)leg.ContractSize * leg.Contracts))
            .Where(leg => leg.Floor > 0)
            .OrderByDescending(leg => leg.Floor)
            .ToList();
        decimal weight = 0;
        decimal weightedFloor = 0;
        for (var index = 0; index < floors.Count; index++)
        {
            weight += floors[index].Shares;
            weightedFloor += floors[index].Floor * floors[index].Shares;
            var next = index + 1 < floors.Count ? floors[index + 1].Floor : 0;
            // On (next, floor_index]: P&L(S) = weightedFloor − weight·S − paid.
            var root = (weightedFloor - paid) / weight;
            if (root >= next && root <= floors[index].Floor)
            {
                return root;
            }
        }

        return null;
    }
}
