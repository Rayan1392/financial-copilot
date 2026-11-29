using System;
using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.Domain.Financial.Options.Analytics;

/// <summary>Conditions that make a contract's figures less reliable; each is stated in the answer (Feature 170).</summary>
public enum OptionDataQualityFlag
{
    /// <summary>The underlying cannot trade on the valuation date (suspended, reserved, blocked or prohibited).</summary>
    UnderlyingHalted,

    /// <summary>No trading-state row for the underlying on the valuation date.</summary>
    UnderlyingStatusUnknown,

    ContractHalted,
    ContractStatusUnknown,

    /// <summary>The underlying's price is at its upper daily limit (a buy queue is likely).</summary>
    UnderlyingAtUpperLimit,

    /// <summary>The underlying's price is at its lower daily limit (a sell queue is likely).</summary>
    UnderlyingAtLowerLimit,

    OrderBookNotCurrent,
    OneSidedBook,
    NoOrders,

    /// <summary>The two-sided book's relative spread is above the mid limit.</summary>
    WideSpread,

    /// <summary>The contract did not trade on the underlying's trading date.</summary>
    NotTradedToday,

    /// <summary>At least one of the HV 30/60/90 windows lacks returns ("not enough history").</summary>
    HistoricalWindowIncomplete
}

/// <summary>The trading state of an instrument on a date, as far as it is known.</summary>
/// <param name="Status">Null when no state row exists for the date.</param>
/// <param name="Band">Null when the band is not known for the date.</param>
public sealed record InstrumentStateOnDate(InstrumentTradingStatus? Status, DailyPriceBand? Band);

public static class OptionDataQuality
{
    /// <summary>The flags of one contract, in a fixed order.</summary>
    public static IReadOnlyList<OptionDataQualityFlag> Flags(
        OptionPriceBasis basis,
        decimal underlyingPrice,
        InstrumentStateOnDate underlying,
        InstrumentStateOnDate contract,
        IReadOnlyList<VolatilityEstimate>? historicalVolatility = null)
    {
        ArgumentNullException.ThrowIfNull(basis);
        ArgumentNullException.ThrowIfNull(underlying);
        ArgumentNullException.ThrowIfNull(contract);
        var flags = new List<OptionDataQualityFlag>();
        AddStatus(flags, underlying.Status, OptionDataQualityFlag.UnderlyingHalted, OptionDataQualityFlag.UnderlyingStatusUnknown);
        AddStatus(flags, contract.Status, OptionDataQualityFlag.ContractHalted, OptionDataQualityFlag.ContractStatusUnknown);
        AddBand(flags, underlyingPrice, underlying.Band);
        AddBook(flags, basis);
        AddHistory(flags, historicalVolatility);
        return flags;
    }

    /// <summary>The flags of an underlying alone (volatility answer): status, band limit and HV history.</summary>
    public static IReadOnlyList<OptionDataQualityFlag> UnderlyingFlags(
        decimal underlyingPrice,
        InstrumentStateOnDate underlying,
        IReadOnlyList<VolatilityEstimate>? historicalVolatility = null)
    {
        ArgumentNullException.ThrowIfNull(underlying);
        var flags = new List<OptionDataQualityFlag>();
        AddStatus(flags, underlying.Status, OptionDataQualityFlag.UnderlyingHalted, OptionDataQualityFlag.UnderlyingStatusUnknown);
        AddBand(flags, underlyingPrice, underlying.Band);
        AddHistory(flags, historicalVolatility);
        return flags;
    }

    /// <summary>The flags of a contract alone (a row under an underlying): status and book.</summary>
    public static IReadOnlyList<OptionDataQualityFlag> ContractFlags(OptionPriceBasis basis, InstrumentStateOnDate contract)
    {
        ArgumentNullException.ThrowIfNull(basis);
        ArgumentNullException.ThrowIfNull(contract);
        var flags = new List<OptionDataQualityFlag>();
        AddStatus(flags, contract.Status, OptionDataQualityFlag.ContractHalted, OptionDataQualityFlag.ContractStatusUnknown);
        AddBook(flags, basis);
        return flags;
    }

    /// <summary>Unknown when there is no row or no code; halted when the status does not allow trading.</summary>
    private static void AddStatus(
        List<OptionDataQualityFlag> flags, InstrumentTradingStatus? status, OptionDataQualityFlag halted, OptionDataQualityFlag unknown)
    {
        if (status is null or InstrumentTradingStatus.Unknown) flags.Add(unknown);
        else if (!status.Value.IsTradable()) flags.Add(halted);
    }

    private static void AddBand(List<OptionDataQualityFlag> flags, decimal underlyingPrice, DailyPriceBand? band)
    {
        if (band is null) return;
        if (underlyingPrice >= band.UpperLimit) flags.Add(OptionDataQualityFlag.UnderlyingAtUpperLimit);
        else if (underlyingPrice <= band.LowerLimit) flags.Add(OptionDataQualityFlag.UnderlyingAtLowerLimit);
    }

    private static void AddBook(List<OptionDataQualityFlag> flags, OptionPriceBasis basis)
    {
        switch (basis.Book)
        {
            case OptionBookCondition.NotCurrent: flags.Add(OptionDataQualityFlag.OrderBookNotCurrent); break;
            case OptionBookCondition.OneSided: flags.Add(OptionDataQualityFlag.OneSidedBook); break;
            case OptionBookCondition.Empty: flags.Add(OptionDataQualityFlag.NoOrders); break;
        }

        if (basis.SpreadAboveLimit) flags.Add(OptionDataQualityFlag.WideSpread);
        if (!basis.TradedOnTradingDate) flags.Add(OptionDataQualityFlag.NotTradedToday);
    }

    private static void AddHistory(List<OptionDataQualityFlag> flags, IReadOnlyList<VolatilityEstimate>? historicalVolatility)
    {
        if (historicalVolatility is not null && historicalVolatility.Any(estimate => estimate.AnnualizedVolatility is null))
            flags.Add(OptionDataQualityFlag.HistoricalWindowIncomplete);
    }
}

/// <summary>Where a contract stands against the underlying price.</summary>
public enum OptionMoneyness
{
    InTheMoney,

    /// <summary>The underlying price is within ±2% of the strike.</summary>
    AtTheMoney,

    OutOfTheMoney
}

public static class OptionMoneynessRule
{
    /// <summary>Half-width of the at-the-money band around the strike, as a share of the strike.</summary>
    public const decimal AtTheMoneyBand = 0.02m;

    public static OptionMoneyness Of(bool isCall, decimal underlyingPrice, decimal strike)
    {
        if (strike <= 0) throw new ArgumentOutOfRangeException(nameof(strike));
        if (Math.Abs(underlyingPrice / strike - 1) <= AtTheMoneyBand) return OptionMoneyness.AtTheMoney;
        var callInTheMoney = underlyingPrice > strike;
        return isCall == callInTheMoney ? OptionMoneyness.InTheMoney : OptionMoneyness.OutOfTheMoney;
    }
}
