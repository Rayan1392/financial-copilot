using FinancialCopilot.Domain.Financial.FundPortfolio;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

/// <summary>Feature 179 slice 2: switch of the fund portfolio chat card. Off means no message matches it.</summary>
public sealed class FundPortfolioAnswersOptions
{
    public const string SectionName = "FundPortfolioAnswers";

    public bool Enabled { get; set; }
}

/// <summary>One active monthly report of a fund, newest first in lists.</summary>
public sealed record FundPortfolioMonthRef(Guid ReportId, DateOnly PeriodEndDate, string? PeriodEndJalali);

/// <summary>
/// A stored holding line of one report, as the import wrote it. Weight is a fraction of total assets.
/// <see cref="CapitalIncreaseQuantity"/> is the report's «افزایش سرمایه» column (change portfolio-accuracy).
/// </summary>
public sealed record FundPortfolioStoredLine(
    string RawName,
    string NormalizedName,
    FundEquitySecurityType Kind,
    Guid? TradingInstrumentId,
    decimal BeginningQuantity,
    decimal PurchasedQuantity,
    decimal? PurchaseCost,
    decimal SoldQuantity,
    decimal? SaleProceeds,
    decimal EndingQuantity,
    decimal? EndingValue,
    decimal? EndingWeight,
    decimal CapitalIncreaseQuantity = 0m);

/// <summary>Everything one card is computed from (one report).</summary>
public sealed record FundPortfolioCardSource(
    Guid ReportId,
    DateOnly PeriodEndDate,
    string? PeriodEndJalali,
    string? PeriodStartJalali,
    DateTimeOffset ImportedAtUtc,
    decimal? TotalAssets,
    IReadOnlyList<FundPortfolioStoredLine> Lines,
    IReadOnlyList<decimal?> DepositWeights,
    int PreviousMonthMismatches,
    IReadOnlyList<string>? CompletenessIssueCodes = null);

/// <summary>Feature 179: the reads of the fund card (FinancialProviderDbContext).</summary>
public interface IFundPortfolioCardStore
{
    Task<FundIdentity?> GetFundAsync(Guid fundId, CancellationToken cancellationToken);

    /// <summary>Active reports of the fund, newest month first.</summary>
    Task<IReadOnlyList<FundPortfolioMonthRef>> GetActiveMonthsAsync(Guid fundId, CancellationToken cancellationToken);

    Task<FundPortfolioCardSource?> GetReportSourceAsync(Guid reportId, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<string, FundSecurityMapping>> GetMappingsAsync(IReadOnlyCollection<string> normalizedNames, CancellationToken cancellationToken);
}

/// <summary>A fund users can name in chat: it has an active report. Aliases are normalized with <see cref="FundSecurityName.Normalize"/>.</summary>
public sealed record FundAliasEntry(Guid FundId, string DisplayName, string? Symbol, IReadOnlyList<string> Aliases);

/// <summary>Feature 179: the fund names chat recognizes; cached for five minutes and dropped on every confirm.</summary>
public interface IFundAliasCatalog
{
    Task<IReadOnlyList<FundAliasEntry>> GetAsync(CancellationToken cancellationToken);
}

// ---- Card payload. Amounts are rial, weights are fractions of total assets (0.149 = 14.9%). ----

public sealed record FundPortfolioCardMonth(DateOnly PeriodEndDate, string? PeriodEndJalali);

/// <summary>
/// Weights of the asset classes; <see cref="Other"/> is what the others leave of 100%.
/// <see cref="CommodityCertificates"/>: «گواهی سپرده کالایی» (BUG-110), not part of <see cref="Equity"/>.
/// </summary>
public sealed record FundPortfolioMix(
    decimal Equity,
    decimal Options,
    decimal FundUnits,
    decimal FixedIncome,
    decimal Deposits,
    decimal Other,
    bool EquityIncludesRights = false,
    decimal CommodityCertificates = 0m);

/// <summary>
/// Holdings by what happened in the month. <see cref="Increases"/> and <see cref="Decreases"/> leave out holdings
/// moved only by a corporate action or an identifier transfer (change portfolio-accuracy); those have counters of their
/// own. <see cref="Unclear"/> counts holdings whose quantities the report does not explain (they also keep their
/// end-state counter).
/// </summary>
public sealed record FundPortfolioChangeCounts(
    int NewEntries,
    int FullExits,
    int Increases,
    int Decreases,
    int Unchanged,
    int CorporateActionOnly = 0,
    int ClosedWithinPeriod = 0,
    int Transfers = 0,
    int Unclear = 0);

/// <summary>Number of positions at the month end and the weight of the ten largest (fractions of total assets).</summary>
public sealed record FundPortfolioConcentration(int Count, decimal TopTenWeight);

/// <summary>Holdings bought and sold within the month: not held at its start nor at its end (change portfolio-accuracy).</summary>
public sealed record FundPortfolioClosedTrades(int Count, decimal Purchases, decimal Sales, IReadOnlyList<FundPortfolioHolding> Items);

/// <summary>
/// A position moved from an old identifier (retired symbol) to the holding's line. Its purchase and sale are not
/// trades: they stay in the month totals (OQ-362) and out of the holding's purchase and sale amounts.
/// <see cref="Evidence"/>: «retired-symbol-marker» (the report says so), «saved-mapping» (the admin linked the names) or
/// «same-instrument» (both lines carry one catalog instrument).
/// </summary>
public sealed record FundPortfolioTransfer(string FromName, decimal Quantity, decimal PurchaseAmount, decimal SaleAmount, string Evidence);

/// <summary>A data-quality finding of the card: «QUANTITY_NOT_RECONCILED» (difference in shares) or «KIND_COLLISION».</summary>
public sealed record FundPortfolioDataQualityItem(string Name, string Code, decimal Difference);

/// <summary>
/// One holding of the card: the lines of one instrument and kind (or of one name and the partly paid lines linked to
/// it) added together. <see cref="Kind"/> and <see cref="Change"/> are the enum names. Change portfolio-accuracy adds the
/// movement: <see cref="EndState"/> (<see cref="FundPositionEndState"/>), <see cref="Cause"/>
/// (<see cref="FundPositionChangeCause"/>) and <see cref="Events"/> (<see cref="FundPositionEvent"/> names). Purchase
/// and sale amounts leave out bonus shares and identifier transfers.
/// </summary>
public sealed record FundPortfolioHolding(
    string Key,
    string Name,
    string? Symbol,
    bool IsResolved,
    string Kind,
    string Change,
    decimal BeginningQuantity,
    decimal EndingQuantity,
    decimal? QuantityChangePercent,
    decimal? EndingWeight,
    decimal? EndingValue,
    decimal PurchaseAmount,
    decimal SaleAmount,
    bool BonusShares,
    decimal PurchasedQuantity = 0m,
    decimal SoldQuantity = 0m,
    decimal CapitalIncreaseQuantity = 0m,
    decimal? TradeChangePercent = null,
    string EndState = "",
    string Cause = "",
    IReadOnlyList<string>? Events = null,
    decimal UnexplainedQuantity = 0m,
    string? IssuerKey = null,
    FundPortfolioTransfer? Transfer = null,
    bool PossibleTransfer = false);

/// <summary>«none»: no earlier month on file; «ok»; «mismatch» with the count of names that do not continue.</summary>
public sealed record FundPortfolioPreviousMonthCheck(string Status, int Mismatches);

public sealed record FundPortfolioCard(
    Guid FundId,
    Guid ReportId,
    string FundName,
    string? Symbol,
    string? OfficialName,
    DateOnly PeriodEndDate,
    string? PeriodEndJalali,
    string? PeriodStartJalali,
    DateTimeOffset ImportedAtUtc,
    IReadOnlyList<FundPortfolioCardMonth> Months,
    decimal? TotalAssets,
    FundPortfolioMix Mix,
    int HoldingsCount,
    decimal TopTenWeight,
    decimal Purchases,
    decimal Sales,
    int BonusShareLines,
    FundPortfolioChangeCounts Counts,
    IReadOnlyList<FundPortfolioHolding> NewEntries,
    IReadOnlyList<FundPortfolioHolding> FullExits,
    IReadOnlyList<FundPortfolioHolding> TopPurchases,
    IReadOnlyList<FundPortfolioHolding> TopSales,
    IReadOnlyList<FundPortfolioHolding> Holdings,
    int UnresolvedCount,
    FundPortfolioPreviousMonthCheck PreviousMonth,
    FundPortfolioConcentration? InstrumentConcentration = null,
    FundPortfolioConcentration? IssuerConcentration = null,
    FundPortfolioClosedTrades? ClosedWithinPeriod = null,
    IReadOnlyList<FundPortfolioDataQualityItem>? DataQuality = null,
    decimal TransferPurchases = 0m,
    decimal TransferSales = 0m,
    IReadOnlyList<FundPortfolioHolding>? CommodityCertificates = null,
    IReadOnlyList<string>? CompletenessIssues = null)
{
    /// <summary>
    /// BUG-110: the stored report did not add up to the workbook's own totals (or a page of the table was not read),
    /// so its figures may be incomplete. The card and the chat text say so.
    /// </summary>
    public bool IsIncomplete => CompletenessIssues is { Count: > 0 };

    /// <summary>
    /// Feature 209 requirement 7: the question asked only the fund's total assets («جمع دارایی صندوق اهرم»). The text is
    /// one sentence and the web and Telegram show no card.
    /// </summary>
    public bool TotalAssetsOnly { get; init; }

    public bool HasRows() => Holdings.Count > 0 || FullExits.Count > 0;
}

public enum FundPortfolioCardFailure
{
    None,
    FundNotFound,
    NoReport,
    MonthNotOnFile
}

/// <summary>A month asked by name: «آبان» (any year, the latest on file) or «آبان ۱۴۰۵».</summary>
public sealed record FundPortfolioMonthQuery(int Month, int? Year);

public sealed record FundPortfolioCardResult(
    FundPortfolioCard? Card,
    FundPortfolioCardFailure Failure,
    FundIdentity? Fund = null,
    IReadOnlyList<FundPortfolioCardMonth>? MonthsOnFile = null);

/// <summary>Feature 179: the card of one fund and month, computed on read from stored rows. Free of charge itself.</summary>
public interface IGetFundPortfolioCardUseCase
{
    /// <param name="periodEnd">An exact month end (the month switch); null for <paramref name="month"/> or the latest.</param>
    Task<FundPortfolioCardResult> ExecuteAsync(
        Guid fundId,
        DateOnly? periodEnd,
        FundPortfolioMonthQuery? month,
        CancellationToken cancellationToken);
}
