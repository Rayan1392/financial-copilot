using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.Domain.Financial.Options.Analytics;

/// <summary>The share leg of a strategy: shares held and their entry price per share (Feature 188 design B.6).</summary>
public sealed record StrategyShareLeg(long Shares, decimal EntryPrice);

/// <summary>
/// One option leg of a strategy: a contract bought (<see cref="OptionStance.Long"/>) or written
/// (<see cref="OptionStance.Short"/>) at an entry premium per share. Several legs of one contract (for example one per
/// book level) are allowed; the quantity of a leg is independent of the share leg.
/// </summary>
public sealed record StrategyOptionLeg(
    string ContractSymbol,
    ListedOptionTerms Terms,
    OptionStance Stance,
    long Contracts,
    decimal EntryPremium)
{
    public int Sign => Stance == OptionStance.Long ? 1 : -1;

    public decimal Shares => (decimal)Terms.ContractSize * Contracts;
}

/// <summary>
/// A strategy on one underlying (design B.6): an optional share leg plus any number of option legs. There is no leg
/// limit; the engine is linear in the number of legs. Collars and conversions fit; a short call needs covering shares
/// until writer margin is modelled (OQ-201).
/// </summary>
public sealed class StrategyPosition
{
    private StrategyPosition(StrategyShareLeg? shareLeg, IReadOnlyList<StrategyOptionLeg> legs)
    {
        ShareLeg = shareLeg;
        Legs = legs;
    }

    public StrategyShareLeg? ShareLeg { get; }

    public IReadOnlyList<StrategyOptionLeg> Legs { get; }

    /// <summary>Scenario dates end at the earliest leg expiry; null for a share-only position.</summary>
    public DateOnly? EarliestExpiry => Legs.Count == 0 ? null : Legs.Min(leg => leg.Terms.ExpiryDate);

    public static StrategyPosition Create(StrategyShareLeg? shareLeg, IEnumerable<StrategyOptionLeg> legs)
    {
        ArgumentNullException.ThrowIfNull(legs);
        var list = legs.ToList();
        if (shareLeg is not null && (shareLeg.Shares < 0 || shareLeg.EntryPrice <= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(shareLeg), "The share leg needs shares ≥ 0 and a positive entry price.");
        }

        foreach (var leg in list)
        {
            ArgumentNullException.ThrowIfNull(leg);
            if (leg.Stance == OptionStance.Covered)
            {
                throw new ArgumentException("A covered call is a share leg plus a short call leg.", nameof(legs));
            }

            if (leg.Contracts <= 0 || leg.EntryPremium <= 0 || leg.Terms.Strike <= 0 || leg.Terms.ContractSize < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(legs), "A leg needs contracts, a premium, a strike and a size.");
            }
        }

        if (shareLeg is null && list.Count == 0)
        {
            throw new ArgumentException("A strategy needs at least one leg.", nameof(legs));
        }

        return new StrategyPosition(shareLeg, list);
    }
}

/// <summary>One node of a strategy scenario: the P&amp;L in rial at an underlying change and a day offset.</summary>
/// <param name="IsModelValue">True before the earliest expiry: option legs at Black–Scholes–Merton values, not tradable prices.</param>
public sealed record StrategyScenarioNode(double Move, int DayOffset, decimal UnderlyingPrice, double ProfitLoss, bool IsModelValue);

/// <summary>
/// Evaluates strategies (Feature 171's rules generalized to several legs, design B.6). At expiry the holder of an option
/// requests exercise when it pays after its exercise costs (OQ-237): call S − K − f_e K &gt; 0, put K − S − f_e K − τK &gt; 0;
/// the delivering side pays the transfer tax (OQ-213). Before expiry, option legs are valued with BSM and labelled model
/// values; they are not tradable prices.
/// </summary>
public static class StrategyScenarioCalculator
{
    /// <summary>The strategy's P&amp;L in rial at expiry for an underlying price, exactly (decimal arithmetic).</summary>
    public static decimal ProfitLossAtExpiry(StrategyPosition position, OptionTradingCosts costs, decimal priceAtExpiry)
    {
        ArgumentNullException.ThrowIfNull(position);
        ArgumentNullException.ThrowIfNull(costs);
        decimal total = position.ShareLeg is { } share ? (priceAtExpiry - share.EntryPrice) * share.Shares : 0;
        foreach (var leg in position.Legs)
        {
            total += LegAtExpiry(leg, costs, priceAtExpiry) * leg.Shares;
        }

        return total;
    }

    /// <summary>
    /// The grid of P&amp;L at underlying changes and day offsets from the valuation date (offsets past the earliest expiry
    /// are dropped). <paramref name="volatility"/> gives σ per leg; <paramref name="continuousRate"/> is needed before expiry.
    /// </summary>
    public static IReadOnlyList<StrategyScenarioNode> Evaluate(
        StrategyPosition position,
        OptionTradingCosts costs,
        decimal spot,
        DateOnly valuationDate,
        IReadOnlyList<double> moves,
        IReadOnlyList<int> dayOffsets,
        double? continuousRate,
        Func<StrategyOptionLeg, double> volatility)
    {
        ArgumentNullException.ThrowIfNull(position);
        ArgumentNullException.ThrowIfNull(volatility);
        if (spot <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(spot), "The underlying price must be positive.");
        }

        var lastDay = position.EarliestExpiry is { } expiry ? expiry.DayNumber - valuationDate.DayNumber : 0;
        var nodes = new List<StrategyScenarioNode>();
        foreach (var offset in dayOffsets.Where(offset => offset >= 0 && offset <= lastDay).Distinct().Order())
        {
            foreach (var move in moves)
            {
                var price = spot * (decimal)(1 + move);
                var date = valuationDate.AddDays(offset);
                var isModel = position.Legs.Any(leg => leg.Terms.ExpiryDate > date);
                var profitLoss = ProfitLossOn(position, costs, price, date, continuousRate, volatility);
                nodes.Add(new StrategyScenarioNode(move, offset, price, (double)profitLoss, isModel));
            }
        }

        return nodes;
    }

    private static decimal ProfitLossOn(
        StrategyPosition position, OptionTradingCosts costs, decimal price, DateOnly date, double? continuousRate, Func<StrategyOptionLeg, double> volatility)
    {
        decimal total = position.ShareLeg is { } share ? (price - share.EntryPrice) * share.Shares : 0;
        var trade = costs.TradeRate;
        foreach (var leg in position.Legs)
        {
            var daysLeft = leg.Terms.ExpiryDate.DayNumber - date.DayNumber;
            if (daysLeft <= 0)
            {
                total += LegAtExpiry(leg, costs, price) * leg.Shares;
                continue;
            }

            var rate = continuousRate ?? throw new ArgumentException("A valuation before expiry needs a risk-free rate.", nameof(continuousRate));
            var pricing = PricingInputs.Create((double)price, (double)leg.Terms.Strike, PricingConventions.YearsFromCalendarDays(daysLeft), volatility(leg), rate);
            var value = (decimal)BlackScholesMerton.Price(leg.Terms.Right, pricing);

            // Closed at the model value: both the entry and the exit pay the trade fee (Feature 171).
            total += ((leg.Sign * (value - leg.EntryPremium)) - (trade * leg.EntryPremium) - (trade * value)) * leg.Shares;
        }

        return total;
    }

    private static decimal LegAtExpiry(StrategyOptionLeg leg, OptionTradingCosts costs, decimal price)
    {
        var strike = leg.Terms.Strike;
        var entry = (leg.Sign * -leg.EntryPremium) - (costs.TradeRate * leg.EntryPremium);
        var exerciseCost = costs.ExerciseRate * strike;
        var tax = costs.TransferTaxAtExercise * strike;
        var isCall = leg.Terms.Right == OptionRight.Call;
        var exercised = isCall ? price - strike - exerciseCost > 0 : strike - price - exerciseCost - tax > 0;
        if (!exercised)
        {
            return entry;
        }

        var payoff = isCall ? price - strike : strike - price;
        var holderCosts = exerciseCost + (isCall ? 0 : tax);
        var writerCosts = exerciseCost + (isCall ? tax : 0);
        return entry + (leg.Stance == OptionStance.Long ? payoff - holderCosts : -payoff - writerCosts);
    }
}
