using FinancialCopilot.Domain.Financial.Options.Analytics;

namespace FinancialCopilot.Domain.Financial.Options.Hedging;

/// <summary>
/// Exact integer scaling of the hedge optimizer (Feature 188, design B.4.2). Every fee rate is a decimal with at most
/// <see cref="MaxRateDecimals"/> places, so multiplying by <see cref="Unit"/> = 10^d (d = the largest number of decimals
/// among the rates) turns every per-contract benefit and cost into an integer. Prices are whole rial. Inputs outside the
/// validated ranges are rejected; arithmetic is checked and never wraps.
/// </summary>
public sealed class HedgeScale
{
    /// <summary>Largest number of decimal places accepted in a fee rate.</summary>
    public const int MaxRateDecimals = 6;

    /// <summary>Largest accepted price per share, in rial.</summary>
    public const long MaxPriceRial = 10_000_000_000L;

    /// <summary>Largest accepted contract size, in shares.</summary>
    public const long MaxContractSize = 1_000_000L;

    /// <summary>Largest accepted depth of one book level, in contracts.</summary>
    public const long MaxDepthContracts = 100_000_000L;

    /// <summary>Largest accepted holding, in shares.</summary>
    public const long MaxHoldingShares = 10_000_000_000_000L;

    private readonly long _exercise;
    private readonly long _transferTax;
    private readonly long _trade;

    private HedgeScale(int decimals, long unit, long trade, long exercise, long transferTax)
    {
        Decimals = decimals;
        Unit = unit;
        _trade = trade;
        _exercise = exercise;
        _transferTax = transferTax;
    }

    /// <summary>d: decimals of the scale.</summary>
    public int Decimals { get; }

    /// <summary>10^d: one rial in scaled units.</summary>
    public long Unit { get; }

    /// <summary>Builds the scale of the given costs; rejects negative rates, rates of 1 or more, and over 6 decimals.</summary>
    public static HedgeScale For(OptionTradingCosts costs)
    {
        ArgumentNullException.ThrowIfNull(costs);
        var decimals = Math.Max(DecimalsOf(costs.TradeRate), Math.Max(DecimalsOf(costs.ExerciseRate), DecimalsOf(costs.TransferTaxAtExercise)));
        var unit = Pow10(decimals);
        var trade = ScaleRate(costs.TradeRate, unit, nameof(costs.TradeRate));
        var exercise = ScaleRate(costs.ExerciseRate, unit, nameof(costs.ExerciseRate));
        var tax = ScaleRate(costs.TransferTaxAtExercise, unit, nameof(costs.TransferTaxAtExercise));
        if (exercise + tax >= unit)
        {
            throw new ArgumentOutOfRangeException(nameof(costs), "Exercise fee plus transfer tax must be below 1.");
        }

        return new HedgeScale(decimals, unit, trade, exercise, tax);
    }

    /// <summary>Per-share net floor F = K(1 − f_e − τ), scaled.</summary>
    public Int128 FloorPerShare(long strikeRial)
    {
        RequirePrice(strikeRial, nameof(strikeRial));
        return checked((Int128)strikeRial * (Unit - _exercise - _transferTax));
    }

    /// <summary>Per-share premium paid p(1 + f_t), scaled.</summary>
    public Int128 PremiumPaidPerShare(long askRial)
    {
        RequirePrice(askRial, nameof(askRial));
        return checked((Int128)askRial * (Unit + _trade));
    }

    /// <summary>Q × X in scaled units: the value of the holding at baseline price X (the zero-loss target).</summary>
    public Int128 HoldingValue(long shares, long priceRial)
    {
        RequireShares(shares);
        RequirePrice(priceRial, nameof(priceRial));
        return checked((Int128)shares * priceRial * Unit);
    }

    /// <summary>An amount of whole rial in scaled units.</summary>
    public Int128 FromRial(long rial)
    {
        if (rial < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(rial), "An amount must not be negative.");
        }

        return checked((Int128)rial * Unit);
    }

    /// <summary>A scaled value back to rial, exactly (decimal holds up to 28 digits).</summary>
    public decimal ToRial(Int128 scaled) => (decimal)scaled / Unit;

    /// <summary>A scaled non-negative gap to whole rial, rounded up so that a shown gap is never smaller than the true one.</summary>
    public long ToRialCeiling(Int128 scaled)
    {
        if (scaled <= 0)
        {
            return 0;
        }

        return (long)((scaled + Unit - 1) / Unit);
    }

    internal static void RequireShares(long shares)
    {
        if (shares < 0 || shares > MaxHoldingShares)
        {
            throw new ArgumentOutOfRangeException(nameof(shares), "The holding is outside the accepted range.");
        }
    }

    internal static void RequirePrice(long rial, string name)
    {
        if (rial <= 0 || rial > MaxPriceRial)
        {
            throw new ArgumentOutOfRangeException(name, "A price must be a positive whole number of rial within range.");
        }
    }

    private static long ScaleRate(decimal rate, long unit, string name)
    {
        if (rate < 0 || rate >= 1)
        {
            throw new ArgumentOutOfRangeException(name, "A fee rate must be in [0, 1).");
        }

        var scaled = rate * unit;
        if (scaled != decimal.Truncate(scaled))
        {
            throw new ArgumentOutOfRangeException(name, "A fee rate has more decimals than the scale.");
        }

        return (long)scaled;
    }

    private static int DecimalsOf(decimal rate)
    {
        // Normalise trailing zeros: 0.0010m has scale 4 but only 3 significant decimals.
        var normalised = rate / 1.000000000000000000000000000000000m;
        var decimals = (decimal.GetBits(normalised)[3] >> 16) & 0xFF;
        if (decimals > MaxRateDecimals)
        {
            throw new ArgumentOutOfRangeException(nameof(rate), $"A fee rate may have at most {MaxRateDecimals} decimals.");
        }

        return decimals;
    }

    private static long Pow10(int decimals)
    {
        long value = 1;
        for (var i = 0; i < decimals; i++)
        {
            value *= 10;
        }

        return value;
    }
}
