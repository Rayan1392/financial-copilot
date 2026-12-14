using FinancialCopilot.Domain.Financial.FundPortfolio;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

/// <summary>A tradable instrument of the market catalog (read only for this feature).</summary>
public sealed record FundInstrumentRef(Guid TradingInstrumentId, string Symbol, string Name, string Isin);

public enum FundInstrumentSearchKind
{
    /// <summary>Fund units (ISIN «IRT…»): the funds themselves.</summary>
    Fund,
    /// <summary>Everything else a fund may hold.</summary>
    Security
}

/// <summary>Feature 179: the market catalog seen from the fund import (TradingInstruments, Companies).</summary>
public interface IFundSecurityCatalog
{
    /// <summary>
    /// The matching rules over the (cached) catalog and the given funds (<see cref="FundSecurityResolver"/>), shared by the
    /// live import and the backfill of stored lines.
    /// </summary>
    Task<FundSecurityResolver> GetResolverAsync(
        IReadOnlyList<FundIdentity> funds,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<FundInstrumentRef>> SearchAsync(
        string query,
        FundInstrumentSearchKind kind,
        int limit,
        CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, FundInstrumentRef>> GetManyAsync(
        IReadOnlyCollection<Guid> tradingInstrumentIds,
        CancellationToken cancellationToken);
}

/// <summary>
/// An admin decision for one normalized security name: the instrument it is, another line it continues (a partly paid
/// «۵۰٪ تادیه» line linked to its main symbol, OQ-310), or that it has no listed symbol (BUG-095: «شمش طلا»); such a
/// line keeps its report name and is not counted as unresolved.
/// </summary>
public sealed record FundSecurityMapping(
    string NormalizedName,
    Guid? TradingInstrumentId,
    string? Symbol,
    string? LinkedName,
    bool NoListedSymbol = false,
    bool Unmapped = false)
{
    /// <summary>
    /// Feature 206 (OQ-531): an admin took the mapping off. The name is decided (the matching rules do not run for it) and
    /// stays without an instrument until an admin maps it again.
    /// </summary>
    public static FundSecurityMapping UnmappedOf(string normalizedName) => new(normalizedName, null, null, null, Unmapped: true);

    /// <summary>Whether the decision gives the line an instrument, a linked main name or «نماد بورسی ندارد».</summary>
    public bool Settles => !Unmapped;

    /// <summary>The key under which a line is matched across months and aggregated on the card.</summary>
    public string Key => TradingInstrumentId is { } id ? $"i:{id:N}" : $"n:{LinkedName ?? NormalizedName}";
}

/// <param name="Symbol">The fund's exchange symbol; null for a fund that has none (change «unlisted-funds»).</param>
/// <param name="CodalSymbol">
/// The Codal symbol its portfolio letters are published under: an umbrella fund's symbol for a sub-fund, or the only symbol
/// of an unlisted fund. Null: its own symbol.
/// </param>
public sealed record FundIdentity(
    Guid FundId,
    string NameInReports,
    string? OfficialName,
    string? Symbol,
    Guid? TradingInstrumentId,
    IReadOnlyList<string> Aliases,
    string? CodalSymbol = null)
{
    /// <summary>Change «unlisted-funds»: a fund with no exchange symbol, registered by its name.</summary>
    public bool IsUnlisted => string.IsNullOrWhiteSpace(Symbol);
}

public sealed record StoredFundReportRef(
    Guid ReportId,
    Guid FundId,
    DateOnly PeriodEndDate,
    string? PeriodEndJalali,
    int Revision,
    bool IsActive,
    string FileSha256);

public enum FundImportPreviewStatus
{
    Open,
    Confirmed
}

public sealed record FundPortfolioImportPreviewRecord(
    Guid Id,
    string FileSha256,
    string OriginalFileName,
    long SizeBytes,
    string ActorId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    FundImportPreviewStatus Status,
    Guid? ConfirmedReportId,
    string? ConfirmedOutcome);

/// <summary>A month-end holding of a stored report, before the current mappings are applied.</summary>
public sealed record FundStoredPosition(string NormalizedName, Guid? TradingInstrumentId, decimal EndingQuantity);

public sealed record FundPortfolioImportCommit(
    Guid PreviewId,
    Guid ReportId,
    FundIdentity Fund,
    bool IsNewFund,
    FundMonthlyDisclosure Disclosure,
    string FileSha256,
    string OriginalFileName,
    long SizeBytes,
    int Revision,
    Guid? SupersedesReportId,
    string ActorId,
    DateTimeOffset ImportedAtUtc,
    string CorrelationId,
    IReadOnlyDictionary<string, Guid> ResolvedInstruments,
    IReadOnlyList<FundSecurityMapping> NewMappings,
    IReadOnlyList<FundDisclosureIssue> Issues,
    bool IsRebuild = false);

public sealed record FundAdminSummary(
    FundIdentity Fund,
    int MonthsOnFile,
    DateOnly? LastPeriodEnd,
    string? LastPeriodEndJalali,
    int UnresolvedLinesInLastReport);

public sealed record FundAdminReport(
    Guid ReportId,
    DateOnly PeriodEndDate,
    string? PeriodEndJalali,
    int Revision,
    bool IsActive,
    string OriginalFileName,
    string? ImportedByActorId,
    DateTimeOffset ImportedAtUtc,
    int LineCount,
    int IssueCount,
    int UnresolvedCount,
    bool IsIncomplete = false);

/// <summary>A stored report as it was when an admin deleted it (change delete-report).</summary>
public sealed record FundDeletedReport(
    Guid ReportId,
    Guid FundId,
    DateOnly? PeriodEndDate,
    string? PeriodEndJalali,
    int Revision,
    bool WasActive,
    string OriginalFileName,
    int LineCount);

/// <summary>Thrown by the store when a unique rule (one active report per fund and month, one fund per symbol) is hit concurrently.</summary>
public sealed class FundPortfolioImportConflictException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Feature 179: persistence of the monthly import (FinancialProviderDbContext).</summary>
public interface IFundPortfolioImportStore
{
    Task SaveWorkbookFileAsync(string fileSha256, byte[] content, string originalFileName, string contentType, DateTimeOffset nowUtc, CancellationToken cancellationToken);
    Task<byte[]?> GetWorkbookFileAsync(string fileSha256, CancellationToken cancellationToken);

    Task CreatePreviewAsync(FundPortfolioImportPreviewRecord preview, CancellationToken cancellationToken);
    Task<FundPortfolioImportPreviewRecord?> GetPreviewAsync(Guid previewId, CancellationToken cancellationToken);
    Task MarkPreviewConfirmedAsync(Guid previewId, Guid reportId, string outcome, CancellationToken cancellationToken);

    /// <summary>Deletes expired open previews and workbook files no report or open preview uses. Returns the previews deleted.</summary>
    Task<int> DeleteExpiredPreviewsAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken);

    Task<IReadOnlyList<FundIdentity>> GetFundsAsync(CancellationToken cancellationToken);
    Task<FundIdentity?> GetFundAsync(Guid fundId, CancellationToken cancellationToken);
    Task UpdateFundIdentityAsync(FundIdentity identity, DateTimeOffset nowUtc, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<string, FundSecurityMapping>> GetMappingsAsync(IReadOnlyCollection<string> normalizedNames, CancellationToken cancellationToken);

    Task<StoredFundReportRef?> FindReportByFileAsync(string fileSha256, CancellationToken cancellationToken);
    Task<StoredFundReportRef?> GetActiveReportAsync(Guid fundId, DateOnly periodEndDate, CancellationToken cancellationToken);
    Task<int> GetLatestRevisionAsync(Guid fundId, DateOnly periodEndDate, CancellationToken cancellationToken);

    /// <summary>The month-end holdings of the latest active report before <paramref name="periodEndDate"/>, or null when there is none.</summary>
    Task<(StoredFundReportRef Report, IReadOnlyList<FundStoredPosition> Positions)?> GetPreviousMonthAsync(
        Guid fundId, DateOnly periodEndDate, CancellationToken cancellationToken);

    /// <summary>Saves everything of one import in one transaction. Throws <see cref="FundPortfolioImportConflictException"/> on a unique conflict.</summary>
    Task CommitImportAsync(FundPortfolioImportCommit commit, CancellationToken cancellationToken);

    Task<IReadOnlyList<FundAdminSummary>> ListFundSummariesAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<FundAdminReport>> ListReportsAsync(Guid fundId, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes one report of the fund and every row of it in one transaction, with an audit row; the workbook file goes
    /// when nothing else uses it. Other revisions of the month are left as they are. Null when the fund has no such
    /// monthly-import report.
    /// </summary>
    Task<FundDeletedReport?> DeleteReportAsync(
        Guid fundId, Guid reportId, string actorId, string correlationId, DateTimeOffset nowUtc, CancellationToken cancellationToken);
}

/// <summary>Told when funds or their reports change, so cached fund names are reloaded (slice 2).</summary>
public interface IFundPortfolioChangeNotifier
{
    void FundsChanged();
}
