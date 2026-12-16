using FinancialCopilot.Domain.Financial.Ime;

namespace FinancialCopilot.Application.FinancialData.Ime;

/// <summary>One goods name a company sold in a window; value in thousand rial.</summary>
public sealed record ImeGoodsSummary(string GoodsName, string? Unit, decimal SoldQuantity, decimal ValueThousandRial, DateOnly? LastTradeDate);

/// <summary>Feature 208 read port over <c>ImeTrades</c> (physical and export floors) of one company.</summary>
public interface IImeProductPriceReader
{
    /// <summary>Every goods name of the company's trades (sold or offered) in the range.</summary>
    Task<IReadOnlyList<ImeGoodsSummary>> GoodsAsync(Guid companyId, ImeDateRange range, CancellationToken cancellationToken);

    /// <summary>The company's rows of these goods names in the range, offers included.</summary>
    Task<IReadOnlyList<ImePriceTrade>> TradesAsync(Guid companyId, IReadOnlyCollection<string> goodsNames, ImeDateRange range, CancellationToken cancellationToken);
}

/// <summary>A company's product (goods group) with its grades, value and last sale in the window.</summary>
public sealed record ImeProductGroupView(
    string Key,
    string Label,
    IReadOnlyList<string> Names,
    decimal ValueThousandRial,
    DateOnly? LastTradeDate);

public enum ImeProductPriceStatus
{
    Ok,
    /// <summary>No company row, or the symbol is not mapped to an IME producer.</summary>
    CompanyNotFound,
    /// <summary>The company has no IME rows in the window.</summary>
    NoGoods,
    /// <summary>The product text names none of the company's goods; <see cref="ImeProductPriceResult.Products"/> lists them.</summary>
    ProductNotFound
}

/// <summary>
/// A company's product price trend (or only its product list when no product was asked). Series are split by bucket,
/// unit and currency (AC-3, AC-5).
/// </summary>
public sealed record ImeProductPriceResult(
    ImeProductPriceStatus Status,
    ImeMappedCompanyView? Company,
    DateOnly From,
    DateOnly To,
    IReadOnlyList<ImeProductGroupView> Products,
    ImeProductGroupView? Product,
    IReadOnlyList<string> GoodsNames,
    IReadOnlyList<ImePriceSeries> Series);

/// <param name="CompanyId">Admin: the company row; else <paramref name="Symbol"/> is looked up through the active mapping.</param>
/// <param name="Product">The product text («گندله») or an exact goods name; null lists the products only.</param>
public sealed record ImeProductPriceRequest(Guid? CompanyId, string? Symbol, string? Product, DateOnly? From = null, DateOnly? To = null);

/// <summary>
/// Feature 208 A3: one company's product list and the price series of the product asked. Default window: the last 12
/// months up to today (OQ-544); at most 60 months. Read-only.
/// </summary>
public sealed class GetImeProductPriceTrendUseCase(
    IImeProductPriceReader reader,
    IImeSalesPreviewReader companies,
    TimeProvider timeProvider)
{
    public const int DefaultMonths = 12;
    public const int MaxMonths = 60;

    public async Task<ImeProductPriceResult> ExecuteAsync(ImeProductPriceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var today = ImeSchedule.TehranDate(timeProvider.GetUtcNow());
        var to = request.To is { } requestedTo && requestedTo < today ? requestedTo : today;
        var from = request.From ?? to.AddMonths(-DefaultMonths).AddDays(1);
        if (from > to) from = to;
        if (from < to.AddMonths(-MaxMonths)) from = to.AddMonths(-MaxMonths);
        var range = new ImeDateRange(from, to);

        var companyId = request.CompanyId;
        if (companyId is null && !string.IsNullOrWhiteSpace(request.Symbol))
            companyId = await companies.FindCompanyAsync(request.Symbol.Trim(), cancellationToken);
        if (companyId is not { } id)
            return Empty(ImeProductPriceStatus.CompanyNotFound, null, range);

        var views = await companies.CompaniesAsync([id], cancellationToken);
        if (!views.TryGetValue(id, out var company))
            return Empty(ImeProductPriceStatus.CompanyNotFound, null, range);

        var goods = await reader.GoodsAsync(id, range, cancellationToken);
        if (goods.Count == 0)
            return Empty(ImeProductPriceStatus.NoGoods, company, range);

        var products = Groups(goods);
        if (string.IsNullOrWhiteSpace(request.Product))
            return new ImeProductPriceResult(ImeProductPriceStatus.Ok, company, range.From, range.To, products, null, [], []);

        var names = ImeGoodsNameRules.Match(request.Product, goods.Select(item => item.GoodsName).ToList());
        if (names.Count == 0)
            return new ImeProductPriceResult(ImeProductPriceStatus.ProductNotFound, company, range.From, range.To, products, null, [], []);

        var product = products.FirstOrDefault(view => view.Names.Intersect(names, StringComparer.Ordinal).Any());
        var trades = await reader.TradesAsync(id, names, range, cancellationToken);
        var series = ImeProductPriceCalculator.Series(trades, ImeShamsiDate.YearMonthOf);
        return new ImeProductPriceResult(ImeProductPriceStatus.Ok, company, range.From, range.To, products, product, names, series);
    }

    /// <summary>The company's goods grouped by head word (Feature 214 reuses it), largest value first.</summary>
    public static IReadOnlyList<ImeProductGroupView> Groups(IReadOnlyList<ImeGoodsSummary> goods)
    {
        var byName = goods.GroupBy(item => item.GoodsName, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);
        return ImeGoodsNameRules.Groups(byName.Keys)
            .Select(group =>
            {
                var rows = group.Names.SelectMany(name => byName[name]).ToList();
                return new ImeProductGroupView(
                    group.Key,
                    group.Label,
                    group.Names,
                    rows.Sum(row => row.ValueThousandRial),
                    rows.Max(row => row.LastTradeDate));
            })
            .OrderByDescending(view => view.ValueThousandRial)
            .ThenBy(view => view.Key, StringComparer.Ordinal)
            .ToList();
    }

    private static ImeProductPriceResult Empty(ImeProductPriceStatus status, ImeMappedCompanyView? company, ImeDateRange range) =>
        new(status, company, range.From, range.To, [], null, [], []);
}
