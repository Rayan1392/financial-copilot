using FinancialCopilot.Domain.Financial.Ime;

namespace FinancialCopilot.Application.FinancialData.Ime;

/// <summary>Which part of a company's IME month a figure covers (Feature 205 FR-6).</summary>
public enum ImeSalesGroup
{
    /// <summary>Physical floors, نقدی and نسیه (matching rows included, OQ-530).</summary>
    Spot,

    /// <summary>Physical floors, سلف: delivered in a later month, kept apart from the estimate.</summary>
    Forward,

    /// <summary>The export floor («آمار معاملات صادراتی»), every contract type.</summary>
    Export,

    Other
}

/// <summary>One stored trade as the monthly aggregate reads it.</summary>
public sealed record ImeTradeFact(
    Guid CompanyId,
    DateOnly TradeDate,
    ImeMarket Market,
    string? ContractType,
    decimal Quantity,
    decimal? ValueThousandRial,
    decimal Offered,
    string? Unit);

/// <summary>A company's IME figures for one Shamsi month and group; money in thousand rial.</summary>
public sealed record ImeCompanyMonth(
    Guid CompanyId,
    int YearMonth,
    ImeSalesGroup Group,
    decimal ValueThousandRial,
    decimal MatchingValueThousandRial,
    decimal Quantity,
    string? Unit,
    decimal? AveragePriceThousandRial,
    int TradingDays,
    int Trades,
    decimal OfferedQuantity,
    DateOnly? FirstTradeDate,
    DateOnly? LastTradeDate);

/// <summary>
/// Pure monthly aggregation (FR-6): sold rows (quantity &gt; 0) give value, matching value, trading days and trades;
/// every row gives offered quantity. Quantity and average price use only the rows of the group's dominant unit (the
/// unit with the largest sold value), so tonnes are never added to other units.
/// </summary>
public static class ImeMonthlySalesAggregator
{
    public static ImeSalesGroup GroupOf(ImeMarket market, string? contractType) => market == ImeMarket.Export
        ? ImeSalesGroup.Export
        : ImeContractTypes.GroupOf(contractType) switch
        {
            ImeContractGroup.Spot => ImeSalesGroup.Spot,
            ImeContractGroup.Forward => ImeSalesGroup.Forward,
            _ => ImeSalesGroup.Other
        };

    public static IReadOnlyList<ImeCompanyMonth> Aggregate(IEnumerable<ImeTradeFact> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return facts
            .GroupBy(fact => (fact.CompanyId, YearMonth: ImeShamsiDate.YearMonthOf(fact.TradeDate), Group: GroupOf(fact.Market, fact.ContractType)))
            .Select(group =>
            {
                var sold = group.Where(fact => fact.Quantity > 0).ToList();
                var dominant = sold.GroupBy(fact => fact.Unit ?? string.Empty)
                    .OrderByDescending(unit => unit.Sum(fact => fact.ValueThousandRial ?? 0))
                    .ThenBy(unit => unit.Key, StringComparer.Ordinal)
                    .FirstOrDefault();
                var unitQuantity = dominant?.Sum(fact => fact.Quantity) ?? 0;
                var unitValue = dominant?.Sum(fact => fact.ValueThousandRial ?? 0) ?? 0;
                var offered = group.Where(fact => (fact.Unit ?? string.Empty) == (dominant?.Key ?? fact.Unit ?? string.Empty))
                    .Sum(fact => fact.Offered);
                return new ImeCompanyMonth(
                    group.Key.CompanyId,
                    group.Key.YearMonth,
                    group.Key.Group,
                    sold.Sum(fact => fact.ValueThousandRial ?? 0),
                    sold.Where(fact => ImeContractTypes.IsMatching(fact.ContractType)).Sum(fact => fact.ValueThousandRial ?? 0),
                    unitQuantity,
                    dominant is null || dominant.Key.Length == 0 ? null : dominant.Key,
                    unitQuantity > 0 ? unitValue / unitQuantity : null,
                    sold.Select(fact => fact.TradeDate).Distinct().Count(),
                    sold.Count,
                    offered,
                    sold.Count == 0 ? null : sold.Min(fact => fact.TradeDate),
                    sold.Count == 0 ? null : sold.Max(fact => fact.TradeDate));
            })
            .OrderBy(month => month.CompanyId).ThenBy(month => month.YearMonth).ThenBy(month => month.Group)
            .ToList();
    }
}

/// <summary>
/// Keeps the stored monthly aggregate (<c>ImeCompanyMonthlySales</c>) in step with the trades: recomputed for the
/// months an import touched and for the companies a mapping change touched. Idempotent: a recompute replaces the
/// rows it covers.
/// </summary>
public interface IImeMonthlySalesProjector
{
    /// <summary>Recomputes every company for each Shamsi month the range touches. Returns rows written.</summary>
    Task<int> RecomputeMonthsAsync(ImeDateRange range, CancellationToken cancellationToken);

    /// <summary>Recomputes every month of the given companies. Returns rows written.</summary>
    Task<int> RecomputeCompaniesAsync(IReadOnlyCollection<Guid> companyIds, CancellationToken cancellationToken);

    /// <summary>Recomputes every month that has trades (first fill, repair). Returns months recomputed.</summary>
    Task<int> RebuildAllAsync(CancellationToken cancellationToken);
}
