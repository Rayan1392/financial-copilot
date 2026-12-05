using FinancialCopilot.Application.FinancialData.FundPortfolio.Holders;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.FundPortfolio.Holders;

/// <summary>
/// Feature 180 requirement 4: a company's ordinary-share instruments in the market catalog. The rows linked to the
/// company with an ISIN «IRO…», plus every «IRO…» row of the same issuer code (ISIN characters 5–8), so the IRO1 and IRO3
/// lines and the other boards count as one share. When the company has no linked row, the symbol is looked up. Read only.
/// BUG-095: a linked row without an ISIN is a share row too (the catalog keeps many shares so, and the fund import now
/// matches lines to them); rows whose symbol is only digits are TSETMC codes and are left out.
/// </summary>
public sealed class EfCoreFundShareInstruments(FinancialIngestionDbContext db) : IFundShareInstruments
{
    private const string OrdinaryShare = "IRO";

    public async Task<FundShareRef?> FindAsync(Guid? companyId, string symbol, CancellationToken cancellationToken)
    {
        var linked = companyId is { } id
            ? await db.TradingInstruments.AsNoTracking()
                .Where(row => row.NormalizedCompanyId == id && (row.InstrumentIsin.StartsWith(OrdinaryShare) || row.InstrumentIsin == ""))
                .Select(row => new { row.Id, row.Symbol, row.InstrumentIsin, row.NormalizedCompanyId })
                .ToListAsync(cancellationToken)
            : [];
        linked = linked.Where(row => !FundSecurityName.IsCodeSymbol(row.Symbol)).ToList();
        if (linked.Count == 0)
        {
            var spellings = Spellings(symbol);
            linked = (await db.TradingInstruments.AsNoTracking()
                    .Where(row => spellings.Contains(row.Symbol) && (row.InstrumentIsin.StartsWith(OrdinaryShare) || row.InstrumentIsin == ""))
                    .Select(row => new { row.Id, row.Symbol, row.InstrumentIsin, row.NormalizedCompanyId })
                    .ToListAsync(cancellationToken))
                .Where(row => !FundSecurityName.IsCodeSymbol(row.Symbol))
                .ToList();
        }

        if (linked.Count == 0) return null;

        var issuers = linked.Where(row => row.InstrumentIsin.Length >= 8)
            .Select(row => row.InstrumentIsin.Substring(4, 4).ToUpperInvariant()).Distinct().ToArray();
        var sameIssuer = issuers.Length == 0
            ? []
            : await db.TradingInstruments.AsNoTracking()
                .Where(row => row.InstrumentIsin.StartsWith(OrdinaryShare) && row.InstrumentIsin.Length >= 8 &&
                              issuers.Contains(row.InstrumentIsin.Substring(4, 4).ToUpper()))
                .Select(row => row.Id)
                .ToListAsync(cancellationToken);

        var company = companyId ?? linked.Select(row => row.NormalizedCompanyId).FirstOrDefault(value => value is not null);
        var companyName = company is { } companyKey
            ? await db.Companies.AsNoTracking().Where(row => row.Id == companyKey).Select(row => row.Name).FirstOrDefaultAsync(cancellationToken)
            : null;

        return new FundShareRef(
            symbol,
            string.IsNullOrWhiteSpace(companyName) ? symbol : companyName,
            linked.Select(row => row.Id).Concat(sameIssuer).Distinct().ToArray());
    }

    /// <summary>
    /// Feature 184: <see cref="FindAsync"/>'s rule for many shares at once, each named by the ISIN of one of its boards:
    /// the instruments with that ISIN, the ordinary-share rows linked to the same company (BUG-095: rows without an ISIN
    /// too), and every «IRO…» row of the same issuer code. Rows whose symbol is only digits are left out. Four bounded reads.
    /// </summary>
    /// <returns>ISIN → instrument ids; an ISIN the catalog does not have is left out.</returns>
    public async Task<IReadOnlyDictionary<string, IReadOnlyList<Guid>>> FindByIsinsAsync(
        IReadOnlyCollection<string> isins, CancellationToken cancellationToken)
    {
        var wanted = isins.Select(isin => isin.Trim().ToUpperInvariant()).Where(isin => isin.Length > 0)
            .Distinct(StringComparer.Ordinal).ToArray();
        if (wanted.Length == 0) return new Dictionary<string, IReadOnlyList<Guid>>();
        var own = await db.TradingInstruments.AsNoTracking()
            .Where(row => wanted.Contains(row.InstrumentIsin.Trim().ToUpper()))
            .Select(row => new { row.Id, Isin = row.InstrumentIsin.Trim().ToUpper(), row.NormalizedCompanyId, row.Symbol })
            .ToListAsync(cancellationToken);
        var companies = own.Where(row => row.NormalizedCompanyId is not null).Select(row => row.NormalizedCompanyId!.Value).Distinct().ToArray();
        var linked = companies.Length == 0
            ? []
            : (await db.TradingInstruments.AsNoTracking()
                    .Where(row => row.NormalizedCompanyId != null && companies.Contains(row.NormalizedCompanyId.Value) &&
                                  (row.InstrumentIsin.StartsWith(OrdinaryShare) || row.InstrumentIsin == ""))
                    .Select(row => new { row.Id, row.Symbol, CompanyId = row.NormalizedCompanyId!.Value })
                    .ToListAsync(cancellationToken))
                .Where(row => !FundSecurityName.IsCodeSymbol(row.Symbol))
                .ToList();
        var issuers = wanted.Where(isin => isin.StartsWith(OrdinaryShare, StringComparison.Ordinal) && isin.Length >= 8)
            .Select(isin => isin.Substring(4, 4)).Distinct(StringComparer.Ordinal).ToArray();
        var sameIssuer = issuers.Length == 0
            ? []
            : await db.TradingInstruments.AsNoTracking()
                .Where(row => row.InstrumentIsin.StartsWith(OrdinaryShare) && row.InstrumentIsin.Length >= 8 &&
                              issuers.Contains(row.InstrumentIsin.Substring(4, 4).ToUpper()))
                .Select(row => new { row.Id, Issuer = row.InstrumentIsin.Substring(4, 4).ToUpper() })
                .ToListAsync(cancellationToken);

        var result = new Dictionary<string, IReadOnlyList<Guid>>(StringComparer.Ordinal);
        foreach (var isin in wanted)
        {
            var mine = own.Where(row => row.Isin == isin && !FundSecurityName.IsCodeSymbol(row.Symbol)).ToArray();
            var companyIds = mine.Where(row => row.NormalizedCompanyId is not null).Select(row => row.NormalizedCompanyId!.Value).ToHashSet();
            var issuer = isin.StartsWith(OrdinaryShare, StringComparison.Ordinal) && isin.Length >= 8 ? isin.Substring(4, 4) : null;
            var ids = mine.Select(row => row.Id)
                .Concat(linked.Where(row => companyIds.Contains(row.CompanyId)).Select(row => row.Id))
                .Concat(issuer is null ? [] : sameIssuer.Where(row => row.Issuer == issuer).Select(row => row.Id))
                .Distinct()
                .ToArray();
            if (ids.Length > 0) result[isin] = ids;
        }

        return result;
    }

    /// <summary>The catalog writes symbols with Arabic «ي» and «ك»; the resolver gives Persian letters.</summary>
    private static string[] Spellings(string symbol)
    {
        var persian = symbol.Trim().Replace('ي', 'ی').Replace('ك', 'ک');
        return new[] { symbol.Trim(), persian, persian.Replace('ی', 'ي').Replace('ک', 'ك') }.Distinct(StringComparer.Ordinal).ToArray();
    }
}
