using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Domain.Financial.Options.RiskFreeRates;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.Options;

/// <summary>Risk-free rate history in <c>RiskFreeRates</c> (Feature 169).</summary>
public sealed class EfCoreRiskFreeRateStore(
    FinancialIngestionDbContext dbContext,
    TimeProvider timeProvider) : IRiskFreeRateProvider, IRiskFreeRateStore
{
    public async Task<RiskFreeRate?> GetEffectiveRateAsync(DateOnly valuationDate, CancellationToken cancellationToken)
    {
        var row = await dbContext.RiskFreeRates.AsNoTracking()
            .Where(rate => rate.EffectiveFrom <= valuationDate)
            .OrderByDescending(rate => rate.EffectiveFrom)
            .ThenByDescending(rate => rate.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        return row is null
            ? null
            : RiskFreeRate.FromStored(row.AnnualEffectiveRate, row.EffectiveFrom, row.Source, row.Note);
    }

    public async Task<StoredRiskFreeRate> AddAsync(RiskFreeRate rate, string setBy, CancellationToken cancellationToken)
    {
        var row = new RiskFreeRateRow
        {
            Id = Guid.NewGuid(),
            EffectiveFrom = rate.EffectiveFrom,
            AnnualEffectiveRate = rate.AnnualEffectiveRate,
            Source = rate.Source,
            Note = rate.Note,
            SetBy = setBy,
            CreatedAt = timeProvider.GetUtcNow()
        };
        dbContext.RiskFreeRates.Add(row);
        await dbContext.SaveChangesAsync(cancellationToken);
        return new StoredRiskFreeRate(
            row.Id, row.AnnualEffectiveRate, row.EffectiveFrom, row.Source, row.Note, row.SetBy, row.CreatedAt);
    }
}
