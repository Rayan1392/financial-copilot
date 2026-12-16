using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;

namespace FinancialCopilot.Domain.Financial.MarketPrices.Technical;

/// <summary>
/// Feature 199: one instrument's stored daily bar as the exchange published it. Missing values stay missing
/// (null); nothing is clamped or repaired here, defects are flagged instead (design §4.3).
/// </summary>
/// <param name="Close">«قیمت پایانی» (the volume-weighted closing price), the band base of the next day.</param>
/// <param name="Last">Last trade of the session.</param>
/// <param name="Yesterday">«قیمت دیروز» as the exchange set it for this day (band base; differs from the previous close after an event).</param>
public sealed record RawDailyBar
{
    public RawDailyBar(
        DateOnly tradingDate,
        decimal? open,
        decimal? high,
        decimal? low,
        decimal close,
        decimal? last,
        decimal? yesterday,
        long volume,
        long? trades = null)
    {
        if (close <= 0)
            throw new ArgumentOutOfRangeException(nameof(close), close, "A daily bar needs a positive close.");
        if (volume < 0)
            throw new ArgumentOutOfRangeException(nameof(volume), volume, "Volume cannot be negative.");
        if (trades is < 0)
            throw new ArgumentOutOfRangeException(nameof(trades), trades, "Trade count cannot be negative.");

        TradingDate = tradingDate;
        Open = Positive(open);
        High = Positive(high);
        Low = Positive(low);
        Close = close;
        Last = Positive(last);
        Yesterday = Positive(yesterday);
        Volume = volume;
        Trades = trades;
    }

    public DateOnly TradingDate { get; }
    public decimal? Open { get; }
    public decimal? High { get; }
    public decimal? Low { get; }
    public decimal Close { get; }
    public decimal? Last { get; }
    public decimal? Yesterday { get; }
    public long Volume { get; }
    public long? Trades { get; }

    public bool HasOhlc => Open is not null && High is not null && Low is not null && High >= Low;

    // The exchange publishes 0 for "not available".
    private static decimal? Positive(decimal? value) => value is > 0 ? value : null;
}

/// <summary>Facts about the market on that day. They never reduce an indicator's validity (design §4.3).</summary>
[Flags]
public enum BarFactFlags
{
    None = 0,

    /// <summary>«بسته‌شدن در سقف/کف دامنه»: the session ended at the band limit. Not proof of a queue.</summary>
    LimitClose = 1 << 0,

    /// <summary>«صف»: only with end-of-day order-book evidence (B8, deferred by the owner on 2026-12-13; never set yet).</summary>
    QueueEvidence = 1 << 1,

    /// <summary>First bar after the instrument missed several market trading days.</summary>
    PostHalt = 1 << 2,

    /// <summary>Volume (in today's share terms) below the instrument's latest base volume, so the close may have been formed differently (OQ-486: latest value only).</summary>
    BelowBaseVolume = 1 << 3,

    /// <summary>No volume: the close is carried over, not traded.</summary>
    ZeroTradeDay = 1 << 4,

    /// <summary>
    /// «پایانی بیرون از دامنهٔ معاملات روز»: the closing price lies outside the day's traded high–low. TSE's closing-price
    /// rule moves the close toward yesterday's on low volume, so it is the market's published price, not bad data
    /// (owner 2026-12-14, coverage report: 13% of IRO1 and 23% of IRO7 bars, e.g. single-price days of فولاد).
    /// </summary>
    CloseOutsideDayRange = 1 << 5,

    /// <summary>
    /// BUG-158: a corporate action (capital increase, unit split, dividend) starts on this day, read from the exchange's
    /// base price («قیمت دیروز» below the previous close) and applied to earlier bars. A fact, not a defect.
    /// </summary>
    DerivedAdjustment = 1 << 6
}

/// <summary>Missing or suspect data. Each consumer decides from its own data requirement whether it is affected.</summary>
[Flags]
public enum BarDefectFlags
{
    None = 0,
    MissingOhlc = 1 << 0,
    MissingLast = 1 << 1,
    /// <summary>Never set since 2026-12-14 (now <see cref="BarFactFlags.CloseOutsideDayRange"/>); kept so stored flags still parse.</summary>
    CloseOutsideRange = 1 << 2,
    VolumeUnadjusted = 1 << 3,
    ProvisionalAdjustment = 1 << 4,
    LimitUnknown = 1 << 5
}

/// <summary>
/// The daily band percent the exchange applied in a period (design §4.2), supplied as configuration because the
/// band history before Feature 169 is not stored. <see cref="To"/> is inclusive; null means "still in force".
/// </summary>
public sealed record PriceBandPeriod
{
    public PriceBandPeriod(DateOnly from, DateOnly? to, decimal percent)
    {
        if (to is { } end && end < from)
            throw new ArgumentException("A band period cannot end before it starts.", nameof(to));
        if (percent is <= 0 or > 50)
            throw new ArgumentOutOfRangeException(nameof(percent), percent, "Band percent must be in (0, 50].");
        From = from;
        To = to;
        Percent = percent;
    }

    public DateOnly From { get; }
    public DateOnly? To { get; }
    public decimal Percent { get; }

    public bool Covers(DateOnly date) => date >= From && (To is null || date <= To);
}

/// <summary>What is known about the band on one day: the stored limits (since Feature 169) or a configured percent.</summary>
public sealed record BandOnDay(DailyPriceBand? Stored, decimal? Percent)
{
    public static readonly BandOnDay Unknown = new(null, null);

    public static BandOnDay From(DateOnly date, DailyPriceBand? stored, IReadOnlyList<PriceBandPeriod> periods) =>
        new(stored, stored is null ? periods.FirstOrDefault(period => period.Covers(date))?.Percent : null);
}
