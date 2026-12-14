namespace FinancialCopilot.Domain.Financial.Ime;

/// <summary>
/// Thresholds of the Feature 205 estimate (FR-8), bound from configuration section <c>ImeSalesPreview</c>.
/// </summary>
public sealed record ImeSalesPreviewThresholds
{
    public ImeSalesPreviewThresholds(
        int calibrationMonths = 6, int minCalibrationMonths = 3, decimal maxShareSpread = 1.6m, int minElapsedTradingDays = 5,
        int calibrationLookbackMonths = 12)
    {
        if (calibrationMonths < 1) throw new ArgumentOutOfRangeException(nameof(calibrationMonths));
        if (minCalibrationMonths < 1 || minCalibrationMonths > calibrationMonths) throw new ArgumentOutOfRangeException(nameof(minCalibrationMonths));
        if (maxShareSpread < 1m) throw new ArgumentOutOfRangeException(nameof(maxShareSpread));
        if (minElapsedTradingDays < 1) throw new ArgumentOutOfRangeException(nameof(minElapsedTradingDays));
        if (calibrationLookbackMonths < calibrationMonths) throw new ArgumentOutOfRangeException(nameof(calibrationLookbackMonths));
        CalibrationMonths = calibrationMonths;
        MinCalibrationMonths = minCalibrationMonths;
        MaxShareSpread = maxShareSpread;
        MinElapsedTradingDays = minElapsedTradingDays;
        CalibrationLookbackMonths = calibrationLookbackMonths;
    }

    /// <summary>How many of the most recent qualifying months the share is taken from (6).</summary>
    public int CalibrationMonths { get; }

    /// <summary>Fewest qualifying months that allow an estimate (3).</summary>
    public int MinCalibrationMonths { get; }

    /// <summary>Largest allowed max share ÷ min share (1.6).</summary>
    public decimal MaxShareSpread { get; }

    /// <summary>Fewest elapsed market trading days before a mid-month projection (5).</summary>
    public int MinElapsedTradingDays { get; }

    /// <summary>How many months back a qualifying month may lie (12).</summary>
    public int CalibrationLookbackMonths { get; }
}

/// <summary>One past month with both an IME value and a Codal sales figure, in the same money unit.</summary>
public sealed record ImeCalibrationMonth(int YearMonth, decimal ImeValue, decimal CodalSales)
{
    public decimal Share => ImeValue / CodalSales;
}

/// <summary>A company's IME value and quantity on one market day.</summary>
public sealed record ImeDailyValue(DateOnly Date, decimal Value, decimal Quantity);

/// <summary>Why no estimate is shown (FR-8); <see cref="None"/> when there is one.</summary>
public enum ImeEstimateBlock
{
    None,
    NoImeSales,
    TooFewElapsedTradingDays,
    TooFewCalibrationMonths,
    UnstableShare
}

/// <summary>The month so far against the same number of market trading days of an earlier month (FR-7).</summary>
public sealed record ImePeriodComparison(
    int YearMonth, int TradingDaysCompared, bool WholeMonthUsed, decimal Value, decimal Quantity, decimal? ValueChangePercent);

public sealed record ImeSalesEstimate(decimal Low, decimal Mid, decimal High);

/// <summary>Inputs of one company-month; money in one unit (the caller's), days are market trading days.</summary>
public sealed record ImeSalesPreviewInput(
    int TargetYearMonth,
    bool MonthClosed,
    decimal MonthValue,
    int ElapsedTradingDays,
    int PreviousMonthTradingDays,
    IReadOnlyList<ImeCalibrationMonth> CalibrationCandidates);

public sealed record ImeSalesPreview(
    int TargetYearMonth,
    decimal MonthValue,
    int ElapsedTradingDays,
    decimal? ProjectedValue,
    IReadOnlyList<ImeCalibrationMonth> CalibrationUsed,
    decimal? MedianShare,
    decimal? MinShare,
    decimal? MaxShare,
    ImeSalesEstimate? Estimate,
    ImeEstimateBlock Block);

/// <summary>
/// Feature 205 FR-7/FR-8, pure. Share of a past month = IME value ÷ Codal sales. With enough stable months, the Codal
/// sales of a month are estimated as projected IME value ÷ median share, range projected ÷ max share … ÷ min share.
/// Mid-month the IME value is projected by market trading days: month-to-date × previous month's trading days ÷
/// elapsed trading days. The estimate is a preview only; it never becomes a Codal figure.
/// </summary>
public static class ImeSalesPreviewCalculator
{
    public static ImeSalesPreview Calculate(ImeSalesPreviewInput input, ImeSalesPreviewThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(thresholds);

        var calibration = Calibration(input.TargetYearMonth, input.CalibrationCandidates, thresholds);
        var shares = calibration.Select(month => month.Share).OrderBy(share => share).ToArray();
        decimal? median = shares.Length == 0 ? null : Median(shares);
        decimal? min = shares.Length == 0 ? null : shares[0];
        decimal? max = shares.Length == 0 ? null : shares[^1];

        decimal? projected = null;
        var block = ImeEstimateBlock.None;
        if (input.MonthValue <= 0)
            block = ImeEstimateBlock.NoImeSales;
        else if (input.MonthClosed)
            projected = input.MonthValue;
        else if (input.ElapsedTradingDays < thresholds.MinElapsedTradingDays)
            block = ImeEstimateBlock.TooFewElapsedTradingDays;
        else
            projected = input.MonthValue * Math.Max(input.PreviousMonthTradingDays, input.ElapsedTradingDays) / input.ElapsedTradingDays;

        if (block == ImeEstimateBlock.None && shares.Length < thresholds.MinCalibrationMonths)
            block = ImeEstimateBlock.TooFewCalibrationMonths;
        if (block == ImeEstimateBlock.None && max!.Value / min!.Value > thresholds.MaxShareSpread)
            block = ImeEstimateBlock.UnstableShare;

        var estimate = block == ImeEstimateBlock.None
            ? new ImeSalesEstimate(projected!.Value / max!.Value, projected.Value / median!.Value, projected.Value / min!.Value)
            : null;
        return new ImeSalesPreview(
            input.TargetYearMonth, input.MonthValue, input.ElapsedTradingDays, projected, calibration, median, min, max, estimate, block);
    }

    /// <summary>
    /// The month so far (its first <paramref name="elapsedTradingDays"/> market days) against the first as many market
    /// days of an earlier month; the whole earlier month when it has fewer (FR-7). Null when the earlier month had no
    /// market day.
    /// </summary>
    public static ImePeriodComparison? Compare(
        decimal monthValue, int elapsedTradingDays, int earlierYearMonth, IReadOnlyList<DateOnly> earlierMarketDays,
        IReadOnlyList<ImeDailyValue> earlierDaily)
    {
        ArgumentNullException.ThrowIfNull(earlierMarketDays);
        ArgumentNullException.ThrowIfNull(earlierDaily);
        if (earlierMarketDays.Count == 0) return null;

        var ordered = earlierMarketDays.Distinct().OrderBy(day => day).ToArray();
        var whole = ordered.Length <= elapsedTradingDays;
        var days = ordered.Take(Math.Max(1, elapsedTradingDays)).ToHashSet();
        var value = earlierDaily.Where(day => days.Contains(day.Date)).Sum(day => day.Value);
        var quantity = earlierDaily.Where(day => days.Contains(day.Date)).Sum(day => day.Quantity);
        decimal? change = value > 0 ? (monthValue - value) / value * 100m : null;
        return new ImePeriodComparison(earlierYearMonth, days.Count, whole, value, quantity, change);
    }

    /// <summary>Most recent qualifying months before the target, within the lookback.</summary>
    private static IReadOnlyList<ImeCalibrationMonth> Calibration(
        int target, IReadOnlyList<ImeCalibrationMonth> candidates, ImeSalesPreviewThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        var earliest = AddMonths(target, -thresholds.CalibrationLookbackMonths);
        return candidates
            .Where(month => month.YearMonth < target && month.YearMonth >= earliest && month.ImeValue > 0 && month.CodalSales > 0)
            .GroupBy(month => month.YearMonth)
            .Select(group => group.First())
            .OrderByDescending(month => month.YearMonth)
            .Take(thresholds.CalibrationMonths)
            .ToList();
    }

    private static decimal Median(IReadOnlyList<decimal> sorted) =>
        sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2m;

    /// <summary>Shamsi yyyyMM plus <paramref name="months"/> (may be negative).</summary>
    public static int AddMonths(int yearMonth, int months)
    {
        var index = yearMonth / 100 * 12 + (yearMonth % 100 - 1) + months;
        return index / 12 * 100 + index % 12 + 1;
    }
}
