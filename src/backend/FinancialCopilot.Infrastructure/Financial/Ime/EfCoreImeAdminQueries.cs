using FinancialCopilot.Application.FinancialData.Ime;
using FinancialCopilot.Domain.Financial.Ime;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.Ime;

/// <summary>Read side of the «بورس کالا» admin page (Feature 205 A9/FR-14).</summary>
public sealed class EfCoreImeAdminQueries(
    FinancialIngestionDbContext db,
    IImeCompanyDirectory companies,
    IImeBackfillStore backfill,
    TimeProvider timeProvider) : IImeAdminQueries
{
    public async Task<ImeProducerListPage> ListProducersAsync(ImeProducerFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 200);
        var query = db.ImeProducers.AsNoTracking();
        if (filter.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(row => row.Status == name);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var text = filter.Search.Trim();
            var upper = text.ToUpperInvariant();
            query = query.Where(row => row.ProducerCode.Contains(upper) || row.ProducerName.Contains(text) ||
                                       (row.LastObservedSymbol != null && row.LastObservedSymbol.Contains(upper)));
        }

        var since = ImeSchedule.TehranDate(timeProvider.GetUtcNow()).AddDays(-90);
        var trades = db.ImeTrades.AsNoTracking().Where(trade => trade.TradeDate >= since && trade.Quantity > 0);

        var total = await query.CountAsync(cancellationToken);
        // Correlated scalar subqueries: PostgreSQL cannot be given a left join onto a grouped subquery by EF Core.
        var rows = await query
            .Select(producer => new
            {
                producer,
                Value = trades.Where(trade => trade.ImeProducerId == producer.Id).Sum(trade => trade.ValueThousandRial ?? 0),
                Trades = trades.Count(trade => trade.ImeProducerId == producer.Id)
            })
            .OrderByDescending(row => row.Value)
            .ThenBy(row => row.producer.ProducerCode)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = await ToItemsAsync(rows.Select(row => (row.producer, row.Value, row.Trades)).ToList(), cancellationToken);
        return new ImeProducerListPage(total, page, pageSize, items);
    }

    public async Task<ImeProducerDetail?> GetProducerAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await db.ImeProducers.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (row is null) return null;

        var since = ImeSchedule.TehranDate(timeProvider.GetUtcNow()).AddDays(-90);
        var recent = await db.ImeTrades.AsNoTracking()
            .Where(trade => trade.ImeProducerId == id && trade.TradeDate >= since && trade.Quantity > 0)
            .GroupBy(_ => 1)
            .Select(group => new { Value = group.Sum(trade => trade.ValueThousandRial ?? 0), Trades = group.Count() })
            .SingleOrDefaultAsync(cancellationToken);
        var item = (await ToItemsAsync([(row, recent?.Value ?? 0, recent?.Trades ?? 0)], cancellationToken)).Single();

        var names = await db.ImeProducerNames.AsNoTracking().Where(name => name.ImeProducerId == id)
            .OrderByDescending(name => name.LastSeenAtUtc).ToListAsync(cancellationToken);
        var mappingRows = await db.ImeProducerCompanyMappings.AsNoTracking().Where(mapping => mapping.ImeProducerId == id)
            .OrderByDescending(mapping => mapping.MappedAtUtc).ToListAsync(cancellationToken);
        var mappedCompanies = await CompaniesAsync(mappingRows.Select(mapping => mapping.CompanyId), cancellationToken);
        var reviews = await db.ImeProducerReviews.AsNoTracking().Where(review => review.ImeProducerId == id)
            .OrderByDescending(review => review.ReviewedAtUtc).ToListAsync(cancellationToken);
        var products = await db.ImeTrades.AsNoTracking()
            .Where(trade => trade.ImeProducerId == id)
            .GroupBy(trade => trade.Symbol)
            .Select(group => new
            {
                Symbol = group.Key,
                GoodsName = group.Max(trade => trade.GoodsName),
                Unit = group.Max(trade => trade.Unit),
                LastTradeDate = group.Max(trade => trade.TradeDate),
                Trades = group.Count(trade => trade.Quantity > 0),
                Quantity = group.Sum(trade => trade.Quantity > 0 ? trade.Quantity ?? 0 : 0),
                Value = group.Sum(trade => trade.Quantity > 0 ? trade.ValueThousandRial ?? 0 : 0)
            })
            .OrderByDescending(product => product.LastTradeDate)
            .Take(50)
            .ToListAsync(cancellationToken);

        var directory = await companies.ListWithSymbolAsync(cancellationToken);
        var suggestions = row.Status == nameof(ImeProducerStatus.Mapped)
            ? []
            : ImeMappingSuggester.Suggest(names.Select(name => name.SourceName).Append(row.ProducerName), directory);

        return new ImeProducerDetail(
            item,
            names.Select(name => new ImeProducerNameView(name.SourceName, name.NormalizedName, name.Accepted, name.FirstSeenAtUtc, name.LastSeenAtUtc)).ToList(),
            mappingRows.Select(mapping => new ImeProducerMappingView(
                mapping.Id,
                mappedCompanies.TryGetValue(mapping.CompanyId, out var company) ? company : new ImeMappedCompanyView(mapping.CompanyId, "?", null, "?", "?"),
                mapping.IsActive, mapping.MappingSource, mapping.MappedBy, mapping.MappedAtUtc, mapping.UpdatedBy, mapping.UpdatedAtUtc)).ToList(),
            reviews.Select(review => new ImeProducerReviewView(
                review.Decision, review.Actor, review.Note, review.ReviewedAtUtc,
                review.AcceptedNames.Split(" | ", StringSplitOptions.RemoveEmptyEntries))).ToList(),
            products.Select(product => new ImeProductView(
                product.Symbol, product.GoodsName, product.Unit, product.LastTradeDate, product.Trades, product.Quantity, product.Value)).ToList(),
            suggestions);
    }

    public async Task<ImeCoverageView> CoverageAsync(int earliestYearMonth, CancellationToken cancellationToken)
    {
        var first = await db.ImeTrades.AsNoTracking().OrderBy(trade => trade.TradeDate).Select(trade => (DateOnly?)trade.TradeDate).FirstOrDefaultAsync(cancellationToken);
        var last = await db.ImeTrades.AsNoTracking().OrderByDescending(trade => trade.TradeDate).Select(trade => (DateOnly?)trade.TradeDate).FirstOrDefaultAsync(cancellationToken);
        var total = await db.ImeTrades.AsNoTracking().LongCountAsync(cancellationToken);
        var succeeded = nameof(ImeImportStatus.Succeeded);
        var scheduled = new[] { nameof(ImeImportKind.ScheduledAfternoon), nameof(ImeImportKind.ScheduledMorning) };
        var physical = nameof(ImeMarket.Physical);
        var lastScheduled = await db.ImeImportRequests.AsNoTracking()
            .Where(request => request.Market == physical && request.Status == succeeded && scheduled.Contains(request.Kind))
            .OrderByDescending(request => request.ToDate)
            .Select(request => (DateOnly?)request.ToDate)
            .FirstOrDefaultAsync(cancellationToken);
        var statusCounts = await db.ImeProducers.AsNoTracking().GroupBy(row => row.Status)
            .Select(group => new { group.Key, Count = group.Count() }).ToListAsync(cancellationToken);

        var since = (last ?? ImeSchedule.TehranDate(timeProvider.GetUtcNow())).AddDays(-45);
        // Order on the group key before projecting: EF Core cannot order by a member of a constructed record.
        // The day table is the physical floors' health; export rows are counted in their own requests.
        var dayRows = await db.ImeTrades.AsNoTracking()
            .Where(trade => trade.Market == physical && trade.TradeDate >= since)
            .GroupBy(trade => trade.TradeDate)
            .OrderByDescending(group => group.Key)
            .Take(30)
            .Select(group => new
            {
                TradeDate = group.Key,
                Rows = group.Count(),
                SoldRows = group.Count(trade => trade.Quantity > 0),
                SoldValue = group.Sum(trade => trade.Quantity > 0 ? trade.TotalPrice ?? 0 : 0),
                MappedValue = group.Sum(trade => trade.Quantity > 0 && trade.ResolvedCompanyId != null ? trade.TotalPrice ?? 0 : 0)
            })
            .ToListAsync(cancellationToken);
        var days = dayRows.Select(day => new ImeDayCount(day.TradeDate, day.Rows, day.SoldRows, day.SoldValue, day.MappedValue)).ToList();

        var requests = await RequestViewsAsync(db.ImeImportRequests.AsNoTracking().OrderByDescending(request => request.StartedAt).Take(30), cancellationToken);
        var runs = await backfill.ListRunsAsync(5, cancellationToken);
        var lastFullMonth = ImeShamsiDate.PreviousMonth(ImeShamsiDate.YearMonthOf(ImeSchedule.TehranDate(timeProvider.GetUtcNow())));
        var months = (await backfill.MonthsAsync(ImeMarket.Physical, lastFullMonth, earliestYearMonth, cancellationToken))
            .Concat(await backfill.MonthsAsync(ImeMarket.Export, lastFullMonth, earliestYearMonth, cancellationToken))
            .ToList();
        var unmapped = await ListProducersAsync(new ImeProducerFilter(ImeProducerStatus.Unmapped, null, 1, 20), cancellationToken);

        int Count(ImeProducerStatus status) => statusCounts.FirstOrDefault(item => item.Key == status.ToString())?.Count ?? 0;
        return new ImeCoverageView(
            first, last, lastScheduled, total, statusCounts.Sum(item => item.Count), Count(ImeProducerStatus.Mapped), Count(ImeProducerStatus.Conflict),
            days, requests, runs, months, unmapped.Items.Where(item => item.SoldValueLast90DaysThousandRial > 0).ToList());
    }

    public async Task<ImeImportRequestView?> GetRequestAsync(Guid id, CancellationToken cancellationToken)
    {
        return (await RequestViewsAsync(db.ImeImportRequests.AsNoTracking().Where(request => request.Id == id), cancellationToken)).SingleOrDefault();
    }

    public async Task<IReadOnlyList<ImeBulkSuggestion>> BulkSuggestionsAsync(int limit, CancellationToken cancellationToken)
    {
        // A few hundred producers in all; read the unmapped ones page by page (bounded) and match them in memory.
        const int pageSize = 200, maxPages = 10;
        var unmapped = new List<ImeProducerListItem>();
        for (var page = 1; page <= maxPages; page++)
        {
            var batch = await ListProducersAsync(new ImeProducerFilter(ImeProducerStatus.Unmapped, null, page, pageSize), cancellationToken);
            unmapped.AddRange(batch.Items.Where(item => item.SuggestionCount == 1));
            if (page * pageSize >= batch.Total) break;
        }

        if (unmapped.Count == 0) return [];
        var index = ImeMappingSuggester.Index(await companies.ListWithSymbolAsync(cancellationToken));
        return unmapped
            .Select(item => (item, candidates: ImeMappingSuggester.Suggest([item.DisplayName], index, 2)))
            .Where(pair => pair.candidates.Count == 1)
            .OrderByDescending(pair => pair.item.SoldValueLast90DaysThousandRial)
            .Take(Math.Clamp(limit, 1, 500))
            .Select(pair => new ImeBulkSuggestion(pair.item, pair.candidates[0]))
            .ToList();
    }

    private async Task<IReadOnlyList<ImeProducerListItem>> ToItemsAsync(
        IReadOnlyList<(ImeProducerRow Producer, decimal Value, int Trades)> rows, CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.Producer.Id).ToList();
        var active = await db.ImeProducerCompanyMappings.AsNoTracking()
            .Where(mapping => mapping.IsActive && ids.Contains(mapping.ImeProducerId))
            .ToDictionaryAsync(mapping => mapping.ImeProducerId, mapping => mapping.CompanyId, cancellationToken);
        var mapped = await CompaniesAsync(active.Values, cancellationToken);

        ILookup<string, ImeCompanyCandidate>? index = null;
        if (rows.Any(row => row.Producer.Status != nameof(ImeProducerStatus.Mapped)))
            index = ImeMappingSuggester.Index(await companies.ListWithSymbolAsync(cancellationToken));

        return rows.Select(row =>
        {
            var producer = row.Producer;
            var company = active.TryGetValue(producer.Id, out var companyId) && mapped.TryGetValue(companyId, out var view) ? view : null;
            var suggestions = index is null || producer.Status == nameof(ImeProducerStatus.Mapped)
                ? 0
                : ImeMappingSuggester.Suggest([producer.ProducerName], index).Count;
            return new ImeProducerListItem(
                producer.Id, producer.ProducerCode, producer.ProducerName, Enum.Parse<ImeProducerStatus>(producer.Status), producer.LastObservedSymbol,
                producer.FirstSeenAtUtc, producer.LastSeenAtUtc, company, row.Value, row.Trades, suggestions);
        }).ToList();
    }

    private async Task<Dictionary<Guid, ImeMappedCompanyView>> CompaniesAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var list = ids.Distinct().ToList();
        if (list.Count == 0) return [];
        return await db.Companies.AsNoTracking().Where(row => list.Contains(row.Id))
            .ToDictionaryAsync(
                row => row.Id,
                row => new ImeMappedCompanyView(row.Id, row.Name, row.CompanySymbol, row.ProviderName, row.ExternalCompanyId),
                cancellationToken);
    }

    /// <summary>Projects request rows without loading their raw bodies.</summary>
    private static async Task<List<ImeImportRequestView>> RequestViewsAsync(IQueryable<ImeImportRequestRow> rows, CancellationToken cancellationToken) =>
        (await rows.Select(row => new
            {
                row.Id, row.Market, row.Kind, row.FromDate, row.ToDate, row.Status, row.RequestedBy, row.StartedAt, row.FinishedAt, row.Attempts,
                row.HttpStatus, row.DurationMs, row.RowsReceived, row.RowsRejected, row.RowsInserted, row.RowsExisting, row.MappedRows,
                row.UnmappedRows, row.ConflictRows, row.MismatchRows, row.RawBodyBytes, Kept = row.RawBodyGzip != null, row.Error
            })
            .ToListAsync(cancellationToken))
            .Select(row => new ImeImportRequestView(
                row.Id, Enum.Parse<ImeImportKind>(row.Kind), row.FromDate, row.ToDate, Enum.Parse<ImeImportStatus>(row.Status), row.RequestedBy,
                row.StartedAt, row.FinishedAt, row.Attempts, row.HttpStatus, row.DurationMs, row.RowsReceived, row.RowsRejected, row.RowsInserted,
                row.RowsExisting, row.MappedRows, row.UnmappedRows, row.ConflictRows, row.MismatchRows, row.RawBodyBytes, row.Kept, row.Error)
            {
                Market = Enum.Parse<ImeMarket>(row.Market)
            })
            .ToList();
}
