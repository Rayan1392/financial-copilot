using FinancialCopilot.Domain.Financial.Ime;

namespace FinancialCopilot.Application.FinancialData.Ime;

public sealed record ImeMappedCompanyView(Guid CompanyId, string Name, string? CompanySymbol, string ProviderName, string ExternalCompanyId);

/// <summary>A producer row of the admin list.</summary>
public sealed record ImeProducerListItem(
    Guid Id,
    string Code,
    string DisplayName,
    ImeProducerStatus Status,
    string? LastSymbol,
    DateTimeOffset FirstSeenAt,
    DateTimeOffset LastSeenAt,
    ImeMappedCompanyView? Company,
    decimal SoldValueLast90DaysThousandRial,
    int TradesLast90Days,
    int SuggestionCount);

public sealed record ImeProducerListPage(int Total, int Page, int PageSize, IReadOnlyList<ImeProducerListItem> Items);

public sealed record ImeProducerFilter(ImeProducerStatus? Status, string? Search, int Page = 1, int PageSize = 50);

public sealed record ImeProducerNameView(string SourceName, string NormalizedName, bool Accepted, DateTimeOffset FirstSeenAt, DateTimeOffset LastSeenAt);

public sealed record ImeProducerMappingView(
    Guid Id, ImeMappedCompanyView Company, bool IsActive, string Source, string MappedBy, DateTimeOffset MappedAt, string? UpdatedBy, DateTimeOffset? UpdatedAt);

public sealed record ImeProducerReviewView(string Decision, string Actor, string? Note, DateTimeOffset At, IReadOnlyList<string> AcceptedNames);

public sealed record ImeProductView(string Symbol, string? GoodsName, string? Unit, DateOnly LastTradeDate, int Trades, decimal SoldQuantity, decimal SoldValueThousandRial);

public sealed record ImeProducerDetail(
    ImeProducerListItem Producer,
    IReadOnlyList<ImeProducerNameView> Names,
    IReadOnlyList<ImeProducerMappingView> Mappings,
    IReadOnlyList<ImeProducerReviewView> Reviews,
    IReadOnlyList<ImeProductView> Products,
    IReadOnlyList<ImeCompanyCandidate> Suggestions);

public sealed record ImeImportRequestView(
    Guid Id,
    ImeImportKind Kind,
    DateOnly From,
    DateOnly To,
    ImeImportStatus Status,
    string RequestedBy,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    int Attempts,
    int? HttpStatus,
    int DurationMs,
    int RowsReceived,
    int RowsRejected,
    int RowsInserted,
    int RowsExisting,
    int MappedRows,
    int UnmappedRows,
    int ConflictRows,
    int MismatchRows,
    long? RawBodyBytes,
    bool RawBodyKept,
    string? Error)
{
    public ImeMarket Market { get; init; } = ImeMarket.Physical;
}

public sealed record ImeDayCount(DateOnly TradeDate, int Rows, int SoldRows, decimal SoldValueThousandRial, decimal MappedValueThousandRial);

/// <summary>The «پوشش داده» tab (Feature 205 FR-14).</summary>
public sealed record ImeCoverageView(
    DateOnly? FirstTradeDate,
    DateOnly? LastTradeDate,
    DateOnly? LastSuccessfulScheduledDay,
    long TotalTrades,
    int Producers,
    int MappedProducers,
    int ConflictProducers,
    IReadOnlyList<ImeDayCount> LastDays,
    IReadOnlyList<ImeImportRequestView> RecentRequests,
    IReadOnlyList<ImeBackfillRunView> BackfillRuns,
    IReadOnlyList<ImeBackfillMonthView> BackfillMonths,
    IReadOnlyList<ImeProducerListItem> TopUnmappedProducers);

/// <summary>An unmapped producer whose name matches exactly one company row: a candidate for bulk confirmation.</summary>
public sealed record ImeBulkSuggestion(ImeProducerListItem Producer, ImeCompanyCandidate Company);

/// <summary>Read side of the admin page; no business rule lives here.</summary>
public interface IImeAdminQueries
{
    Task<ImeProducerListPage> ListProducersAsync(ImeProducerFilter filter, CancellationToken cancellationToken);

    Task<ImeProducerDetail?> GetProducerAsync(Guid id, CancellationToken cancellationToken);

    Task<ImeCoverageView> CoverageAsync(int earliestYearMonth, CancellationToken cancellationToken);

    Task<ImeImportRequestView?> GetRequestAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Unmapped producers (no name conflict) with exactly one suggested company row, by 90-day sold value.</summary>
    Task<IReadOnlyList<ImeBulkSuggestion>> BulkSuggestionsAsync(int limit, CancellationToken cancellationToken);
}
