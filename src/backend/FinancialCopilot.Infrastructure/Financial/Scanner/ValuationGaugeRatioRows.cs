using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.GreenValueBuyers;
using FinancialCopilot.Domain.Financial.Periods;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.Scanner;

/// <summary>
/// Change scanner-pe-from-gauges (BUG-162) and BUG-166: today's P/E and P/S of each company's share from the stored
/// valuation gauges (matched by ISIN), as derived-metric rows. The derived metrics hold no P/E rows in production, so
/// the scanner and the single-symbol lookup both read the ratios here. A non-positive ratio (loss-making share) has no
/// meaningful P/E and is left out.
/// </summary>
internal static class ValuationGaugeRatioRows
{
    /// <returns>Null when no gauge reader is wired, no ratio is needed or there are no companies.</returns>
    public static async Task<List<DerivedMetricRow>?> ReadAsync(
        FinancialIngestionDbContext dbContext,
        IGreenValuationSourceReader? valuationGauges,
        IReadOnlyCollection<string> requiredCodes,
        IReadOnlyList<NormalizedCompanyRow> companyRows,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var codes = requiredCodes.Where(code => TechnicalScreenCapabilityExecutor.GaugeRatios.ContainsKey(code)).ToList();
        if (valuationGauges is null || codes.Count == 0 || companyRows.Count == 0)
            return null;

        var gauges = (await valuationGauges.ReadAsync(cancellationToken)).Rows
            .Where(row => !string.IsNullOrWhiteSpace(row.Isin))
            .GroupBy(row => row.Isin.Trim().ToUpperInvariant(), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var companyIds = companyRows.Select(company => company.Id).ToList();
        var externalById = companyRows.ToDictionary(company => company.Id, company => company.ExternalCompanyId);
        var links = (await dbContext.TradingInstruments.AsNoTracking()
                .Where(instrument => instrument.NormalizedCompanyId != null && companyIds.Contains(instrument.NormalizedCompanyId.Value))
                .Select(instrument => new { instrument.InstrumentIsin, instrument.InstrumentCode, CompanyId = instrument.NormalizedCompanyId!.Value })
                .ToListAsync(cancellationToken))
            .Where(link => !string.IsNullOrWhiteSpace(link.InstrumentIsin) && gauges.ContainsKey(link.InstrumentIsin.Trim().ToUpperInvariant()))
            .GroupBy(link => externalById[link.CompanyId], StringComparer.OrdinalIgnoreCase)
            .Select(group => (ExternalCompanyId: group.Key,
                Gauge: gauges[group.OrderBy(link => link.InstrumentCode).First().InstrumentIsin.Trim().ToUpperInvariant()]))
            .ToList();

        return (from link in links
            from code in codes
            let value = TechnicalScreenCapabilityExecutor.GaugeRatios[code](link.Gauge)
            where value is > 0m
            let observed = link.Gauge.GaugesFetchedAtUtc ?? now
            select new DerivedMetricRow
            {
                Id = Guid.Empty,
                ExternalCompanyId = link.ExternalCompanyId,
                MetricCode = code,
                MetricVersion = "v1",
                CalculationPolicyVersion = "valuation-gauge",
                PeriodType = nameof(FiscalPeriodType.LatestTradingDay),
                PeriodStart = DateOnly.FromDateTime(observed.UtcDateTime),
                PeriodEnd = DateOnly.FromDateTime(observed.UtcDateTime),
                Value = value,
                Unit = "Ratio",
                ObservedAt = observed,
                LastSynchronizedAt = now
            }).ToList();
    }
}
