using System.Globalization;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData.ProductionSales;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.NadpcoApi;

/// <summary>
/// Reads the product line items of one company for the production and sales quantity answer, through the same
/// single-month source rule as the sales trend. Every read is bounded by one company and the answer's window.
/// </summary>
internal sealed class EfCoreProductionSalesQuantityReader(
    ICanonicalMonthlyCompanyResolver companies,
    FinancialIngestionDbContext dbContext) : IProductionSalesQuantityReader
{
    private const string ProviderName = NadpcoApiCompanyNormalizer.NadpcoApiProviderName;
    private static readonly PersianCalendar Calendar = new();

    public async Task<ProductionSalesSource?> ReadAsync(string symbol, CancellationToken cancellationToken)
    {
        var resolution = await companies.ResolveAsync(symbol, cancellationToken);
        if (resolution is not { Status: CompanyResolutionStatus.Resolved, Company: { } company }) return null;

        var candidates = dbContext.MonthlyReports.AsNoTracking()
            .Where(report => report.ProviderName == ProviderName &&
                             report.ExternalCompanyId == company.ExternalCompanyId &&
                             report.IsAccepted)
            .Where(MonthlySalesSourceSelection.IsSingleMonthCandidate);
        var latest = await candidates
            .Where(report => report.ReportType == MonthlySalesSourceSelection.ProductSales)
            .MaxAsync(report => (DateOnly?)report.PeriodStart, cancellationToken);
        if (latest is not { } latestStart)
            return Source(company, symbol, null, [], await candidates.AnyAsync(cancellationToken));

        var latestPeriod = ToPeriod(latestStart);
        var first = ProductionSalesQuantityPolicy.WindowStart(latestPeriod);
        var (windowStart, _) = JalaliDateResolver.ResolveMonth(first.Year, (byte)first.Month);
        var reports = await candidates
            .Where(report => report.PeriodStart >= windowStart && report.PeriodStart <= latestStart)
            .ToListAsync(cancellationToken);
        var reportIds = reports.Select(report => report.Id).ToArray();
        var items = (await dbContext.MonthlyReportLineItems.AsNoTracking()
                .Where(item => reportIds.Contains(item.MonthlyReportId))
                .Select(item => new
                {
                    item.MonthlyReportId,
                    item.ProductCode,
                    item.Title,
                    item.Unit,
                    item.ProductionQuantity,
                    item.SalesQuantity,
                    item.SalesAmount
                })
                .ToListAsync(cancellationToken))
            .ToLookup(item => item.MonthlyReportId);

        var rows = reports
            .GroupBy(report => report.PeriodStart)
            .SelectMany(month =>
            {
                var source = MonthlySalesSourceSelection.Choose(month.ToArray(), items.Contains);
                var period = ToPeriod(month.Key);
                return source.UsesProductSales
                    ? source.Reports
                        .SelectMany(report => items[report.Id])
                        .Select(item => new ProductionSalesRow(
                            period,
                            string.IsNullOrWhiteSpace(item.ProductCode) ? item.Title ?? string.Empty : item.ProductCode,
                            item.Unit,
                            item.ProductionQuantity,
                            item.SalesQuantity,
                            item.SalesAmount))
                    : [];
            })
            .ToArray();
        return Source(company, symbol, latestPeriod, rows,
            reports.Any(MonthlySalesSourceSelection.IsSingleMonthServiceSales));
    }

    private static ProductionSalesSource Source(
        ResolvedCompany company,
        string symbol,
        JalaliPeriod? latest,
        IReadOnlyList<ProductionSalesRow> rows,
        bool hasServiceReports) =>
        new(company.ExternalCompanyId,
            company.Ticker ?? company.TseSymbol ?? company.CompanySymbol ?? symbol,
            company.Name,
            latest,
            rows,
            hasServiceReports);

    private static JalaliPeriod ToPeriod(DateOnly date)
    {
        var value = date.ToDateTime(TimeOnly.MinValue);
        return new JalaliPeriod(Calendar.GetYear(value), Calendar.GetMonth(value));
    }
}
