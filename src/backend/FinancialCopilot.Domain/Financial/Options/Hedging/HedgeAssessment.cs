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

/// <summary>
/// Change «hedge-cost-and-wording» D1 (OQ-539): the price of a hedge judged apart from its protection, by G3 (annualised
/// cost if the price does not move).
/// </summary>
public enum HedgeCostLevel
{
    Reasonable,

    High,

    /// <summary>Change «hedge-profiles-and-explainability» (OQ-619): above <see cref="HedgeEffectivenessPolicy.VeryHighAnnualCost"/>; ordered like <see cref="High"/>.</summary>
    VeryHigh
}

/// <summary>
/// Change «hedge-cost-and-wording» D2 (OQ-540): the market inputs of the reference (theoretical) put value: the
/// underlying's 90-day historical volatility and the annual effective risk-free rate, both fractions. Reference only:
/// never an executable price and never an optimizer input.
/// </summary>
public sealed record HedgeMarketReference
{
    public HedgeMarketReference(decimal volatility, decimal riskFreeAnnualRate)
    {
        if (volatility <= 0 || volatility > 10)
        {
            throw new ArgumentOutOfRangeException(nameof(volatility), "The volatility must be in (0, 10].");
        }

        if (riskFreeAnnualRate <= -1 || riskFreeAnnualRate > 10)
        {
            throw new ArgumentOutOfRangeException(nameof(riskFreeAnnualRate), "The rate must be in (−1, 10].");
        }

        Volatility = volatility;
        RiskFreeAnnualRate = riskFreeAnnualRate;
    }

    public decimal Volatility { get; }

    public decimal RiskFreeAnnualRate { get; }
}

/// <summary>A failed gate (D2), in the order the answer names them.</summary>
public enum HedgeShortfall
{
    /// <summary>G1: too few shares can be covered from the book.</summary>
    Illiquid,

    /// <summary>G2: the effective floor is too far below today's price.</summary>
    FarStrike,

    /// <summary>
    /// G3: the annualised cost if the price does not move is too high. Change «hedge-cost-and-wording» D1: reported as
    /// <see cref="HedgeCostLevel.High"/>, no longer a shortfall of the protection verdict; kept for saved answers.
    /// </summary>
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
        IReadOnlyList<decimal> drops,
        decimal lockedFloorRatio = DefaultLockedFloorRatio,
        decimal veryHighAnnualCost = DefaultVeryHighAnnualCost,
        decimal balancedProtectionShare = DefaultBalancedProtectionShare,
        decimal longerExpiryDaysFactor = DefaultLongerExpiryDaysFactor,
        decimal longerExpiryCostFactor = DefaultLongerExpiryCostFactor)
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

        if (lockedFloorRatio <= 0 || lockedFloorRatio > 1.2m)
        {
            throw new ArgumentOutOfRangeException(nameof(lockedFloorRatio), "The locked-floor ratio must be in (0, 1.2].");
        }

        if (veryHighAnnualCost <= 0 || veryHighAnnualCost > 10)
        {
            throw new ArgumentOutOfRangeException(nameof(veryHighAnnualCost), "The very-high annual cost must be in (0, 10].");
        }

        if (balancedProtectionShare <= 0 || balancedProtectionShare > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(balancedProtectionShare), "The balanced share must be in (0, 1].");
        }

        if (longerExpiryDaysFactor <= 1 || longerExpiryDaysFactor > 10)
        {
            throw new ArgumentOutOfRangeException(nameof(longerExpiryDaysFactor), "The longer-expiry days factor must be in (1, 10].");
        }

        if (longerExpiryCostFactor < 1 || longerExpiryCostFactor > 10)
        {
            throw new ArgumentOutOfRangeException(nameof(longerExpiryCostFactor), "The longer-expiry cost factor must be in [1, 10].");
        }

        MinimumCoverage = minimumCoverage;
        MinimumFloorRatio = minimumFloorRatio;
        MaximumAnnualCost = maximumAnnualCost;
        MinimumStressReduction = minimumStressReduction;
        LimitedStressReduction = limitedStressReduction;
        StressDrop = stressDrop;
        Drops = drops.Distinct().Order().ToArray();
        LockedFloorRatio = lockedFloorRatio;
        // Never below the «high» threshold, so a configured higher threshold keeps the levels in order.
        VeryHighAnnualCost = Math.Max(veryHighAnnualCost, maximumAnnualCost);
        BalancedProtectionShare = balancedProtectionShare;
        LongerExpiryDaysFactor = longerExpiryDaysFactor;
        LongerExpiryCostFactor = longerExpiryCostFactor;
    }

    /// <summary>Change «hedge-profiles-and-explainability» OQ-619: annual equivalent above 60% reads «بسیار بالا».</summary>
    public const decimal DefaultVeryHighAnnualCost = 0.60m;

    /// <summary>OQ-618: the balanced profile keeps at least 90% of the maximum stress reduction.</summary>
    public const decimal DefaultBalancedProtectionShare = 0.90m;

    /// <summary>OQ-620: a later expiry is named when it gives at least 50% more days …</summary>
    public const decimal DefaultLongerExpiryDaysFactor = 1.5m;

    /// <summary>… for at most 10% more cost if the price does not move.</summary>
    public const decimal DefaultLongerExpiryCostFactor = 1.10m;

    /// <summary>OQ-619: annual cost above which the cost level is <see cref="HedgeCostLevel.VeryHigh"/>.</summary>
    public decimal VeryHighAnnualCost { get; }

    /// <summary>OQ-618: share of the maximum stress reduction the balanced profile keeps.</summary>
    public decimal BalancedProtectionShare { get; }

    /// <summary>OQ-620: days of a later expiry ÷ days of the shown one, at least.</summary>
    public decimal LongerExpiryDaysFactor { get; }

    /// <summary>OQ-620: cost if unchanged of a later expiry ÷ the shown one's, at most.</summary>
    public decimal LongerExpiryCostFactor { get; }

    /// <summary>Change «hedge-cost-and-wording» D3 (OQ-541): floor ≥ 97% of today's price counts as a locked price.</summary>
    public const decimal DefaultLockedFloorRatio = 0.97m;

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

    /// <summary>D3: effective floor ÷ today's price at or above which the hedge locks the price until expiry.</summary>
    public decimal LockedFloorRatio { get; }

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

/// <summary>
/// The economic figures of one hedge at expiry (D1) and its verdict (D2). Change «hedge-cost-and-wording»: the verdict
/// judges protection only (G1, G2, G4) and <see cref="CostLevel"/> judges price (G3); <see cref="UpsideBreakevenPriceRial"/>
/// is the price at expiry where the whole position (shares + puts) breaks even against today; <see cref="PriceLocked"/>
/// when the floor is at least <see cref="HedgeEffectivenessPolicy.LockedFloorRatio"/> of today's price;
/// <see cref="FairPremiumRatio"/> is the puts' asks ÷ their reference value, null without market inputs.
/// </summary>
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
    HedgeCashBreakdown IfUnchanged,
    HedgeCostLevel CostLevel = HedgeCostLevel.Reasonable,
    decimal? UpsideBreakevenPriceRial = null,
    bool PriceLocked = false,
    decimal? FairPremiumRatio = null,
    decimal ExerciseFloorRial = 0,
    decimal TimeValueRial = 0,
    decimal? ImpliedVolatility = null);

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
        HedgeEffectivenessPolicy policy,
        HedgeMarketReference? market = null)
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

        // Change «hedge-cost-and-wording» D1 (OQ-539): protection (G1, G2, G4) and price (G3) are judged apart.
        var shortfalls = new List<HedgeShortfall>();
        if (coverage < policy.MinimumCoverage) shortfalls.Add(HedgeShortfall.Illiquid);
        if (spot == 0 || floor / spot < policy.MinimumFloorRatio) shortfalls.Add(HedgeShortfall.FarStrike);
        if (stress < policy.MinimumStressReduction) shortfalls.Add(HedgeShortfall.WeakEffect);
        var costLevel = annual > policy.VeryHighAnnualCost ? HedgeCostLevel.VeryHigh
            : annual > policy.MaximumAnnualCost ? HedgeCostLevel.High
            : HedgeCostLevel.Reasonable;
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
            ifUnchanged,
            costLevel,
            UpsideBreakevenPrice(q, spot, legs, costs),
            spot > 0 && covered > 0 && ExerciseFloor(legs, costs) / spot >= policy.LockedFloorRatio,
            market is null ? null : FairPremiumRatio(spot, daysToExpiry, legs, market),
            ExerciseFloor(legs, costs),
            TimeValue(spot, legs),
            market is null ? null : ImpliedVolatility(spot, daysToExpiry, legs, market));
    }

    /// <summary>
    /// Change «hedge-profiles-and-explainability»: Σ max(0, ask − max(0, strike − spot)) × shares, the part of the premium
    /// above the intrinsic value at today's price. A European put may trade below its intrinsic value; that leg adds 0.
    /// </summary>
    public static decimal TimeValue(decimal spot, IReadOnlyList<HedgeAssessedLeg> legs)
    {
        ArgumentNullException.ThrowIfNull(legs);
        return legs.Sum(leg => Math.Max(0, leg.AskRial - Math.Max(0, leg.StrikeRial - spot)) * leg.ContractSize * leg.Contracts);
    }

    /// <summary>
    /// The implied volatility of the plan's asks: premium-weighted over the legs, with the rate convention of
    /// <see cref="FairPremiumRatio"/>; null when any leg has no solution (ask outside the no-arbitrage bounds, &lt; 1 day).
    /// </summary>
    public static decimal? ImpliedVolatility(decimal spot, int daysToExpiry, IReadOnlyList<HedgeAssessedLeg> legs, HedgeMarketReference market)
    {
        ArgumentNullException.ThrowIfNull(legs);
        ArgumentNullException.ThrowIfNull(market);
        if (spot <= 0 || daysToExpiry < 1 || legs.Count == 0)
        {
            return null;
        }

        var years = PricingConventions.YearsFromCalendarDays(daysToExpiry);
        var rate = PricingConventions.ContinuousRateFromAnnualEffective((double)market.RiskFreeAnnualRate);
        decimal weighted = 0, weights = 0;
        foreach (var leg in legs)
        {
            var result = ImpliedVolatilitySolver.Solve(OptionRight.Put, leg.AskRial, (double)spot, leg.StrikeRial, years, rate);
            if (result.Volatility is not { } volatility || !double.IsFinite(volatility))
            {
                return null;
            }

            var premium = (decimal)leg.AskRial * leg.ContractSize * leg.Contracts;
            weighted += (decimal)volatility * premium;
            weights += premium;
        }

        return weights <= 0 ? null : weighted / weights;
    }

    /// <summary>
    /// D3 (OQ-541): the covered-share weighted exercise floor K·(1 − f_e − τ), before the premium. At or above today's price
    /// the covered part's loss is the same in every drop and the position gains only above it: the price is locked. (The
    /// «کف قیمت مؤثر» of the answer is net of the premium and would never show this.)
    /// </summary>
    public static decimal ExerciseFloor(IReadOnlyList<HedgeAssessedLeg> legs, OptionTradingCosts costs)
    {
        ArgumentNullException.ThrowIfNull(legs);
        ArgumentNullException.ThrowIfNull(costs);
        var covered = legs.Sum(leg => (decimal)leg.ContractSize * leg.Contracts);
        return covered == 0 ? 0 : legs.Sum(leg => costs.PutFloor(leg.StrikeRial) * leg.ContractSize * leg.Contracts) / covered;
    }

    /// <summary>
    /// D3: the lowest price at expiry at which shares + puts make no loss against today's price. The whole position's
    /// P&amp;L, q·(S − spot) + Σ shares·max(0, F − S) − paid with the floor F of <see cref="BreakevenPrice"/>, is piecewise
    /// linear and non-decreasing (covered ≤ q), so the root is found on the segment where it changes sign.
    /// </summary>
    public static decimal? UpsideBreakevenPrice(long holdingShares, decimal spot, IReadOnlyList<HedgeAssessedLeg> legs, OptionTradingCosts costs)
    {
        ArgumentNullException.ThrowIfNull(legs);
        ArgumentNullException.ThrowIfNull(costs);
        // The engine never covers more than the holding (OQ-402); beyond it the P&L is not monotone and has no single root.
        if (holdingShares <= 0 || legs.Sum(leg => leg.ContractSize * leg.Contracts) > holdingShares)
        {
            return null;
        }

        var paid = legs.Sum(leg => costs.PremiumPaid(leg.AskRial) * leg.ContractSize * leg.Contracts);
        var floors = legs
            .Select(leg => (Floor: costs.PutFloor(leg.StrikeRial), Shares: (decimal)leg.ContractSize * leg.Contracts))
            .Where(leg => leg.Floor > 0)
            .ToList();
        decimal At(decimal price) =>
            (holdingShares * (price - spot)) + floors.Sum(leg => leg.Shares * Math.Max(0, leg.Floor - price)) - paid;

        var breakpoints = floors.Select(leg => leg.Floor).Append(0m).Distinct().Order().ToList();
        if (At(0) >= 0)
        {
            return 0;
        }

        for (var index = 0; index < breakpoints.Count; index++)
        {
            var low = breakpoints[index];
            // Slope above `low` up to the next breakpoint: q minus the shares of floors still above the price.
            var slope = holdingShares - floors.Where(leg => leg.Floor > low).Sum(leg => leg.Shares);
            var atLow = At(low);
            if (slope <= 0)
            {
                continue;
            }

            var root = low - (atLow / slope);
            var high = index + 1 < breakpoints.Count ? breakpoints[index + 1] : decimal.MaxValue;
            if (root <= high)
            {
                return root;
            }
        }

        return null;
    }

    /// <summary>
    /// D2 (OQ-540): Σ ask × shares ÷ Σ BSM put value × shares at today's price, the 90-day volatility and the rate (no
    /// dividend yield, as Feature 168); null when the reference value cannot be computed.
    /// </summary>
    public static decimal? FairPremiumRatio(decimal spot, int daysToExpiry, IReadOnlyList<HedgeAssessedLeg> legs, HedgeMarketReference market)
    {
        ArgumentNullException.ThrowIfNull(legs);
        ArgumentNullException.ThrowIfNull(market);
        if (spot <= 0 || daysToExpiry < 1)
        {
            return null;
        }

        var years = PricingConventions.YearsFromCalendarDays(daysToExpiry);
        var rate = PricingConventions.ContinuousRateFromAnnualEffective((double)market.RiskFreeAnnualRate);
        decimal asks = 0, fair = 0;
        foreach (var leg in legs)
        {
            if (PricingInputs.TryCreate((double)spot, leg.StrikeRial, years, (double)market.Volatility, rate, 0, out var pricing) != PricingInputsRejection.None)
            {
                return null;
            }

            var value = BlackScholesMerton.Price(OptionRight.Put, pricing!);
            if (!double.IsFinite(value))
            {
                return null;
            }

            var shares = (decimal)leg.ContractSize * leg.Contracts;
            asks += leg.AskRial * shares;
            fair += (decimal)value * shares;
        }

        return fair <= 0 ? null : asks / fair;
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
