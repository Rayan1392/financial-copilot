using System.Globalization;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion;

/// <summary>
/// Feature 144 change «market-share-count-eps-basis»: the share count of a company's main instrument, read from
/// what Feature 177 stored on <c>TradingInstruments</c>. The instrument is matched by the company's own instrument
/// code and ISIN, so a rights instrument of the same company, which has its own code, is never used. The wait is
/// bounded and a failed read gives no result, so the report is still produced on the statement basis.
/// </summary>
public sealed class EfCoreIssuedShareCountReader(
    FinancialIngestionDbContext dbContext,
    ILogger<EfCoreIssuedShareCountReader> logger,
    TimeSpan? timeout = null) : IIssuedShareCountReader
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(2);

    public async Task<IssuedShareCount?> FindAsync(Guid companyId, CancellationToken cancellationToken = default)
    {
        // A source built with its delay is already cancelled for a zero delay; CancelAfter would only schedule it.
        using var deadline = new CancellationTokenSource(timeout ?? DefaultTimeout);
        using var bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        try
        {
            return await ReadAsync(companyId, bounded.Token);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception,
                "Market share count read failed for company {CompanyId}; the statement share basis is used.", companyId);
            return null;
        }
    }

    private async Task<IssuedShareCount?> ReadAsync(Guid companyId, CancellationToken cancellationToken)
    {
        var company = await dbContext.Companies.AsNoTracking()
            .Where(row => row.Id == companyId)
            .Select(row => new { row.InstrumentCode, row.SymbolIsin })
            .FirstOrDefaultAsync(cancellationToken);
        if (!long.TryParse(company?.InstrumentCode?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture,
                out var instrumentCode))
            return null;

        var instruments = await dbContext.TradingInstruments.AsNoTracking()
            .Where(row => row.InstrumentCode == instrumentCode)
            .Select(row => new { row.InstrumentIsin, row.TotalShares, row.TotalSharesObservedAt })
            .ToListAsync(cancellationToken);
        var companyIsin = NormalizeIsin(company!.SymbolIsin);
        var matches = instruments
            .Where(row => companyIsin.Length == 0 || NormalizeIsin(row.InstrumentIsin).Length == 0 ||
                          NormalizeIsin(row.InstrumentIsin) == companyIsin)
            .Where(row => row.TotalShares is > 0m)
            .ToList();
        if (matches.Select(row => row.TotalShares).Distinct().Count() != 1)
            return null;

        return new IssuedShareCount(matches[0].TotalShares!.Value, matches.Max(row => row.TotalSharesObservedAt));
    }

    private static string NormalizeIsin(string? isin) => isin?.Trim().ToUpperInvariant() ?? string.Empty;
}

internal sealed class MarketShareBasisLogObserver(ILogger<MarketShareBasisLogObserver> logger) : IMarketShareBasisObserver
{
    public void Applied(string companySymbol, decimal? statementShareCountThousand, decimal marketShareCountThousand,
        DateTimeOffset? observedAt) =>
        logger.LogInformation(
            "Quarterly EPS of {Symbol} uses the market share count {MarketThousand} thousand shares " +
            "(statement {StatementThousand}, first seen {ObservedAt}).",
            companySymbol, marketShareCountThousand, statementShareCountThousand, observedAt);
}
