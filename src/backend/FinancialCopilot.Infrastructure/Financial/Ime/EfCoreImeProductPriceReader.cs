using FinancialCopilot.Application.FinancialData.Ime;
using FinancialCopilot.Domain.Financial.Ime;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.Ime;

/// <summary>
/// Feature 208 A4: a company's rows of <c>ImeTrades</c> through the <c>(ResolvedCompanyId, TradeDate)</c> index, only
/// the columns the price calculator needs.
/// </summary>
public sealed class EfCoreImeProductPriceReader(FinancialIngestionDbContext db) : IImeProductPriceReader
{
    public async Task<IReadOnlyList<ImeGoodsSummary>> GoodsAsync(Guid companyId, ImeDateRange range, CancellationToken cancellationToken)
    {
        var rows = await db.ImeTrades.AsNoTracking()
            .Where(trade => trade.ResolvedCompanyId == companyId && trade.TradeDate >= range.From && trade.TradeDate <= range.To && trade.GoodsName != null)
            .GroupBy(trade => new { trade.GoodsName, trade.Unit })
            .Select(group => new
            {
                group.Key.GoodsName,
                group.Key.Unit,
                Quantity = group.Sum(trade => trade.Quantity ?? 0),
                Value = group.Sum(trade => trade.Quantity > 0 ? trade.ValueThousandRial ?? 0 : 0),
                Last = group.Max(trade => trade.Quantity > 0 ? (DateOnly?)trade.TradeDate : null)
            })
            .ToListAsync(cancellationToken);
        return rows.Select(row => new ImeGoodsSummary(row.GoodsName!, row.Unit, row.Quantity, row.Value, row.Last)).ToList();
    }

    public async Task<IReadOnlyList<ImePriceTrade>> TradesAsync(
        Guid companyId, IReadOnlyCollection<string> goodsNames, ImeDateRange range, CancellationToken cancellationToken)
    {
        var names = goodsNames.Distinct(StringComparer.Ordinal).ToList();
        if (names.Count == 0) return [];
        var rows = await db.ImeTrades.AsNoTracking()
            .Where(trade => trade.ResolvedCompanyId == companyId && trade.TradeDate >= range.From && trade.TradeDate <= range.To
                            && trade.GoodsName != null && names.Contains(trade.GoodsName))
            .Select(trade => new
            {
                trade.TradeDate,
                trade.GoodsName,
                trade.Unit,
                trade.Market,
                trade.ContractType,
                trade.Quantity,
                trade.ValueThousandRial,
                trade.TotalPrice,
                trade.Currency,
                trade.Price,
                trade.ArzeBasePrice,
                trade.MinPrice,
                trade.MaxPrice,
                trade.Arze,
                trade.Taghaza
            })
            .ToListAsync(cancellationToken);
        return rows.Select(row => new ImePriceTrade(
                row.TradeDate,
                row.GoodsName!,
                row.Unit,
                ImePriceBuckets.Of(Enum.TryParse<ImeMarket>(row.Market, out var market) ? market : ImeMarket.Physical, row.ContractType),
                row.Quantity ?? 0,
                row.ValueThousandRial ?? 0,
                row.TotalPrice ?? 0,
                row.Currency,
                row.Price,
                row.ArzeBasePrice,
                row.MinPrice,
                row.MaxPrice,
                row.Arze,
                row.Taghaza))
            .ToList();
    }
}
