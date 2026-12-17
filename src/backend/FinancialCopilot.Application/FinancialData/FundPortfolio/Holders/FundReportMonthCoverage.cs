namespace FinancialCopilot.Application.FinancialData.FundPortfolio.Holders;

/// <summary>
/// BUG-169 (OQ-605, OQ-606): which report months are full and which months a fund holders answer reads. A report month is
/// <em>full</em> when the funds that filed it are at least <see cref="FullMonthShare"/> of the largest month among the newest
/// <see cref="FundHoldersWindow.MaximumMonths"/>; otherwise it is <em>partial</em> (a month still being filed, or a month whose
/// history was never fetched). The window ends at the newest full month and holds <c>months</c> report months back from it,
/// plus every newer partial month, so a thin newest month never stands for "the latest month" alone.
/// </summary>
public static class FundReportMonthCoverage
{
    /// <summary>A month is full at half of the largest month's fund count or more.</summary>
    public const decimal FullMonthShare = 0.5m;

    /// <summary>One report month and the number of funds with an active report in it.</summary>
    public sealed record MonthFunds<TMonth>(TMonth Month, int Funds);

    /// <summary>One month of the window and whether it is partial.</summary>
    public sealed record WindowMonth<TMonth>(TMonth Month, int Funds, bool IsPartial);

    /// <param name="newestFirst">Every report month on file, newest first, with its fund count.</param>
    /// <param name="months">Report months the question asks for (1–6), counted from the newest full month.</param>
    /// <returns>The window, newest first.</returns>
    public static IReadOnlyList<WindowMonth<TMonth>> Window<TMonth>(IReadOnlyList<MonthFunds<TMonth>> newestFirst, int months)
    {
        if (newestFirst.Count == 0) return [];
        var largest = newestFirst.Take(FundHoldersWindow.MaximumMonths).Max(month => month.Funds);
        var marked = newestFirst
            .Select(month => new WindowMonth<TMonth>(month.Month, month.Funds, IsPartial(month.Funds, largest)))
            .ToArray();
        var newestFull = Array.FindIndex(marked, month => !month.IsPartial);
        if (newestFull < 0) newestFull = 0;
        return marked.Take(newestFull + Math.Clamp(months, 1, FundHoldersWindow.MaximumMonths)).ToArray();
    }

    public static bool IsPartial(int funds, int largestMonthFunds) =>
        largestMonthFunds > 0 && funds < largestMonthFunds * FullMonthShare;
}
