namespace FinancialCopilot.Domain.Financial.MarketPrices.Technical;

/// <summary>
/// Feature 199 B13: one sampled day of one reference instrument: TSETMC's published price limits and the base price
/// (yesterday's close) they were computed from.
/// </summary>
public sealed record BandSample(DateOnly Date, decimal Yesterday, decimal Upper, decimal Lower)
{
    /// <summary>Upper limit above the base price, in percent.</summary>
    public decimal UpPercent => Yesterday > 0 ? Math.Round((Upper / Yesterday - 1) * 100, 3) : 0;

    /// <summary>Lower limit below the base price, in percent.</summary>
    public decimal DownPercent => Yesterday > 0 ? Math.Round((1 - Lower / Yesterday) * 100, 3) : 0;
}

/// <summary>
/// Turns sampled limits into the market's band percent and its periods (owner's choice, 2026-12-14: sample per market
/// instead of reading every symbol every day). The band of a day is the base price times a market-wide percent, rounded
/// to the price tick, so the observed percent sits slightly inside the nominal one.
/// </summary>
public static class BandPercentRules
{
    /// <summary>Nominal band percents are whole or half percents.</summary>
    public const decimal Step = 0.5m;

    /// <summary>Largest distance between the observed and the nominal percent (tick rounding on cheap prices).</summary>
    public const decimal Tolerance = 0.3m;

    /// <summary>
    /// The nominal percent of a sample, or null when the limits are not a regular symmetric band (no base price, an
    /// asymmetric or special band on an event day, or an observed percent far from any step).
    /// </summary>
    public static decimal? NominalPercent(BandSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        if (sample.Yesterday <= 0 || sample.Upper <= 0 || sample.Lower <= 0 || sample.Upper < sample.Lower)
            return null;
        var up = Nominal(sample.UpPercent);
        var down = Nominal(sample.DownPercent);
        return up is { } value && down == value ? value : null;
    }

    private static decimal? Nominal(decimal observed)
    {
        if (observed <= 0)
            return null;
        var nominal = Math.Round(observed / Step, MidpointRounding.AwayFromZero) * Step;
        // Rounding to the tick only ever narrows the band.
        if (nominal < observed - 0.05m)
            nominal += Step;
        return nominal > 0 && nominal <= 50 && Math.Abs(nominal - observed) <= Tolerance ? nominal : null;
    }

    /// <summary>
    /// Contiguous periods from samples ordered by date. A change takes effect on the first sample with the new percent;
    /// the previous period ends the day before. Samples without a percent are skipped. The last period stays open
    /// (in force until a newer sampling says otherwise).
    /// </summary>
    public static IReadOnlyList<PriceBandPeriod> Periods(IReadOnlyList<(DateOnly Date, decimal? Percent)> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var known = samples.Where(item => item.Percent is not null).OrderBy(item => item.Date).ToList();
        var periods = new List<PriceBandPeriod>();
        var index = 0;
        while (index < known.Count)
        {
            var start = known[index];
            var next = index + 1;
            while (next < known.Count && known[next].Percent == start.Percent)
                next++;
            DateOnly? end = next < known.Count ? known[next].Date.AddDays(-1) : null;
            periods.Add(new PriceBandPeriod(start.Date, end, start.Percent!.Value));
            index = next;
        }

        return periods;
    }
}
