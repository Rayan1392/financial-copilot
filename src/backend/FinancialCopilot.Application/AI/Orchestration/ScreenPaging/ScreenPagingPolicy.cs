namespace FinancialCopilot.Application.AI.Orchestration.ScreenPaging;

/// <summary>
/// Feature 210 (owner 2026-12-16, OQ-558/559): a filter answer shows ten rows; each further ten cost two credits and are
/// read from the answer's saved result, never by running the filter again. One authoritative owner for these numbers.
/// </summary>
public static class ScreenPagingPolicy
{
    public const int PageSize = 10;

    /// <summary>The rows one answer keeps for its further pages (ten pages). The executors' own caps are 100.</summary>
    public const int MaxRows = 100;

    public const decimal CreditsPerPage = 2m;

    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    /// <summary>The billing status of one opened page; settles at <see cref="CreditsPerPage"/>.</summary>
    public const string PageOpenedStatus = "ScreenPageOpened";

    /// <summary>OQ-558: a plain scanner list (sales growth, P/E-P/S) with rows costs two credits like the other screens.</summary>
    public const string ListAnsweredStatus = "ScreenListAnswered";

    public const decimal CreditsPerListAnswer = 2m;

    public static decimal? FixedCredits(string? completionStatus) =>
        string.Equals(completionStatus, PageOpenedStatus, StringComparison.OrdinalIgnoreCase) ? CreditsPerPage
        : string.Equals(completionStatus, ListAnsweredStatus, StringComparison.OrdinalIgnoreCase) ? CreditsPerListAnswer
        : null;

    /// <summary>
    /// The hold before a plain scanner list runs (sales growth, P/E-P/S), so a short balance gets the insufficient-credit
    /// outcome before the read. Market-data screens hold their own price (<see cref="MarketScreenBillingPolicy"/>).
    /// </summary>
    public static decimal? RequiredListCredits(ValidatedQueryFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return frame.CapabilityCode == "stock_screening" && MarketScreenBillingPolicy.RequiredCredits(frame) is null
            ? CreditsPerListAnswer
            : null;
    }

    /// <summary>Rows shown after <paramref name="pagesOpened"/> pages, never more than are stored.</summary>
    public static int RowsShown(int pagesOpened, int storedRows) =>
        Math.Min(Math.Clamp(pagesOpened, 1, MaxRows / PageSize) * PageSize, Math.Max(0, storedRows));
}
