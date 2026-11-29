using System;
using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.Domain.Financial.Options.Analytics;

/// <summary>Which side of one option a position takes (Feature 171, OQ-200).</summary>
public enum OptionStance
{
    /// <summary>The holder: bought the contract.</summary>
    Long,

    /// <summary>The writer: sold the contract.</summary>
    Short,

    /// <summary>A covered call: one share per contract unit held plus the call written on it.</summary>
    Covered
}

/// <summary>
/// One option position: the stance, the contract's right, the number of contracts and the entry prices per share.
/// Validated at construction.
/// </summary>
public sealed record OptionPosition
{
    private OptionPosition(OptionStance stance, OptionRight right, int quantity, double entryPremium, double? shareEntryPrice)
    {
        Stance = stance;
        Right = right;
        Quantity = quantity;
        EntryPremium = entryPremium;
        ShareEntryPrice = shareEntryPrice;
    }

    public OptionStance Stance { get; }

    public OptionRight Right { get; }

    /// <summary>Contracts in the position, 1–100,000.</summary>
    public int Quantity { get; }

    /// <summary>The premium paid (long) or received (short, covered) per share.</summary>
    public double EntryPremium { get; }

    /// <summary>The share's entry price of a covered call; null otherwise.</summary>
    public double? ShareEntryPrice { get; }

    /// <summary>+1 for the holder, −1 for the writer (a covered call writes the call).</summary>
    public int OptionSign => Stance == OptionStance.Long ? 1 : -1;

    public static OptionPosition Create(
        OptionStance stance, OptionRight right, int quantity, double entryPremium, double? shareEntryPrice = null)
    {
        if (quantity is < 1 or > ContractAnalyticsCalculator.MaxQuantity)
            throw new ArgumentOutOfRangeException(nameof(quantity), "The quantity must be 1–100,000.");
        if (!(entryPremium > 0) || !double.IsFinite(entryPremium))
            throw new ArgumentOutOfRangeException(nameof(entryPremium), "The entry premium must be positive.");
        if (stance == OptionStance.Covered)
        {
            if (right != OptionRight.Call)
                throw new ArgumentException("A covered position writes a call.", nameof(right));
            if (shareEntryPrice is not { } share || !(share > 0) || !double.IsFinite(share))
                throw new ArgumentOutOfRangeException(nameof(shareEntryPrice), "A covered call needs the share's entry price.");
            return new OptionPosition(stance, right, quantity, entryPremium, share);
        }

        return new OptionPosition(stance, right, quantity, entryPremium, null);
    }
}

/// <summary>Why a set of scenario axes was refused.</summary>
public enum ScenarioAxesRejection
{
    None,

    /// <summary>An underlying change beyond ±50%.</summary>
    MoveOutOfRange,

    /// <summary>More than 21 underlying changes.</summary>
    TooManyMoves,

    /// <summary>A negative number of days.</summary>
    NegativeDays,

    /// <summary>More than 3 requested day counts (today and expiry are always present; at most 5 dates).</summary>
    TooManyDates,

    /// <summary>A volatility shift beyond ±50 points.</summary>
    ShiftOutOfRange,

    /// <summary>More than 5 volatility shifts.</summary>
    TooManyShifts
}

/// <summary>
/// The three axes of a scenario grid (Feature 171, requirement 3): underlying changes (fractions), valuation day
/// offsets (calendar days from the valuation date; the last one is expiry) and volatility shifts (points). A
/// requested change or shift is added to the defaults; requested day counts replace the default +7 and +14.
/// </summary>
public sealed record ScenarioAxes
{
    public const double MaxAbsoluteMove = 0.5;
    public const int MaxMoves = 21;
    public const int MaxDates = 5;
    public const int MaxRequestedDays = MaxDates - 2;
    public const double MaxAbsoluteShiftPoints = 50;
    public const int MaxShifts = 5;

    /// <summary>−30% … +30% in 5% steps (13 points).</summary>
    public static readonly IReadOnlyList<double> DefaultMoves =
        Enumerable.Range(-6, 13).Select(step => Math.Round(step * 0.05, 4)).ToArray();

    public static readonly IReadOnlyList<int> DefaultDayOffsets = [7, 14];

    public static readonly IReadOnlyList<double> DefaultShiftPoints = [-10, 0, 10];

    private ScenarioAxes(int daysToExpiry, IReadOnlyList<double> moves, IReadOnlyList<int> dayOffsets, IReadOnlyList<double> shifts)
    {
        DaysToExpiry = daysToExpiry;
        Moves = moves;
        DayOffsets = dayOffsets;
        VolatilityShiftPoints = shifts;
    }

    public int DaysToExpiry { get; }

    /// <summary>Underlying changes as fractions (0.10 = +10%), ascending.</summary>
    public IReadOnlyList<double> Moves { get; }

    /// <summary>Calendar days from the valuation date, ascending: 0 first, <see cref="DaysToExpiry"/> last.</summary>
    public IReadOnlyList<int> DayOffsets { get; }

    /// <summary>Volatility shifts in points (10 = +10 volatility points), ascending.</summary>
    public IReadOnlyList<double> VolatilityShiftPoints { get; }

    public static ScenarioAxesRejection TryCreate(
        int daysToExpiry,
        IReadOnlyCollection<double>? requestedMoves,
        IReadOnlyCollection<int>? requestedDays,
        IReadOnlyCollection<double>? requestedShiftPoints,
        out ScenarioAxes? axes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(daysToExpiry);
        axes = null;

        requestedMoves ??= [];
        if (requestedMoves.Any(move => !double.IsFinite(move) || Math.Abs(move) > MaxAbsoluteMove + 1e-12))
            return ScenarioAxesRejection.MoveOutOfRange;
        var moves = DefaultMoves.Concat(requestedMoves.Select(move => Math.Round(move, 4))).Distinct().Order().ToArray();
        if (moves.Length > MaxMoves) return ScenarioAxesRejection.TooManyMoves;

        requestedDays ??= [];
        if (requestedDays.Any(day => day < 0)) return ScenarioAxesRejection.NegativeDays;
        if (requestedDays.Distinct().Count() > MaxRequestedDays) return ScenarioAxesRejection.TooManyDates;
        var middle = (requestedDays.Count > 0 ? requestedDays : DefaultDayOffsets)
            .Where(day => day > 0 && day < daysToExpiry);
        var offsets = new[] { 0, daysToExpiry }.Concat(middle).Distinct().Order().ToArray();

        requestedShiftPoints ??= [];
        if (requestedShiftPoints.Any(shift => !double.IsFinite(shift) || Math.Abs(shift) > MaxAbsoluteShiftPoints + 1e-12))
            return ScenarioAxesRejection.ShiftOutOfRange;
        var shifts = DefaultShiftPoints.Concat(requestedShiftPoints.Select(shift => Math.Round(shift, 2))).Distinct().Order().ToArray();
        if (shifts.Length > MaxShifts) return ScenarioAxesRejection.TooManyShifts;

        axes = new ScenarioAxes(daysToExpiry, moves, offsets, shifts);
        return ScenarioAxesRejection.None;
    }
}

/// <summary>Everything one scenario grid is computed from. The valuation date is an input, never a clock.</summary>
/// <param name="ContinuousRate">ln(1 + annual rate); required when a valuation date is before expiry.</param>
/// <param name="Volatility">σ at the valuation date (the IV at the basis, else the model's HV; OQ-209).</param>
/// <param name="Band">The underlying's latest stored price band; null when none (days-to-reach is then omitted).</param>
public sealed record OptionScenarioInputs(
    ListedOptionTerms Contract,
    decimal UnderlyingPrice,
    DateOnly ValuationDate,
    double? ContinuousRate,
    double Volatility,
    OptionPosition Position,
    OptionTradingCosts Costs,
    ScenarioAxes Axes,
    DailyPriceBand? Band);

/// <summary>
/// One grid node: the position's value and P&amp;L for one underlying change, day offset and volatility shift.
/// </summary>
/// <param name="OptionValue">The option's value per share: BSM before expiry, the payoff at expiry.</param>
/// <param name="ProfitLoss">The position's P&amp;L in rial, after fees.</param>
/// <param name="Exercised">At expiry: the holder exercises; before expiry always false.</param>
public sealed record ScenarioNode(
    double Move,
    int DayOffset,
    double VolatilityShiftPoints,
    double UnderlyingPrice,
    double OptionValue,
    double ProfitLoss,
    bool Exercised);

/// <summary>The minimum number of trading days an underlying change needs under the daily price band.</summary>
public sealed record ScenarioMoveReach(double Move, int TradingDays);

/// <summary>The scenario grid and its summary figures (Feature 171, requirements 5–7).</summary>
/// <param name="BreakEvens">Underlying prices at expiry where the P&amp;L after fees is zero, ascending.</param>
/// <param name="BandWidth">The band width b = (U − L) ÷ (U + L); null when no band is stored.</param>
/// <param name="DaysToReach">Per grid move; empty when no band is stored.</param>
public sealed record OptionScenarioResult(
    int DaysToExpiry,
    double Volatility,
    IReadOnlyList<ScenarioNode> Nodes,
    IReadOnlyList<double> BreakEvens,
    ScenarioNode Minimum,
    ScenarioNode Maximum,
    double? BandWidth,
    IReadOnlyList<ScenarioMoveReach> DaysToReach);

/// <summary>
/// The P&amp;L of one option position (Feature 171) on the Feature 169 kernel: full Black–Scholes–Merton revaluation
/// before expiry, the payoff at expiry, with Feature 168's fees and the writer's fees of OQ-213 (exercise fee on the
/// strike; the side that delivers the share pays the transfer tax). The share leg of a covered call has no trading
/// fee (OQ-214). Pure and deterministic.
/// </summary>
public static class OptionScenarioCalculator
{
    /// <summary>σ + Δσ is never below 1%.</summary>
    public const double VolatilityFloor = 0.01;

    public static OptionScenarioResult Calculate(OptionScenarioInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var contract = inputs.Contract;
        if (inputs.UnderlyingPrice <= 0) throw new ArgumentOutOfRangeException(nameof(inputs), "The underlying price must be positive.");
        if (contract.Strike <= 0) throw new ArgumentOutOfRangeException(nameof(inputs), "The strike must be positive.");
        if (contract.ContractSize < 1) throw new ArgumentOutOfRangeException(nameof(inputs), "The contract size must be at least 1.");
        if (inputs.Position.Right != contract.Right) throw new ArgumentException("The position's right differs from the contract's.", nameof(inputs));
        if (!(inputs.Volatility > 0) || !double.IsFinite(inputs.Volatility)) throw new ArgumentOutOfRangeException(nameof(inputs), "The volatility must be positive.");
        var days = contract.ExpiryDate.DayNumber - inputs.ValuationDate.DayNumber;
        if (days != inputs.Axes.DaysToExpiry) throw new ArgumentException("The axes were built for another expiry.", nameof(inputs));
        if (days > 0 && !(inputs.ContinuousRate is { } rate && double.IsFinite(rate)))
            throw new ArgumentException("A valuation before expiry needs a finite risk-free rate.", nameof(inputs));

        var spot = (double)inputs.UnderlyingPrice;
        var payoff = new ExpiryProfitLoss(inputs.Position, (double)contract.Strike, inputs.Costs, contract.ContractSize);
        var nodes = new List<ScenarioNode>(inputs.Axes.Moves.Count * inputs.Axes.DayOffsets.Count * inputs.Axes.VolatilityShiftPoints.Count);
        foreach (var shift in inputs.Axes.VolatilityShiftPoints)
        {
            var sigma = Math.Max(inputs.Volatility + shift / 100.0, VolatilityFloor);
            foreach (var offset in inputs.Axes.DayOffsets)
            {
                foreach (var move in inputs.Axes.Moves)
                {
                    var price = spot * (1 + move);
                    nodes.Add(offset >= days
                        ? payoff.Node(move, offset, shift, price)
                        : BeforeExpiry(inputs, payoff, move, offset, shift, price, days - offset, sigma));
                }
            }
        }

        var bandWidth = inputs.Band is { } band && band.UpperLimit > 0 && band.LowerLimit > 0 && band.UpperLimit > band.LowerLimit
            ? (double)((band.UpperLimit - band.LowerLimit) / (band.UpperLimit + band.LowerLimit))
            : (double?)null;
        var reach = bandWidth is { } b
            ? inputs.Axes.Moves.Select(move => new ScenarioMoveReach(move, TradingDaysToReach(move, b))).ToArray()
            : [];

        return new OptionScenarioResult(
            days,
            inputs.Volatility,
            nodes,
            payoff.BreakEvens(),
            nodes.MinBy(node => node.ProfitLoss)!,
            nodes.MaxBy(node => node.ProfitLoss)!,
            bandWidth,
            reach);
    }

    /// <summary>
    /// Minimum trading days for a change x under a daily band b (design 169 §3): ⌈ln(1 + x) ÷ ln(1 + b)⌉ for a rise,
    /// ⌈ln(1 + x) ÷ ln(1 − b)⌉ for a fall, 0 for no change.
    /// </summary>
    public static int TradingDaysToReach(double move, double bandWidth)
    {
        if (!(bandWidth is > 0 and < 1)) throw new ArgumentOutOfRangeException(nameof(bandWidth));
        if (!(move > -1)) throw new ArgumentOutOfRangeException(nameof(move));
        if (Math.Abs(move) < 1e-12) return 0;
        var sessions = move > 0
            ? Math.Log(1 + move) / Math.Log(1 + bandWidth)
            : Math.Log(1 + move) / Math.Log(1 - bandWidth);
        return (int)Math.Ceiling(sessions - 1e-9);
    }

    private static ScenarioNode BeforeExpiry(
        OptionScenarioInputs inputs, ExpiryProfitLoss payoff, double move, int offset, double shift, double price, int daysLeft, double sigma)
    {
        var contract = inputs.Contract;
        var pricing = PricingInputs.Create(price, (double)contract.Strike, PricingConventions.YearsFromCalendarDays(daysLeft), sigma, inputs.ContinuousRate!.Value);
        var value = BlackScholesMerton.Price(contract.Right, pricing);
        var position = inputs.Position;
        var trade = (double)inputs.Costs.TradeRate;
        // The position is closed at the model value: the holder sells it, the writer buys it back; both pay the trade
        // fee on the entry premium and on the exit value.
        var perShare = position.OptionSign * (value - position.EntryPremium)
                       - trade * position.EntryPremium
                       - trade * value
                       + payoff.ShareLeg(price);
        return new ScenarioNode(move, offset, shift, price, value, perShare * payoff.Shares, false);
    }

    /// <summary>
    /// The P&amp;L at expiry as a function of the underlying price. The holder exercises when exercising pays after its
    /// exercise costs (call: S − K − exercise fee; put: K − S − exercise fee − transfer tax); otherwise the contract
    /// lapses and no exercise cost is paid. It is linear on each side of that threshold, which gives the break-evens.
    /// </summary>
    private sealed class ExpiryProfitLoss(OptionPosition position, double strike, OptionTradingCosts costs, int contractSize)
    {
        private readonly double trade = (double)costs.TradeRate;
        private readonly double exercise = (double)costs.ExerciseRate;
        private readonly double tax = (double)costs.TransferTaxAtExercise;

        public double Shares { get; } = (double)contractSize * position.Quantity;

        /// <summary>The underlying price at which the holder starts (call) or stops (put) exercising.</summary>
        private double Threshold => position.Right == OptionRight.Call
            ? strike * (1 + exercise)
            : strike * (1 - exercise - tax);

        public bool Exercised(double price) => position.Right == OptionRight.Call
            ? price - strike - exercise * strike > 0
            : strike - price - exercise * strike - tax * strike > 0;

        public double ShareLeg(double price) =>
            position.ShareEntryPrice is { } shareEntry ? price - shareEntry : 0;

        /// <summary>P&amp;L per share at expiry for an underlying price.</summary>
        public double PerShare(double price)
        {
            var exercised = Exercised(price);
            var payoff = BlackScholesMerton.Payoff(position.Right, price, strike);
            var entry = position.OptionSign * -position.EntryPremium - trade * position.EntryPremium;
            double settlement = 0;
            if (exercised)
            {
                // The holder pays the exercise fee, and the transfer tax when it delivers the share (a put); the
                // writer pays the exercise fee, and the transfer tax when it delivers the share (a call) (OQ-213).
                var holderCosts = exercise * strike + (position.Right == OptionRight.Put ? tax * strike : 0);
                var writerCosts = exercise * strike + (position.Right == OptionRight.Call ? tax * strike : 0);
                settlement = position.Stance == OptionStance.Long
                    ? payoff - holderCosts
                    : -payoff - writerCosts;
            }

            return entry + settlement + ShareLeg(price);
        }

        public ScenarioNode Node(double move, int offset, double shift, double price) =>
            new(move, offset, shift, price, BlackScholesMerton.Payoff(position.Right, price, strike), PerShare(price) * Shares, Exercised(price));

        /// <summary>Prices where the P&amp;L at expiry crosses zero: a root inside a linear piece, or a jump across the threshold.</summary>
        public IReadOnlyList<double> BreakEvens()
        {
            var threshold = Threshold;
            var roots = new List<double>();
            // Below the threshold (0, threshold) and above it (threshold, ∞): sample two inner points of each piece.
            var pieces = new[] { (Low: 0.0, High: threshold), (Low: threshold, High: double.PositiveInfinity) };
            foreach (var (low, high) in pieces)
            {
                if (!(high > low)) continue;
                var a = low + (double.IsInfinity(high) ? Math.Max(threshold, 1) * 0.5 : (high - low) * 0.25);
                var b = low + (double.IsInfinity(high) ? Math.Max(threshold, 1) * 1.5 : (high - low) * 0.75);
                var (ga, gb) = (PerShare(a), PerShare(b));
                var slope = (gb - ga) / (b - a);
                if (Math.Abs(slope) < 1e-12) continue;
                var root = a - ga / slope;
                if (root > low && root < high && root > 0) roots.Add(root);
            }

            // A jump across the threshold (the exercise costs make the P&L discontinuous there).
            if (threshold > 0)
            {
                var epsilon = threshold * 1e-9;
                var below = PerShare(threshold - epsilon);
                var above = PerShare(threshold + epsilon);
                if (below < 0 != above < 0 && Math.Abs(below) > 1e-6 && Math.Abs(above) > 1e-6
                    && !roots.Any(root => Math.Abs(root - threshold) <= threshold * 1e-6))
                    roots.Add(threshold);
            }

            return roots.Order().ToArray();
        }
    }
}
