namespace FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

/// <summary>Price the closing-type rules read (OQ-473: closing price by default, last price selectable).</summary>
public enum PriceBasis
{
    Close,
    Last
}

public enum TechnicalTimeframe
{
    Daily,
    Weekly
}

/// <summary>
/// Feature 199 phase 1 A1: one instrument's engine input, oldest bar first. Prices are adjusted (B4). A bar without
/// open/high/low uses its close in their place so a window can still be computed; its defect flag stays on the bar and
/// <see cref="IndicatorDataRequirements"/> decides whether the value is ok, degraded or unreliable. Stored bars are never
/// changed by this.
/// </summary>
public sealed class TechnicalSeries
{
    private TechnicalSeries(
        TechnicalTimeframe timeframe,
        PriceBasis basis,
        DateOnly[] dates,
        double[] open,
        double[] high,
        double[] low,
        double[] close,
        double[] volume,
        BarDefectFlags[] defects,
        BarFactFlags[] facts,
        bool hasVolume)
    {
        Timeframe = timeframe;
        Basis = basis;
        Dates = dates;
        Open = open;
        High = high;
        Low = low;
        Close = close;
        Volume = volume;
        Defects = defects;
        Facts = facts;
        HasVolume = hasVolume;
    }

    public TechnicalTimeframe Timeframe { get; }
    public PriceBasis Basis { get; }
    public IReadOnlyList<DateOnly> Dates { get; }
    public double[] Open { get; }
    public double[] High { get; }
    public double[] Low { get; }

    /// <summary>The basis price: adjusted close, or adjusted last (close where the last is missing, flagged).</summary>
    public double[] Close { get; }

    public double[] Volume { get; }
    public IReadOnlyList<BarDefectFlags> Defects { get; }
    public IReadOnlyList<BarFactFlags> Facts { get; }

    /// <summary>False for an instrument without volume (indices): volume votes and indicators are not applicable.</summary>
    public bool HasVolume { get; }

    public int Count => Close.Length;

    public static TechnicalSeries Daily(IReadOnlyList<AdjustedDailyBar> barsOldestFirst, PriceBasis basis, bool hasVolume = true)
    {
        ArgumentNullException.ThrowIfNull(barsOldestFirst);
        var count = barsOldestFirst.Count;
        var dates = new DateOnly[count];
        var open = new double[count];
        var high = new double[count];
        var low = new double[count];
        var close = new double[count];
        var volume = new double[count];
        var defects = new BarDefectFlags[count];
        var facts = new BarFactFlags[count];
        for (var index = 0; index < count; index++)
        {
            var bar = barsOldestFirst[index];
            if (index > 0 && bar.TradingDate <= dates[index - 1])
                throw new ArgumentException("Bars must be in ascending date order without duplicates.", nameof(barsOldestFirst));

            var price = basis == PriceBasis.Last && bar.Last is { } last ? last : bar.Close;
            var flags = bar.Defects;
            if (basis == PriceBasis.Last && bar.Last is null)
                flags |= BarDefectFlags.MissingLast;

            dates[index] = bar.TradingDate;
            close[index] = (double)price;
            var hasRange = bar.Raw.HasOhlc && bar.High is not null && bar.Low is not null && bar.Open is not null;
            open[index] = hasRange ? (double)bar.Open!.Value : close[index];
            high[index] = hasRange ? Math.Max((double)bar.High!.Value, close[index]) : close[index];
            low[index] = hasRange ? Math.Min((double)bar.Low!.Value, close[index]) : close[index];
            volume[index] = bar.Volume;
            defects[index] = flags;
            facts[index] = bar.Facts;
        }

        return new TechnicalSeries(TechnicalTimeframe.Daily, basis, dates, open, high, low, close, volume, defects, facts, hasVolume);
    }

    /// <summary>Saturday–Friday weeks from this daily series; a week's flags are the union of its days' flags.</summary>
    public TechnicalSeries ToWeekly()
    {
        if (Timeframe != TechnicalTimeframe.Daily)
            throw new InvalidOperationException("Only a daily series can be grouped into weeks.");

        var weeks = Enumerable.Range(0, Count).GroupBy(index => TechnicalRatingVotes.WeekStart(Dates[index])).OrderBy(group => group.Key).ToList();
        var count = weeks.Count;
        var dates = new DateOnly[count];
        var open = new double[count];
        var high = new double[count];
        var low = new double[count];
        var close = new double[count];
        var volume = new double[count];
        var defects = new BarDefectFlags[count];
        var facts = new BarFactFlags[count];
        for (var week = 0; week < count; week++)
        {
            var days = weeks[week].OrderBy(index => index).ToList();
            dates[week] = Dates[days[^1]];
            open[week] = Open[days[0]];
            high[week] = days.Max(index => High[index]);
            low[week] = days.Min(index => Low[index]);
            close[week] = Close[days[^1]];
            volume[week] = days.Sum(index => Volume[index]);
            defects[week] = days.Aggregate(BarDefectFlags.None, (flags, index) => flags | Defects[index]);
            facts[week] = days.Aggregate(BarFactFlags.None, (flags, index) => flags | Facts[index]);
        }

        return new TechnicalSeries(TechnicalTimeframe.Weekly, Basis, dates, open, high, low, close, volume, defects, facts, HasVolume);
    }

    /// <summary>Test and golden-file entry point: plain arrays, oldest first.</summary>
    public static TechnicalSeries FromArrays(
        IReadOnlyList<DateOnly> dates,
        IReadOnlyList<double> open,
        IReadOnlyList<double> high,
        IReadOnlyList<double> low,
        IReadOnlyList<double> close,
        IReadOnlyList<double> volume,
        bool hasVolume = true,
        IReadOnlyList<BarDefectFlags>? defects = null,
        TechnicalTimeframe timeframe = TechnicalTimeframe.Daily)
    {
        var count = close.Count;
        if (dates.Count != count || open.Count != count || high.Count != count || low.Count != count || volume.Count != count)
            throw new ArgumentException("All arrays must have the same length.");
        return new TechnicalSeries(timeframe, PriceBasis.Close, [.. dates], [.. open], [.. high], [.. low], [.. close], [.. volume],
            defects is null ? new BarDefectFlags[count] : [.. defects], new BarFactFlags[count], hasVolume);
    }
}
