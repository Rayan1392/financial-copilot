using FinancialCopilot.Domain.Financial.FundPortfolio;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

/// <summary>Feature 179: parser profile of the monthly portfolio disclosure template («گزارش افشای پرتفوی ماهانه»).</summary>
public static class FundMonthlyDisclosureProfile
{
    public const string Version = "iran-fund-monthly-disclosure-v3";
    public const string ProviderName = "MonthlyDisclosure";
    public const long MaxFileBytes = 10 * 1024 * 1024;
}

/// <summary>
/// BUG-116: the workbook formats the monthly import accepts, told apart by the file's first bytes and never by its name:
/// an .xlsx package (ZIP, «PK») or an Excel 97–2003 .xls (OLE compound file, «D0 CF 11 E0»).
/// </summary>
public static class FundWorkbookFormat
{
    private static readonly byte[] ZipSignature = [0x50, 0x4B, 0x03, 0x04];
    private static readonly byte[] CompoundFileSignature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    public const string NotAWorkbookMessage = "فایل اکسل (‎.xlsx‎ یا ‎.xls‎) نیست.";

    public static bool IsXlsx(ReadOnlySpan<byte> content) => content.StartsWith(ZipSignature);

    public static bool IsXls(ReadOnlySpan<byte> content) => content.StartsWith(CompoundFileSignature);

    /// <summary>".xlsx" or ".xls" for a workbook, null for any other content.</summary>
    public static string? Extension(ReadOnlySpan<byte> content) => IsXlsx(content) ? ".xlsx" : IsXls(content) ? ".xls" : null;
}

/// <summary>Issue codes that more than one layer reads.</summary>
public static class FundDisclosureIssueCodes
{
    /// <summary>BUG-096: the file links to other workbooks; the links are ignored and the cached values are read.</summary>
    public const string ExternalLinksIgnored = "EXTERNAL_LINKS_IGNORED";

    public const string ExternalLinksIgnoredMessage = "لینک‌های خارجی فایل نادیده گرفته شد؛ مقادیر ذخیره‌شده خوانده شد.";

    /// <summary>BUG-110: Σ of the lines differs from the workbook's total row (month-end value, purchases or sales).</summary>
    public const string SectionTotalMismatch = "SECTION_TOTAL_MISMATCH";

    /// <summary>BUG-110: a «جمع نقل از/به صفحه …» row differs from the lines of the earlier pages.</summary>
    public const string CarryChainMismatch = "CARRY_CHAIN_MISMATCH";

    /// <summary>BUG-110: a page of a holdings table that was read elsewhere in the file could not be read.</summary>
    public const string HoldingsSheetNotRead = "HOLDINGS_SHEET_NOT_READ";

    /// <summary>BUG-116: one sheet is over the row or column limit and was skipped; the other sheets were read.</summary>
    public const string SheetSkippedLimit = "SHEET_SKIPPED_LIMIT";

    /// <summary>BUG-116: hidden sheets (old copies, helpers) were not read.</summary>
    public const string HiddenSheetsIgnored = "HIDDEN_SHEETS_IGNORED";

    /// <summary>BUG-116: a holdings table has its header but no line.</summary>
    public const string HoldingsTableEmpty = "HOLDINGS_TABLE_EMPTY";

    /// <summary>BUG-116: the portfolio sheets give different period ends; the majority wins.</summary>
    public const string PeriodConflict = "PERIOD_CONFLICT";

    /// <summary>BUG-116: a numbered table of real estate or projects, which Sapio does not read.</summary>
    public const string UnsupportedAssetTable = "UNSUPPORTED_ASSET_TABLE";

    /// <summary>BUG-116: the period's day is past the month's last day (۱۴۰۵/۰۸/۳۱) and was read as the last day.</summary>
    public const string PeriodDayClamped = "PERIOD_DAY_CLAMPED";

    /// <summary>The codes that mean the stored figures may be incomplete (OQ-368: Error, report «نیازمند بررسی», note on the card).</summary>
    public static readonly IReadOnlyList<string> Completeness = [SectionTotalMismatch, CarryChainMismatch, HoldingsSheetNotRead];
}

/// <summary>Reads one monthly disclosure workbook. Throws <see cref="InvalidDataException"/> for an unsafe or unreadable file.</summary>
public interface IFundMonthlyDisclosureReader
{
    FundMonthlyDisclosure Read(byte[] workbook, string originalFileName);
}

public enum FundDisclosureIssueSeverity
{
    Info,
    Warning,
    Error,
    /// <summary>The report cannot be confirmed (no equity header, no period).</summary>
    Blocking
}

public sealed record FundDisclosureIssue(
    FundDisclosureIssueSeverity Severity,
    string Code,
    string Message,
    string? SheetName = null,
    string? Address = null,
    string? RawValue = null);

public enum FundTotalAssetsSource
{
    FormulaDenominator,
    ValueOverWeight
}

public sealed record FundDisclosureSheet(int Index, string Name, string Role);

/// <summary>
/// One line of the equity, fund-unit or fixed-income section. Sold quantity is positive whatever sign the file uses.
/// <see cref="CapitalIncreaseQuantity"/> is the report's «افزایش سرمایه» column (change portfolio-accuracy), zero without one.
/// Weight is a fraction of total assets (0.1489 = 14.89%).
/// </summary>
public sealed record FundDisclosureLine(
    FundDisclosureSection Section,
    FundEquitySecurityType Kind,
    string RawName,
    string NormalizedName,
    string SheetName,
    int SheetIndex,
    int SourceRow,
    decimal BeginningQuantity,
    decimal? BeginningCost,
    decimal? BeginningValue,
    decimal PurchasedQuantity,
    decimal? PurchaseCost,
    decimal SoldQuantity,
    decimal? SaleProceeds,
    decimal EndingQuantity,
    decimal? EndingPrice,
    decimal? EndingCost,
    decimal? EndingValue,
    decimal? EndingWeight,
    decimal CapitalIncreaseQuantity = 0m)
{
    public FundHoldingChangeKind Change => FundHoldingChange.Classify(BeginningQuantity, EndingQuantity);
    public bool IsBonusShares => FundHoldingChange.IsBonusShares(PurchasedQuantity, PurchaseCost ?? 0m);
    public decimal ReconciliationDifference =>
        FundHoldingChange.ReconciliationDifference(BeginningQuantity, PurchasedQuantity, SoldQuantity, EndingQuantity, CapitalIncreaseQuantity);
}

/// <summary>One bank deposit row (several rows may name the same bank).</summary>
public sealed record FundDisclosureDeposit(
    string RawName,
    string NormalizedName,
    string SheetName,
    int SheetIndex,
    int SourceRow,
    decimal? Beginning,
    decimal? Increase,
    decimal? Decrease,
    decimal? Ending,
    decimal? EndingWeight);

public sealed record FundMonthlyDisclosure(
    string? FundNameInReport,
    string? PeriodEndJalali,
    DateOnly? PeriodEndDate,
    string? PeriodStartJalali,
    DateOnly? PeriodStartDate,
    decimal? TotalAssets,
    FundTotalAssetsSource? TotalAssetsSource,
    IReadOnlyList<FundDisclosureSheet> Sheets,
    IReadOnlyList<FundDisclosureLine> Lines,
    IReadOnlyList<FundDisclosureDeposit> Deposits,
    IReadOnlyList<FundDisclosureIssue> Issues)
{
    public bool IsBlocked => Issues.Any(issue => issue.Severity == FundDisclosureIssueSeverity.Blocking);
}
