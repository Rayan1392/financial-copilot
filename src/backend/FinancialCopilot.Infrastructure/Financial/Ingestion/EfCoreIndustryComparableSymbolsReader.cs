using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Infrastructure.Financial.Ingestion.CyclicalWavesV2;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion;

/// <summary>
/// BUG-145 FR-6: the shares an industry comparison can answer for, read with the same calculation choice as
/// <see cref="IndustryRelativeValuationReadRepository"/> (latest calculation of each group, Published, and for CyclicalWaves
/// V2 still valid). A member counts only with P/E, P/S and equilibrium percentages. Cached for <see cref="CacheDuration"/>.
/// </summary>
public sealed class EfCoreIndustryComparableSymbolsReader(
    FinancialIngestionDbContext db,
    IMemoryCache cache,
    IOptions<IndustryRelativeValuationOptions>? options = null,
    TimeProvider? timeProvider = null) : IIndustryComparableSymbolsReader
{
    public static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(15);
    private const string CacheKey = "bug145:industry-comparable-symbols";

    public async Task<IReadOnlyList<string>> ReadAsync(CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(CacheKey, out IReadOnlyList<string>? cached) && cached is not null)
            return cached;

        var v2Enabled = options?.Value.CyclicalWavesV2Enabled == true;
        var candidates = db.IndustryRelativeValuationCalculations.AsNoTracking().Where(row => row.GroupId != null);
        candidates = v2Enabled
            ? candidates.Where(row => row.InputSourceVersion == CyclicalWavesV2RelativeValuationInputReader.SourceVersion)
            : candidates.Where(row => row.InputSourceVersion == null && row.Status == "Published" && row.IsSelectedCurrent);
        var latest = await candidates
            .GroupBy(row => row.GroupId)
            .Select(group => group.OrderByDescending(row => row.CalculationDate).ThenByDescending(row => row.CalculationVersion)
                .Select(row => new { row.Id, row.Status, row.ValidUntilUtc }).First())
            .ToListAsync(cancellationToken);
        var now = (timeProvider ?? TimeProvider.System).GetUtcNow();
        var current = latest
            .Where(row => row.Status == "Published" && (!v2Enabled || row.ValidUntilUtc is { } validUntil && validUntil > now))
            .Select(row => row.Id)
            .ToArray();

        var symbols = await db.CompanyIndustryRelativeValuations.AsNoTracking()
            .Where(member => current.Contains(member.CalculationId) &&
                             member.PEPercent != null && member.PSPercent != null && member.EquilibriumPercent != null)
            .Join(db.Companies.AsNoTracking(), member => member.CompanyId, company => company.Id,
                (_, company) => company.Ticker ?? company.TseSymbol ?? company.CompanySymbol)
            .Where(symbol => symbol != null)
            .Distinct()
            .ToListAsync(cancellationToken);

        IReadOnlyList<string> result = symbols.Select(symbol => symbol!).ToArray();
        cache.Set(CacheKey, result, CacheDuration);
        return result;
    }
}
