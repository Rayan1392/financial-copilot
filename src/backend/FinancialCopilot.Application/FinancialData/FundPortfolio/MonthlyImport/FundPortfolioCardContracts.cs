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

/// <summary>A stored holding line of one report, as the import wrote it. Weight is a fraction of total assets.</summary>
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
    decimal? EndingWeight);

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
    int PreviousMonthMismatches);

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

/// <summary>Weights of the asset classes; <see cref="Other"/> is what the others leave of 100%.</summary>
public sealed record FundPortfolioMix(
    decimal Equity,
    decimal Options,
    decimal FundUnits,
    decimal FixedIncome,
    decimal Deposits,
    decimal Other);

public sealed record FundPortfolioChangeCounts(int NewEntries, int FullExits, int Increases, int Decreases, int Unchanged);

/// <summary>
/// One holding of the card: the lines of one instrument (or of one name and the partly paid lines linked to it)
/// added together. <see cref="Kind"/> and <see cref="Change"/> are the enum names.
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
    bool BonusShares);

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
    FundPortfolioPreviousMonthCheck PreviousMonth)
{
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
