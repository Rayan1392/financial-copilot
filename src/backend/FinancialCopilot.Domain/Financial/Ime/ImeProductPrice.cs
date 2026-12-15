namespace FinancialCopilot.Domain.Financial.Ime;

/// <summary>
/// Feature 208: which price line a trade belongs to. Credit (نسیه) prices include financing and forward (سلف) prices
/// are for later delivery, so neither is mixed into the cash line (OQ-545); export prices are in another currency.
/// </summary>
public enum ImePriceBucket
{
    /// <summary>Physical floor, نقدی (matching rows included).</summary>
    Cash,
    /// <summary>Physical floor, نسیه.</summary>
    Credit,
    /// <summary>Physical floor, سلف.</summary>
    Forward,
    /// <summary>The export floor, every contract type; priced in the row's currency.</summary>
    Export,
    Other
}

public static class ImePriceBuckets
{
    public static ImePriceBucket Of(ImeMarket market, string? contractType)
    {
        if (market == ImeMarket.Export) return ImePriceBucket.Export;
        if (string.IsNullOrWhiteSpace(contractType)) return ImePriceBucket.Other;
        var value = contractType.Trim();
        if (value.StartsWith("نقدی", StringComparison.Ordinal)) return ImePriceBucket.Cash;
        if (value.StartsWith("نسیه", StringComparison.Ordinal)) return ImePriceBucket.Credit;
        if (value.StartsWith("سلف", StringComparison.Ordinal)) return ImePriceBucket.Forward;
        return ImePriceBucket.Other;
    }
}

/// <summary>
/// One stored IME row as the price calculator needs it. <paramref name="ValueThousandRial"/> is the trade's value in
/// thousand rial; <paramref name="SourceTotal"/> the value in the row's own currency (thousand rial on the physical
/// floor, the export row's currency on the export floor). Prices are in the source's price unit (rial per kg on the
/// physical floor for goods sold by the ton). A row with quantity 0 is an unsold offer.
/// </summary>
public sealed record ImePriceTrade(
    DateOnly TradeDate,
    string GoodsName,
    string? Unit,
    ImePriceBucket Bucket,
    decimal Quantity,
    decimal ValueThousandRial,
    decimal SourceTotal,
    string? Currency,
    decimal? Price,
    decimal? BasePrice,
    decimal? MinPrice,
    decimal? MaxPrice,
    decimal? Offered,
    decimal? Demand);

/// <summary>
/// The figures of one day or month of one product line. Prices are per <see cref="PriceUnit"/>: toman per ton for
/// rial lines sold by the ton or kilogram (OQ-547), otherwise toman (or the export currency) per source unit.
/// </summary>
public sealed record ImePricePoint(
    DateOnly From,
    DateOnly To,
    int YearMonth,
    decimal? Price,
    decimal? BasePrice,
    decimal? MinPrice,
    decimal? MaxPrice,
    decimal? CompetitionPercent,
    decimal? DemandToSupply,
    decimal SoldQuantity,
    decimal OfferedQuantity,
    decimal ValueThousandRial,
    int Trades);

/// <summary>A product line: one goods name group, one bucket, one unit and currency.</summary>
public sealed record ImePriceSeries(
    ImePriceBucket Bucket,
    string? SourceUnit,
    string? Currency,
    string PriceUnit,
    string QuantityUnit,
    IReadOnlyList<ImePricePoint> Days,
    IReadOnlyList<ImePricePoint> Months);

/// <summary>
/// Feature 208 A1: volume-weighted prices, base price, competition and demand ÷ supply per day and per Shamsi month.
/// Pure; the same rows always give the same numbers. Units and currencies are never mixed in one series (AC-5).
/// </summary>
public static class ImeProductPriceCalculator
{
    private const string Ton = "تن";
    private const string Kilogram = "کیلوگرم";

    public static IReadOnlyList<ImePriceSeries> Series(IEnumerable<ImePriceTrade> trades, Func<DateOnly, int> yearMonthOf)
    {
        ArgumentNullException.ThrowIfNull(trades);
        ArgumentNullException.ThrowIfNull(yearMonthOf);
        return trades
            .Where(trade => trade.Bucket != ImePriceBucket.Other)
            .GroupBy(trade => (trade.Bucket, Unit: NormalizeUnit(trade.Unit), Currency: trade.Bucket == ImePriceBucket.Export ? trade.Currency?.Trim() : null))
            .Select(line =>
            {
                var scale = Scale(line.Key.Bucket, line.Key.Unit);
                var days = line.GroupBy(trade => trade.TradeDate)
                    .OrderBy(day => day.Key)
                    .Select(day => Point(day.Key, day.Key, yearMonthOf(day.Key), day.ToList(), line.Key.Bucket, scale))
                    .ToList();
                var months = line.GroupBy(trade => yearMonthOf(trade.TradeDate))
                    .OrderBy(month => month.Key)
                    .Select(month => Point(month.Min(t => t.TradeDate), month.Max(t => t.TradeDate), month.Key, month.ToList(), line.Key.Bucket, scale))
                    .ToList();
                return new ImePriceSeries(
                    line.Key.Bucket,
                    line.Key.Unit.Length == 0 ? null : line.Key.Unit,
                    line.Key.Currency,
                    scale.PriceUnit(line.Key.Currency),
                    scale.QuantityUnit,
                    days,
                    months);
            })
            .Where(series => series.Days.Any(point => point.SoldQuantity > 0))
            .OrderBy(series => series.Bucket)
            .ThenByDescending(series => series.Months.Sum(point => point.ValueThousandRial))
            .ToList();
    }

    private static ImePricePoint Point(DateOnly from, DateOnly to, int yearMonth, IReadOnlyList<ImePriceTrade> rows, ImePriceBucket bucket, UnitScale scale)
    {
        var sold = rows.Where(row => row.Quantity > 0).ToList();
        var quantity = sold.Sum(row => row.Quantity);
        // The cash/credit/forward price comes from stored value ÷ quantity (thousand rial per unit); the export price
        // from the row's own total in its currency. The source Price field only weighs base price and competition.
        var total = bucket == ImePriceBucket.Export ? sold.Sum(row => row.SourceTotal) : sold.Sum(row => row.ValueThousandRial);
        decimal? price = quantity > 0 ? total / quantity * scale.PriceFactor(bucket) : null;

        var priced = sold.Where(row => row.Price is > 0 && row.BasePrice is > 0).ToList();
        var pricedQuantity = priced.Sum(row => row.Quantity);
        decimal? competition = null;
        decimal? basePrice = null;
        decimal? minPrice = null;
        decimal? maxPrice = null;
        if (pricedQuantity > 0 && price is { } shown)
        {
            var sourcePrice = priced.Sum(row => row.Price!.Value * row.Quantity) / pricedQuantity;
            var sourceBase = priced.Sum(row => row.BasePrice!.Value * row.Quantity) / pricedQuantity;
            competition = Math.Round(priced.Sum(row => (row.Price!.Value - row.BasePrice!.Value) / row.BasePrice!.Value * row.Quantity) / pricedQuantity * 100m, 2);
            // Base, min and max are in the source price unit; the shown price fixes the factor to the display unit.
            var factor = sourcePrice > 0 ? shown / sourcePrice : 0m;
            basePrice = factor > 0 ? sourceBase * factor : null;
            minPrice = factor > 0 && priced.Where(r => r.MinPrice is > 0).Select(r => r.MinPrice!.Value).DefaultIfEmpty().Min() is var min && min > 0 ? min * factor : null;
            maxPrice = factor > 0 && priced.Where(r => r.MaxPrice is > 0).Select(r => r.MaxPrice!.Value).DefaultIfEmpty().Max() is var max && max > 0 ? max * factor : null;
        }

        var offered = rows.Sum(row => row.Offered ?? 0);
        var demand = rows.Sum(row => row.Demand ?? 0);
        return new ImePricePoint(
            from,
            to,
            yearMonth,
            price is { } p ? Math.Round(p, 0) : null,
            basePrice is { } b ? Math.Round(b, 0) : null,
            minPrice is { } mn ? Math.Round(mn, 0) : null,
            maxPrice is { } mx ? Math.Round(mx, 0) : null,
            competition,
            offered > 0 ? Math.Round(demand / offered, 2) : null,
            quantity / scale.PerTon,
            offered / scale.PerTon,
            sold.Sum(row => row.ValueThousandRial),
            sold.Count);
    }

    public static string NormalizeUnit(string? unit)
    {
        var text = ImeNameNormalizer.Normalize(unit);
        return text switch
        {
            "تن" or "تن متریک" => Ton,
            "کیلوگرم" or "کیلو گرم" or "کیلو" => Kilogram,
            _ => text
        };
    }

    private static UnitScale Scale(ImePriceBucket bucket, string unit) => unit switch
    {
        Ton => new UnitScale(1m, "تن", ToTon: true),
        Kilogram => new UnitScale(1000m, "تن", ToTon: true),
        _ => new UnitScale(1m, unit.Length == 0 ? "واحد" : unit, ToTon: false)
    };

    /// <param name="PerTon">Source units in one shown unit (1000 kg in a ton).</param>
    private sealed record UnitScale(decimal PerTon, string QuantityUnit, bool ToTon)
    {
        /// <summary>Thousand rial per source unit → toman per shown unit (×100 thousand rial→toman); export stays in its currency.</summary>
        public decimal PriceFactor(ImePriceBucket bucket) => bucket == ImePriceBucket.Export ? PerTon : 100m * PerTon;

        public string PriceUnit(string? currency) => currency is { Length: > 0 }
            ? $"{currency} بر {QuantityUnit}"
            : $"تومان بر {QuantityUnit}";
    }
}
