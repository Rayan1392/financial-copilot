using System.Text.Json;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.Providers.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;

/// <summary>
/// Change 179 «unlisted-funds» (OQ-373 a): moves a Codal symbol out of <c>FundSymbol</c> for monthly-disclosure funds with no
/// market instrument. Idempotent: a changed row no longer has a symbol, so a second run finds nothing.
/// </summary>
public sealed class EfCoreUnlistedFundCleanupStore(FinancialProviderDbContext db) : IUnlistedFundCleanupStore
{
    private const string Provider = FundMonthlyDisclosureProfile.ProviderName;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<UnlistedFundCleanupCandidate>> GetCandidatesAsync(CancellationToken cancellationToken)
    {
        var rows = await db.InvestmentFunds.AsNoTracking()
            .Where(row => row.ProviderName == Provider && row.TradingInstrumentId == null && row.FundSymbol != null)
            .OrderBy(row => row.FundSymbol)
            .ToListAsync(cancellationToken);
        return rows.Where(row => !string.IsNullOrWhiteSpace(row.FundSymbol))
            .Select(row => new UnlistedFundCleanupCandidate(row.Id, row.FundName, row.FundSymbol!, row.CodalSymbol, ReadAliases(row.AliasesJson)))
            .ToArray();
    }

    public async Task<int> ApplyAsync(IReadOnlyList<UnlistedFundCleanupItem> plan, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var ids = plan.Select(item => item.FundId).ToArray();
            var rows = await db.InvestmentFunds
                .Where(row => ids.Contains(row.Id) && row.ProviderName == Provider && row.TradingInstrumentId == null && row.FundSymbol != null)
                .ToListAsync(cancellationToken);
            var changed = 0;
            foreach (var item in plan)
            {
                var row = rows.FirstOrDefault(candidate => candidate.Id == item.FundId);
                if (row is null || !string.Equals(row.FundSymbol?.Trim(), item.CurrentSymbol, StringComparison.Ordinal)) continue;
                row.CodalSymbol = item.CodalSymbolAfter.Length > 40 ? item.CodalSymbolAfter[..40] : item.CodalSymbolAfter;
                if (item.AliasAdded is { } alias)
                {
                    var aliases = ReadAliases(row.AliasesJson).ToList();
                    if (!aliases.Contains(alias, StringComparer.Ordinal)) aliases.Add(alias);
                    row.AliasesJson = JsonSerializer.Serialize(aliases, Json);
                }

                row.FundSymbol = null;
                row.UpdatedAtUtc = nowUtc;
                changed++;
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return changed;
        });
    }

    private static IReadOnlyList<string> ReadAliases(string json)
    {
        try { return JsonSerializer.Deserialize<string[]>(json, Json) ?? []; }
        catch (JsonException) { return []; }
    }
}
