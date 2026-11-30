using System;

namespace FinancialCopilot.Domain.Financial.Options.Analytics;

/// <summary>Which market price a contract's implied volatility and "theoretical vs market" use (Feature 170).</summary>
public enum OptionPriceBasisKind
{
    /// <summary>(bid₁ + ask₁) ÷ 2 of a current, two-sided book whose relative spread is within the limit.</summary>
    Mid,

    /// <summary>The last trade price of the underlying's trading date.</summary>
    LastTrade,

    /// <summary>
    /// The contract's closing price of a past trading date (Feature 172 backfill): no order book of that day exists.
    /// Never chosen by <see cref="PriceBasisPolicy"/>; a backfilled snapshot row states it.
    /// </summary>
    Close,

    /// <summary>No market price: neither a usable mid nor a trade on the trading date.</summary>
    None
}

/// <summary>State of the level-1 order book of a contract.</summary>
public enum OptionBookCondition
{
    TwoSided,
    OneSided,
    Empty,

    /// <summary>The last order-book sync is older than the underlying's trading session (Feature 168 rule).</summary>
    NotCurrent
}

/// <summary>
/// The market price chosen for a contract and why (design 169, section 5.3; OQ-192).
/// </summary>
/// <param name="Bid">Level-1 bid; null when the book is not current or has no bid.</param>
/// <param name="Ask">Level-1 ask; null when the book is not current or has no ask.</param>
/// <param name="RelativeSpread">(ask − bid) ÷ mid of a current two-sided book; otherwise null.</param>
/// <param name="TradedOnTradingDate">The contract's last trade is on the underlying's trading date.</param>
public sealed record OptionPriceBasis(
    OptionPriceBasisKind Kind,
    decimal? Price,
    OptionBookCondition Book,
    decimal? Bid,
    decimal? Ask,
    decimal? RelativeSpread,
    bool TradedOnTradingDate)
{
    public bool SpreadAboveLimit => RelativeSpread is { } spread && spread > PriceBasisPolicy.MaximumRelativeSpread;

    public bool HasTwoSidedBook => Book == OptionBookCondition.TwoSided;

    /// <summary>The basis of a past trading date: the contract's closing price of a day it traded on, with no book.</summary>
    public static OptionPriceBasis AtClose(decimal closingPrice)
    {
        if (closingPrice <= 0) throw new ArgumentOutOfRangeException(nameof(closingPrice));
        return new OptionPriceBasis(OptionPriceBasisKind.Close, closingPrice, OptionBookCondition.NotCurrent, null, null, null, true);
    }
}

/// <summary>
/// Chooses the market price of a contract: the mid of a current two-sided book within the spread limit,
/// otherwise the last trade of the trading date, otherwise none. A mid is never invented from one side.
/// </summary>
public static class PriceBasisPolicy
{
    /// <summary>Largest relative spread (ask − bid) ÷ mid at which the mid is used (OQ-192).</summary>
    public const decimal MaximumRelativeSpread = 0.10m;

    public static OptionPriceBasis Choose(
        decimal? bid,
        decimal? ask,
        bool bookIsCurrent,
        decimal? lastPrice,
        DateOnly? lastTradeDate,
        DateOnly tradingDate)
    {
        var tradedToday = lastPrice is > 0 && lastTradeDate == tradingDate;
        var usableBid = bookIsCurrent && bid is > 0 ? bid : null;
        var usableAsk = bookIsCurrent && ask is > 0 ? ask : null;
        var book = !bookIsCurrent
            ? OptionBookCondition.NotCurrent
            : usableBid is not null && usableAsk is not null
                ? OptionBookCondition.TwoSided
                : usableBid is not null || usableAsk is not null
                    ? OptionBookCondition.OneSided
                    : OptionBookCondition.Empty;

        decimal? spread = null;
        if (book == OptionBookCondition.TwoSided)
        {
            var mid = (usableBid!.Value + usableAsk!.Value) / 2;
            spread = (usableAsk.Value - usableBid.Value) / mid;
            // A crossed book (ask below bid) has no meaningful mid.
            if (usableAsk.Value >= usableBid.Value && spread <= MaximumRelativeSpread)
                return new OptionPriceBasis(OptionPriceBasisKind.Mid, mid, book, usableBid, usableAsk, spread, tradedToday);
        }

        return tradedToday
            ? new OptionPriceBasis(OptionPriceBasisKind.LastTrade, lastPrice, book, usableBid, usableAsk, spread, true)
            : new OptionPriceBasis(OptionPriceBasisKind.None, null, book, usableBid, usableAsk, spread, false);
    }
}
