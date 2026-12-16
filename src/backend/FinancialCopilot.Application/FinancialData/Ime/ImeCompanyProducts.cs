using System.Text.Json.Serialization;
using FinancialCopilot.Domain.Financial.Ime;

namespace FinancialCopilot.Application.FinancialData.Ime;

/// <summary>
/// Feature 214: which trades a set of figures covers. <see cref="All"/> is every market and contract type; the others
/// are the 208 price buckets, so the card can filter rows and totals client-side from one payload (AC-5).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<ImeCompanyProductsSegment>))]
public enum ImeCompanyProductsSegment
{
    All,
    Cash,
    Credit,
    Forward,
    Export
}

/// <summary>
/// The figures of one product (or grade) in one segment. Value in thousand rial (and billion toman for display);
/// quantities in <see cref="QuantityUnit"/> (ton for goods sold by the ton or kilogram); the price in
/// <see cref="PriceUnit"/> (toman per ton for rial lines, the export currency otherwise).
/// </summary>
public sealed record ImeCompanyProductFigures(
    ImeCompanyProductsSegment Segment,
    decimal ValueThousandRial,
    decimal ValueBillionToman,
    decimal? SharePercent,
    decimal SoldQuantity,
    decimal OfferedQuantity,
    string? QuantityUnit,
    decimal? LastPrice,
    string? PriceUnit,
    decimal? MonthChangePercent,
    decimal? CompetitionPercent,
    decimal? DemandToSupply,
    DateOnly? LastTradeDate,
    string? LastTradeDateFa,
    int UnsoldOffers,
    DateOnly? LastOfferDate,
    string? LastOfferDateFa);

/// <summary>One goods name of a product group (a grade) with its whole-window figures.</summary>
public sealed record ImeCompanyProductGrade(string Name, ImeCompanyProductFigures Figures);

/// <summary>One product group: its figures per segment it has rows in (the <c>All</c> segment first) and its grades.</summary>
public sealed record ImeCompanyProductRow(
    string Key,
    string Label,
    IReadOnlyList<ImeCompanyProductGrade> Grades,
    IReadOnlyList<ImeCompanyProductFigures> Segments)
{
    public ImeCompanyProductFigures All => Segments[0];
}

/// <summary>The card's totals for one segment.</summary>
/// <param name="SoldOfOfferedPercent">Σ sold ÷ Σ offered over rows sold by the ton or kilogram (AC-4); null without such rows.</param>
public sealed record ImeCompanyProductsTotals(
    ImeCompanyProductsSegment Segment,
    decimal ValueThousandRial,
    decimal ValueBillionToman,
    decimal? SoldOfOfferedPercent,
    int Products);

/// <summary>
/// Feature 214 Slice A: every product a company sold or offered on the commodity exchange in a window, as one table.
/// The server owns every number; the card only picks a segment.
/// </summary>
public sealed record ImeCompanyProductsView(
    DateOnly From,
    DateOnly To,
    int Days,
    string FromLabelFa,
    string ToLabelFa,
    decimal PreviousValueThousandRial,
    decimal PreviousValueBillionToman,
    decimal? ChangePercent,
    decimal? ExportSharePercent,
    decimal? ForwardSharePercent,
    IReadOnlyList<ImeCompanyProductsTotals> Totals,
    IReadOnlyList<ImeCompanyProductRow> Products)
{
    public bool HasRows() => Products.Count > 0;

    public ImeCompanyProductsTotals AllTotals => Totals[0];
}

/// <summary>Feature 214 A1: trades → the products table. Pure; the same rows always give the same numbers.</summary>
public static class ImeCompanyProductsCalculator
{
    private const string Ton = "تن";
    private const string Kilogram = "کیلوگرم";

    public static ImeCompanyProductsView Build(
        DateOnly from,
        DateOnly to,
        IReadOnlyList<ImePriceTrade> trades,
        IReadOnlyList<ImeProductGroupView> groups,
        decimal previousValueThousandRial,
        Func<DateOnly, int> yearMonthOf)
    {
        ArgumentNullException.ThrowIfNull(trades);
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(yearMonthOf);

        var totals = Segments(trades).Select(segment => Totals(segment, Filter(trades, segment))).ToList();
        var allValue = totals[0].ValueThousandRial;
        var segmentValue = totals.ToDictionary(total => total.Segment, total => total.ValueThousandRial);

        var byName = trades.GroupBy(trade => trade.GoodsName, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);
        var rows = new List<ImeCompanyProductRow>();
        foreach (var group in groups)
        {
            var groupTrades = group.Names.Where(byName.ContainsKey).SelectMany(name => byName[name]).ToList();
            if (groupTrades.Count == 0) continue;
            var segments = Segments(groupTrades)
                .Select(segment => Figures(segment, Filter(groupTrades, segment), segmentValue.GetValueOrDefault(segment), yearMonthOf))
                .ToList();
            var grades = group.Names.Count > 1
                ? group.Names.Where(byName.ContainsKey)
                    .Select(name => new ImeCompanyProductGrade(name, Figures(ImeCompanyProductsSegment.All, byName[name], allValue, yearMonthOf)))
                    .OrderByDescending(grade => grade.Figures.ValueThousandRial)
                    .ThenBy(grade => grade.Name, StringComparer.Ordinal)
                    .ToList()
                : [];
            rows.Add(new ImeCompanyProductRow(group.Key, group.Label, grades, segments));
        }

        rows = rows
            .OrderByDescending(row => row.All.ValueThousandRial)
            .ThenByDescending(row => row.All.LastOfferDate)
            .ThenBy(row => row.Key, StringComparer.Ordinal)
            .ToList();
        totals = totals.Select(total => total with
        {
            Products = rows.Count(row => row.Segments.Any(figures => figures.Segment == total.Segment))
        }).ToList();

        return new ImeCompanyProductsView(
            from,
            to,
            to.DayNumber - from.DayNumber + 1,
            ImeProductPriceCardBuilder.DayFa(from),
            ImeProductPriceCardBuilder.DayFa(to),
            previousValueThousandRial,
            BillionToman(previousValueThousandRial),
            Change(allValue, previousValueThousandRial),
            Share(segmentValue.GetValueOrDefault(ImeCompanyProductsSegment.Export), allValue),
            Share(segmentValue.GetValueOrDefault(ImeCompanyProductsSegment.Forward), allValue),
            totals,
            rows);
    }

    /// <summary><c>All</c> first, then each bucket segment that has a row.</summary>
    private static IReadOnlyList<ImeCompanyProductsSegment> Segments(IReadOnlyList<ImePriceTrade> trades)
    {
        var buckets = trades.Select(trade => trade.Bucket).ToHashSet();
        var segments = new List<ImeCompanyProductsSegment> { ImeCompanyProductsSegment.All };
        foreach (var (bucket, segment) in BucketSegments)
            if (buckets.Contains(bucket)) segments.Add(segment);
        return segments;
    }

    private static readonly (ImePriceBucket Bucket, ImeCompanyProductsSegment Segment)[] BucketSegments =
    [
        (ImePriceBucket.Cash, ImeCompanyProductsSegment.Cash),
        (ImePriceBucket.Credit, ImeCompanyProductsSegment.Credit),
        (ImePriceBucket.Forward, ImeCompanyProductsSegment.Forward),
        (ImePriceBucket.Export, ImeCompanyProductsSegment.Export)
    ];

    private static IReadOnlyList<ImePriceTrade> Filter(IReadOnlyList<ImePriceTrade> trades, ImeCompanyProductsSegment segment) =>
        segment == ImeCompanyProductsSegment.All
            ? trades
            : trades.Where(trade => trade.Bucket == BucketSegments.First(pair => pair.Segment == segment).Bucket).ToList();

    private static ImeCompanyProductsTotals Totals(ImeCompanyProductsSegment segment, IReadOnlyList<ImePriceTrade> trades)
    {
        var value = trades.Where(trade => trade.Quantity > 0).Sum(trade => trade.ValueThousandRial);
        var weighed = trades.Where(trade => TonFactor(trade.Unit) is not null).ToList();
        var offered = weighed.Sum(trade => (trade.Offered ?? 0) * TonFactor(trade.Unit)!.Value);
        var sold = weighed.Where(trade => trade.Quantity > 0).Sum(trade => trade.Quantity * TonFactor(trade.Unit)!.Value);
        decimal? soldOfOffered = offered > 0 ? Math.Round(Math.Min(sold / offered, 1m) * 100m, 1, MidpointRounding.AwayFromZero) : null;
        return new ImeCompanyProductsTotals(segment, value, BillionToman(value), soldOfOffered, 0);
    }

    private static ImeCompanyProductFigures Figures(
        ImeCompanyProductsSegment segment,
        IReadOnlyList<ImePriceTrade> trades,
        decimal segmentValue,
        Func<DateOnly, int> yearMonthOf)
    {
        var sold = trades.Where(trade => trade.Quantity > 0).ToList();
        var value = sold.Sum(trade => trade.ValueThousandRial);

        // Quantities in the unit that carries most of the value (ton and kilogram both count as ton).
        var unit = trades
            .GroupBy(trade => ShownUnit(trade.Unit))
            .OrderByDescending(group => group.Where(trade => trade.Quantity > 0).Sum(trade => trade.ValueThousandRial))
            .ThenByDescending(group => group.Sum(trade => trade.Offered ?? 0))
            .Select(group => group.Key)
            .FirstOrDefault() ?? string.Empty;
        var inUnit = trades.Where(trade => ShownUnit(trade.Unit) == unit).ToList();
        var factor = unit == Ton ? (Func<ImePriceTrade, decimal>)(trade => TonFactor(trade.Unit) ?? 1m) : _ => 1m;
        var soldQuantity = inUnit.Where(trade => trade.Quantity > 0).Sum(trade => trade.Quantity * factor(trade));
        var offeredQuantity = inUnit.Sum(trade => (trade.Offered ?? 0) * factor(trade));
        var offeredForRatio = inUnit.Sum(trade => trade.Offered ?? 0);
        var demand = inUnit.Sum(trade => trade.Demand ?? 0);

        // The price line: the segment's own trades; for All the cash line (credit includes financing, forward is later
        // delivery), or the line with most value when nothing was sold for cash.
        var priceTrades = segment == ImeCompanyProductsSegment.All && sold.Any(trade => trade.Bucket == ImePriceBucket.Cash)
            ? trades.Where(trade => trade.Bucket == ImePriceBucket.Cash).ToList()
            : trades;
        var line = ImeProductPriceCalculator.Series(priceTrades, yearMonthOf)
            .OrderByDescending(series => series.Months.Sum(point => point.ValueThousandRial))
            .FirstOrDefault();
        var summary = line is null ? null : ImeProductPriceCardBuilder.Summary(line);

        var lastTrade = sold.Count == 0 ? (DateOnly?)null : sold.Max(trade => trade.TradeDate);
        var lastOffer = trades.Count == 0 ? (DateOnly?)null : trades.Max(trade => trade.TradeDate);
        return new ImeCompanyProductFigures(
            segment,
            value,
            BillionToman(value),
            Share(value, segmentValue),
            Math.Round(soldQuantity, 2),
            Math.Round(offeredQuantity, 2),
            unit.Length == 0 ? null : unit,
            summary?.LastPrice,
            summary is null ? null : line!.PriceUnit,
            summary?.MonthChangePercent,
            Competition(priceTrades),
            offeredForRatio > 0 ? Math.Round(demand / offeredForRatio, 2, MidpointRounding.AwayFromZero) : null,
            lastTrade,
            lastTrade is { } tradeDate ? ImeProductPriceCardBuilder.DayFa(tradeDate) : null,
            trades.Count(trade => trade.Quantity <= 0 && trade.Offered is > 0),
            lastOffer,
            lastOffer is { } offerDate ? ImeProductPriceCardBuilder.DayFa(offerDate) : null);
    }

    /// <summary>Volume-weighted (price − base) ÷ base over sold rows with both prices, as Feature 208 (AC-2 there).</summary>
    private static decimal? Competition(IReadOnlyList<ImePriceTrade> trades)
    {
        var priced = trades.Where(trade => trade.Quantity > 0 && trade.Price is > 0 && trade.BasePrice is > 0).ToList();
        var quantity = priced.Sum(trade => trade.Quantity);
        if (quantity <= 0) return null;
        var weighted = priced.Sum(trade => (trade.Price!.Value - trade.BasePrice!.Value) / trade.BasePrice!.Value * trade.Quantity);
        return Math.Round(weighted / quantity * 100m, 1, MidpointRounding.AwayFromZero);
    }

    private static string ShownUnit(string? unit)
    {
        var normalized = ImeProductPriceCalculator.NormalizeUnit(unit);
        return normalized is Ton or Kilogram ? Ton : normalized;
    }

    /// <summary>Tons per source unit, or null for a unit that is not a weight in ton or kilogram.</summary>
    private static decimal? TonFactor(string? unit) => ImeProductPriceCalculator.NormalizeUnit(unit) switch
    {
        Ton => 1m,
        Kilogram => 0.001m,
        _ => null
    };

    public static decimal BillionToman(decimal thousandRial)
    {
        var value = thousandRial / 10_000_000m;
        return Math.Round(value, Math.Abs(value) >= 100m ? 0 : 1, MidpointRounding.AwayFromZero);
    }

    private static decimal? Share(decimal part, decimal whole) =>
        whole > 0 ? Math.Round(part / whole * 100m, 1, MidpointRounding.AwayFromZero) : null;

    private static decimal? Change(decimal current, decimal previous) =>
        previous > 0 ? Math.Round((current - previous) / previous * 100m, 1, MidpointRounding.AwayFromZero) : null;
}

public enum ImeCompanyProductsStatus
{
    Ok,
    /// <summary>No company row, or the symbol is not mapped to an IME producer.</summary>
    CompanyNotFound,
    /// <summary>Mapped, but no IME row in the window (nor in the 12-month retry).</summary>
    NoGoods
}

/// <param name="WidenedFromDays">Set when the asked window had no row and the answer shows the last 12 months instead.</param>
public sealed record ImeCompanyProductsResult(
    ImeCompanyProductsStatus Status,
    ImeMappedCompanyView? Company,
    ImeCompanyProductsView? View,
    int? WidenedFromDays = null);

/// <param name="CompanyId">Admin: the company row; else <paramref name="Symbol"/> is looked up through the active mapping.</param>
/// <param name="Days">Window ending today: 30, 90 (default, OQ-587) or 365; 1–1,830 accepted.</param>
public sealed record ImeCompanyProductsRequest(Guid? CompanyId, string? Symbol, int? Days = null);

/// <summary>
/// Feature 214 A2: one company's products on the commodity exchange in a window ending today, with the previous window
/// of equal length for the change. Read-only: one goods read and one trades read for the window, one goods read for
/// the previous window.
/// </summary>
public sealed class GetImeCompanyProductsUseCase(
    IImeProductPriceReader reader,
    IImeSalesPreviewReader companies,
    TimeProvider timeProvider)
{
    public const int DefaultDays = 90;
    public const int YearDays = 365;
    public const int MaxDays = 1_830;

    public async Task<ImeCompanyProductsResult> ExecuteAsync(ImeCompanyProductsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var companyId = request.CompanyId;
        if (companyId is null && !string.IsNullOrWhiteSpace(request.Symbol))
            companyId = await companies.FindCompanyAsync(request.Symbol.Trim(), cancellationToken);
        if (companyId is not { } id)
            return new(ImeCompanyProductsStatus.CompanyNotFound, null, null);
        var views = await companies.CompaniesAsync([id], cancellationToken);
        if (!views.TryGetValue(id, out var company))
            return new(ImeCompanyProductsStatus.CompanyNotFound, null, null);

        var today = ImeSchedule.TehranDate(timeProvider.GetUtcNow());
        var days = Math.Clamp(request.Days ?? DefaultDays, 1, MaxDays);
        var view = await BuildAsync(id, today, days, cancellationToken);
        if (view is not null) return new(ImeCompanyProductsStatus.Ok, company, view);
        if (days >= YearDays) return new(ImeCompanyProductsStatus.NoGoods, company, null);

        // Nothing in a short window: the last 12 months once, said in the answer.
        view = await BuildAsync(id, today, YearDays, cancellationToken);
        return view is null
            ? new(ImeCompanyProductsStatus.NoGoods, company, null)
            : new(ImeCompanyProductsStatus.Ok, company, view, days);
    }

    private async Task<ImeCompanyProductsView?> BuildAsync(Guid companyId, DateOnly today, int days, CancellationToken cancellationToken)
    {
        var range = new ImeDateRange(today.AddDays(1 - days), today);
        var goods = await reader.GoodsAsync(companyId, range, cancellationToken);
        if (goods.Count == 0) return null;
        var groups = GetImeProductPriceTrendUseCase.Groups(goods);
        var trades = await reader.TradesAsync(companyId, goods.Select(item => item.GoodsName).Distinct(StringComparer.Ordinal).ToList(), range, cancellationToken);
        if (trades.Count == 0) return null;
        var previous = await reader.GoodsAsync(companyId, new ImeDateRange(range.From.AddDays(-days), range.From.AddDays(-1)), cancellationToken);
        var view = ImeCompanyProductsCalculator.Build(
            range.From, range.To, trades, groups, previous.Sum(item => item.ValueThousandRial), ImeShamsiDate.YearMonthOf);
        return view.HasRows() ? view : null;
    }
}
