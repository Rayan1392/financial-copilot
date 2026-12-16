using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData.ProductionSales;
using FinancialCopilot.Domain.Financial.Ime;

namespace FinancialCopilot.Application.FinancialData.Ime;

[JsonConverter(typeof(JsonStringEnumConverter<ImeProductPriceCardMode>))]
public enum ImeProductPriceCardMode
{
    /// <summary>The price trend of one product (2 credits, OQ-543).</summary>
    Trend,
    /// <summary>The company's products on the exchange; free (OQ-543).</summary>
    ProductList,
    /// <summary>Feature 214: every product of the company with value, share, price and demand; 1 credit (OQ-586).</summary>
    CompanyProducts
}

/// <summary>One month of the Codal monthly report's sale rate of the matched product, toman per unit (AC-7).</summary>
public sealed record ImeProductPriceCodalPoint(int YearMonth, string MonthLabelFa, decimal RateToman);

/// <summary>A product of the list card: value and tonnage of its last month, and its last cash price.</summary>
public sealed record ImeProductPriceListItem(
    string Key,
    string Label,
    IReadOnlyList<string> Grades,
    decimal ValueThousandRial,
    DateOnly? LastTradeDate,
    string? LastTradeDateFa,
    decimal? LastPrice,
    string? PriceUnit);

/// <summary>The headline figures of the main line.</summary>
public sealed record ImeProductPriceSummary(
    DateOnly LastTradeDate,
    string LastTradeDateFa,
    decimal LastPrice,
    int LastYearMonth,
    string LastMonthLabelFa,
    decimal? LastMonthPrice,
    string? PreviousMonthLabelFa,
    decimal? MonthChangePercent,
    string FirstMonthLabelFa,
    decimal? WindowChangePercent,
    decimal? LastMonthCompetitionPercent,
    decimal? LastMonthDemandToSupply,
    decimal LastMonthSoldQuantity);

/// <summary>
/// Feature 208 Slice B: the chat card of one company's product price on the commodity exchange, or of its product list.
/// Prices are in <see cref="ImePriceSeries.PriceUnit"/> (toman per ton for rial lines, OQ-547). The main line is the
/// cash floor (OQ-545); credit, forward and export lines are in <see cref="OtherSeries"/> (AC-3).
/// </summary>
public sealed record ImeProductPriceCard(
    ImeProductPriceCardMode Mode,
    string Symbol,
    string CompanyName,
    DateOnly From,
    DateOnly To,
    string FromLabelFa,
    string ToLabelFa,
    string? ProductLabel,
    IReadOnlyList<string> Grades,
    ImePriceSeries? MainSeries,
    IReadOnlyList<ImePriceSeries> OtherSeries,
    ImeProductPriceSummary? Summary,
    IReadOnlyList<ImeProductPriceCodalPoint> CodalRates,
    string? CodalTitle,
    string? CodalNoteFa,
    IReadOnlyList<ImeProductPriceListItem> Products,
    string? NoteFa,
    string DisclaimerFa,
    ImeCompanyProductsView? CompanyProducts = null)
{
    public bool HasRows() => Mode switch
    {
        ImeProductPriceCardMode.Trend => MainSeries is not null,
        ImeProductPriceCardMode.CompanyProducts => CompanyProducts?.HasRows() == true,
        _ => Products.Count > 0
    };
}

public enum ImeProductPriceCardFailure
{
    None,
    /// <summary>The share has no company mapped to an IME producer, or no IME rows in the window.</summary>
    NoImeTrades,
    /// <summary>The product was found but nothing of it was sold in the window.</summary>
    NoSales
}

public sealed record ImeProductPriceCardResult(ImeProductPriceCard? Card, ImeProductPriceCardFailure Failure);

/// <summary>Feature 208 Slice B: the chat card (trend or product list).</summary>
public interface IGetImeProductPriceCardUseCase
{
    /// <param name="product">The product text; null lists the company's products (free).</param>
    /// <param name="months">Window in months, 1–60; null is 12 (OQ-544).</param>
    /// <param name="days">Feature 214: a window named in days («۳۰ روز اخیر»); a trend reads it as whole months.</param>
    Task<ImeProductPriceCardResult> ExecuteAsync(string symbol, string? product, int? months, CancellationToken cancellationToken, int? days = null);
}

public sealed class GetImeProductPriceCardUseCase(
    GetImeProductPriceTrendUseCase trend,
    IImeProductPriceReader reader,
    TimeProvider timeProvider,
    IMonthlyProductTrendQueryUseCase? codal = null,
    ImeCompanyProductsSettings? companyProductsSettings = null,
    GetImeCompanyProductsUseCase? companyProducts = null) : IGetImeProductPriceCardUseCase
{
    /// <summary>The list card's last price and tonnage read this many days back from today.</summary>
    public const int ListLookbackDays = 62;

    public async Task<ImeProductPriceCardResult> ExecuteAsync(
        string symbol, string? product, int? months, CancellationToken cancellationToken, int? days = null)
    {
        // Feature 214: with its switch on, the product list is the full products card (1 credit, OQ-586).
        if (string.IsNullOrWhiteSpace(product) && companyProductsSettings?.Enabled == true && companyProducts is not null)
            return await CompanyProductsAsync(symbol, months, days, cancellationToken);

        var today = ImeSchedule.TehranDate(timeProvider.GetUtcNow());
        if (months is null && days is { } namedDays) months = Math.Max(1, (int)Math.Ceiling(namedDays / 30m));
        var window = Math.Clamp(months ?? GetImeProductPriceTrendUseCase.DefaultMonths, 1, GetImeProductPriceTrendUseCase.MaxMonths);
        var from = today.AddMonths(-window).AddDays(1);
        var result = await trend.ExecuteAsync(new ImeProductPriceRequest(null, symbol, product, from, today), cancellationToken);
        if (result.Company is not { } company || result.Status is ImeProductPriceStatus.CompanyNotFound or ImeProductPriceStatus.NoGoods)
            return new(null, ImeProductPriceCardFailure.NoImeTrades);

        var displaySymbol = company.CompanySymbol ?? symbol;
        if (result.Status == ImeProductPriceStatus.ProductNotFound || result.Product is null)
        {
            var items = await ListItemsAsync(company.CompanyId, result.Products, today, cancellationToken);
            var note = result.Status == ImeProductPriceStatus.ProductNotFound && !string.IsNullOrWhiteSpace(product)
                ? $"محصولی با نام «{product.Trim()}» در معاملات بورس کالای {displaySymbol} پیدا نشد. محصولات این شرکت:"
                : null;
            var listCard = ImeProductPriceCardBuilder.ProductList(displaySymbol, company.Name, result.From, result.To, items, note);
            return listCard.HasRows() ? new(listCard, ImeProductPriceCardFailure.None) : new(null, ImeProductPriceCardFailure.NoImeTrades);
        }

        var card = ImeProductPriceCardBuilder.Trend(displaySymbol, company.Name, result);
        if (!card.HasRows()) return new(null, ImeProductPriceCardFailure.NoSales);
        return new(await WithCodalAsync(card, displaySymbol, cancellationToken), ImeProductPriceCardFailure.None);
    }

    private async Task<ImeProductPriceCardResult> CompanyProductsAsync(string symbol, int? months, int? days, CancellationToken cancellationToken)
    {
        var window = days ?? (months is { } named ? ImeCompanyProductsCardBuilder.DaysOfMonths(named) : null);
        var result = await companyProducts!.ExecuteAsync(new ImeCompanyProductsRequest(null, symbol, window), cancellationToken);
        if (result is not { Status: ImeCompanyProductsStatus.Ok, Company: { } company, View: { } view })
            return new(null, ImeProductPriceCardFailure.NoImeTrades);
        var card = ImeCompanyProductsCardBuilder.Card(company.CompanySymbol ?? symbol, company.Name, view, result.WidenedFromDays);
        return new(card, ImeProductPriceCardFailure.None);
    }

    private async Task<IReadOnlyList<ImeProductPriceListItem>> ListItemsAsync(
        Guid companyId, IReadOnlyList<ImeProductGroupView> products, DateOnly today, CancellationToken cancellationToken)
    {
        var top = products.Take(ImeProductPriceCardBuilder.MaxListItems).ToList();
        var names = top.SelectMany(view => view.Names).Distinct(StringComparer.Ordinal).ToList();
        var trades = names.Count == 0
            ? []
            : await reader.TradesAsync(companyId, names, new ImeDateRange(today.AddDays(-ListLookbackDays), today), cancellationToken);
        return top.Select(view => ImeProductPriceCardBuilder.ListItem(view, trades)).ToList();
    }

    /// <summary>AC-7: the Codal monthly sale rate of the same product, only when its title and unit match.</summary>
    private async Task<ImeProductPriceCard> WithCodalAsync(ImeProductPriceCard card, string symbol, CancellationToken cancellationToken)
    {
        if (codal is null || card.MainSeries is not { Bucket: ImePriceBucket.Cash } main || card.ProductLabel is not { } label)
            return card with { CodalNoteFa = ImeProductPriceCardBuilder.CodalNotShownFa };
        try
        {
            var fromMonth = ImeShamsiDate.YearMonthOf(card.From);
            var toMonth = ImeShamsiDate.YearMonthOf(card.To);
            var query = new MonthlyProductTrendQuery(
                symbol, label, new JalaliPeriod(fromMonth / 100, fromMonth % 100), new JalaliPeriod(toMonth / 100, toMonth % 100));
            var trendResult = await codal.ExecuteAsync(query, cancellationToken);
            return ImeProductPriceCardBuilder.WithCodal(card, main, trendResult);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The overlay is an extra: the card goes out without it.
            return card with { CodalNoteFa = ImeProductPriceCardBuilder.CodalNotShownFa };
        }
    }
}

/// <summary>Result → card; pure.</summary>
public static class ImeProductPriceCardBuilder
{
    public const int MaxListItems = 12;

    public const string DisclaimerFa = "قیمت معاملات بورس کالا؛ فروش خارج از بورس و قراردادهای بلندمدت در آن نیست.";

    public const string CodalNotShownFa = "نرخ فروش کدال برای این محصول نشان داده نشد، چون محصول هم‌نام و هم‌واحدی در گزارش ماهانه پیدا نشد.";

    public static ImeProductPriceCard Trend(string symbol, string companyName, ImeProductPriceResult result)
    {
        var main = result.Series.Where(series => series.Bucket == ImePriceBucket.Cash).OrderByDescending(Value).FirstOrDefault()
                   ?? result.Series.OrderByDescending(Value).FirstOrDefault();
        var others = result.Series.Where(series => !ReferenceEquals(series, main)).ToList();
        var grades = result.Product?.Names.Count > 1 && result.GoodsNames.Count == result.Product.Names.Count
            ? result.Product.Names
            : result.GoodsNames.Count > 1 ? result.GoodsNames : [];
        var label = result.GoodsNames.Count == 1 ? result.GoodsNames[0] : result.Product?.Label;
        string? note = main is { Bucket: not ImePriceBucket.Cash }
            ? "در این بازه معاملهٔ نقدی ثبت نشده است؛ خط اصلی " + BucketFa(main.Bucket) + " است."
            : null;
        return new ImeProductPriceCard(
            ImeProductPriceCardMode.Trend,
            symbol,
            companyName,
            result.From,
            result.To,
            ImeFa.Month(ImeShamsiDate.YearMonthOf(result.From)),
            ImeFa.Month(ImeShamsiDate.YearMonthOf(result.To)),
            label,
            grades,
            main,
            others,
            main is null ? null : Summary(main),
            [],
            null,
            null,
            [],
            note,
            DisclaimerFa);
    }

    public static ImeProductPriceCard ProductList(
        string symbol, string companyName, DateOnly from, DateOnly to, IReadOnlyList<ImeProductPriceListItem> items, string? note) =>
        new(ImeProductPriceCardMode.ProductList, symbol, companyName, from, to,
            ImeFa.Month(ImeShamsiDate.YearMonthOf(from)), ImeFa.Month(ImeShamsiDate.YearMonthOf(to)),
            null, [], null, [], null, [], null, null, items, note, DisclaimerFa);

    public static ImeProductPriceListItem ListItem(ImeProductGroupView view, IReadOnlyList<ImePriceTrade> trades)
    {
        var names = view.Names.ToHashSet(StringComparer.Ordinal);
        var series = ImeProductPriceCalculator.Series(trades.Where(trade => names.Contains(trade.GoodsName)), ImeShamsiDate.YearMonthOf)
            .Where(line => line.Bucket == ImePriceBucket.Cash)
            .OrderByDescending(Value)
            .FirstOrDefault();
        var last = series?.Days.LastOrDefault(point => point.Price is not null);
        return new ImeProductPriceListItem(
            view.Key,
            view.Label,
            view.Names.Count > 1 ? view.Names : [],
            view.ValueThousandRial,
            view.LastTradeDate,
            view.LastTradeDate is { } date ? DayFa(date) : null,
            last?.Price,
            last is null ? null : series!.PriceUnit);
    }

    public static ImeProductPriceSummary? Summary(ImePriceSeries main)
    {
        var last = main.Days.LastOrDefault(point => point.Price is not null);
        var lastMonth = main.Months.LastOrDefault(point => point.Price is not null);
        if (last?.Price is not { } lastPrice || lastMonth is null) return null;
        var previousMonth = main.Months.LastOrDefault(point => point.Price is not null && point.YearMonth < lastMonth.YearMonth);
        var firstMonth = main.Months.First(point => point.Price is not null);
        return new ImeProductPriceSummary(
            last.From,
            DayFa(last.From),
            lastPrice,
            lastMonth.YearMonth,
            ImeFa.Month(lastMonth.YearMonth),
            lastMonth.Price,
            previousMonth is null ? null : ImeFa.Month(previousMonth.YearMonth),
            Change(lastMonth.Price, previousMonth?.Price),
            ImeFa.Month(firstMonth.YearMonth),
            firstMonth.YearMonth == lastMonth.YearMonth ? null : Change(lastMonth.Price, firstMonth.Price),
            lastMonth.CompetitionPercent,
            lastMonth.DemandToSupply,
            lastMonth.SoldQuantity);
    }

    /// <summary>
    /// AC-7: the Codal rate per month of the matched product, when the Codal unit is the card's quantity unit. Codal's
    /// rate is toman per its unit, so a match by unit makes it comparable with the IME price.
    /// </summary>
    public static ImeProductPriceCard WithCodal(ImeProductPriceCard card, ImePriceSeries main, MonthlyProductTrendResult codal)
    {
        if (!codal.IsResolved ||
            MonthlyProductComparisonNormalizer.Unit(codal.ProductUnit) != MonthlyProductComparisonNormalizer.Unit(main.QuantityUnit))
            return card with { CodalNoteFa = CodalNotShownFa };
        var points = codal.Points
            .Where(point => !point.IsGap && point.CalculatedSaleRateToman is > 0m)
            .Select(point => new ImeProductPriceCodalPoint(
                point.Period.Year * 100 + point.Period.Month,
                ImeFa.Month(point.Period.Year * 100 + point.Period.Month),
                point.CalculatedSaleRateToman!.Value))
            .Where(point => point.YearMonth >= ImeShamsiDate.YearMonthOf(card.From) && point.YearMonth <= ImeShamsiDate.YearMonthOf(card.To))
            .OrderBy(point => point.YearMonth)
            .ToList();
        return points.Count == 0
            ? card with { CodalNoteFa = CodalNotShownFa }
            : card with { CodalRates = points, CodalTitle = codal.ProductTitle, CodalNoteFa = null };
    }

    /// <summary>A day as «۲۳ آذر ۱۴۰۵».</summary>
    public static string DayFa(DateOnly date)
    {
        var parts = ImeShamsiDate.Format(date).Split('/');
        var month = int.Parse(parts[1], CultureInfo.InvariantCulture);
        return $"{ImeFa.Integer(int.Parse(parts[2], CultureInfo.InvariantCulture))} {ProductionSalesNotes.MonthName(month)} {ImeFa.Integer(int.Parse(parts[0], CultureInfo.InvariantCulture))}";
    }

    public static string BucketFa(ImePriceBucket bucket) => bucket switch
    {
        ImePriceBucket.Cash => "نقدی",
        ImePriceBucket.Credit => "نسیه",
        ImePriceBucket.Forward => "سلف",
        ImePriceBucket.Export => "صادراتی",
        _ => "سایر"
    };

    private static decimal Value(ImePriceSeries series) => series.Months.Sum(point => point.ValueThousandRial);

    private static decimal? Change(decimal? current, decimal? previous) =>
        current is { } now && previous is > 0m and var before
            ? Math.Round((now - before) / before * 100m, 1, MidpointRounding.AwayFromZero)
            : null;
}

/// <summary>Feature 208 B3: the Persian text of the card (Telegram, history, copy).</summary>
public static class ImeProductPriceTextComposer
{
    public const string NoImeTradesFa = "برای این نماد معامله‌ای در بورس کالا ثبت نشده است، یا شرکت هنوز به تولیدکنندهٔ بورس کالا وصل نشده است.";
    public const string NoSalesFa = "این محصول در بازهٔ خواسته‌شده در بورس کالا فروخته نشده است.";

    /// <summary>Months of the text's table.</summary>
    public const int TextMonths = 6;

    public static string Compose(ImeProductPriceCard card) => card.Mode switch
    {
        ImeProductPriceCardMode.ProductList => ComposeList(card),
        ImeProductPriceCardMode.CompanyProducts => ImeCompanyProductsCardBuilder.Text(card),
        _ => ComposeTrend(card)
    };

    private static string ComposeTrend(ImeProductPriceCard card)
    {
        var text = new StringBuilder();
        text.Append("روند قیمت ").Append(card.ProductLabel).Append(' ').Append(card.Symbol).Append(" در بورس کالا (")
            .Append(card.FromLabelFa).Append(" تا ").Append(card.ToLabelFa).Append(')');
        if (card.NoteFa is { } note) text.Append("\n\n").Append(note);
        if (card.MainSeries is not { } main) return text.ToString();
        var unit = main.PriceUnit;

        if (card.Summary is { } summary)
        {
            text.Append("\n\n• آخرین معامله (").Append(summary.LastTradeDateFa).Append("): ").Append(Price(summary.LastPrice)).Append(' ').Append(unit);
            if (summary.LastMonthPrice is { } monthPrice)
            {
                text.Append("\n• میانگین ").Append(summary.LastMonthLabelFa).Append(": ").Append(Price(monthPrice)).Append(' ').Append(unit);
                if (summary.MonthChangePercent is { } change && summary.PreviousMonthLabelFa is { } previous)
                    text.Append(" (").Append(ImeFa.SignedPercent(change)).Append(" نسبت به ").Append(previous).Append(')');
            }

            if (summary.WindowChangePercent is { } window)
                text.Append("\n• تغییر از ").Append(summary.FirstMonthLabelFa).Append(": ").Append(ImeFa.SignedPercent(window));
            if (summary.LastMonthCompetitionPercent is { } competition)
                text.Append("\n• رقابت ").Append(summary.LastMonthLabelFa).Append(": ").Append(ImeFa.SignedPercent(competition)).Append(" بالاتر از قیمت پایه");
            if (summary.LastMonthDemandToSupply is { } ratio)
                text.Append("\n• تقاضا به عرضه: ").Append(ProductionSalesTrendTextComposer.Quantity(Math.Round(ratio, 2))).Append(" برابر");
            if (summary.LastMonthSoldQuantity > 0m)
                text.Append("\n• فروش ").Append(summary.LastMonthLabelFa).Append(": ")
                    .Append(ProductionSalesTrendTextComposer.Quantity(Math.Round(summary.LastMonthSoldQuantity))).Append(' ').Append(main.QuantityUnit);
        }

        var months = main.Months.Where(point => point.Price is not null).TakeLast(TextMonths).ToList();
        if (months.Count > 1)
        {
            text.Append("\n\nمیانگین ماهانه (").Append(BucketLine(main)).Append("):");
            var codal = card.CodalRates.ToDictionary(point => point.YearMonth, point => point.RateToman);
            foreach (var point in months)
            {
                text.Append("\n").Append(ImeFa.Month(point.YearMonth)).Append(": ").Append(Price(point.Price!.Value));
                if (codal.TryGetValue(point.YearMonth, out var rate)) text.Append(" (کدال: ").Append(Price(rate)).Append(')');
            }
        }

        foreach (var other in card.OtherSeries.Where(series => series.Months.Any(point => point.Price is not null)))
        {
            var last = other.Months.Last(point => point.Price is not null);
            text.Append("\n• ").Append(BucketLine(other)).Append(" ").Append(ImeFa.Month(last.YearMonth)).Append(": ")
                .Append(Price(last.Price!.Value)).Append(' ').Append(other.PriceUnit);
        }

        if (card.Grades.Count > 1) text.Append("\n\nگریدها: ").Append(string.Join("، ", card.Grades));
        if (card.CodalNoteFa is { } codalNote) text.Append("\n\n").Append(codalNote);
        text.Append("\n\n").Append(card.DisclaimerFa);
        return text.ToString();
    }

    private static string ComposeList(ImeProductPriceCard card)
    {
        var text = new StringBuilder();
        text.Append(card.NoteFa ?? $"محصولات {card.Symbol} در بورس کالا ({card.FromLabelFa} تا {card.ToLabelFa}):");
        foreach (var item in card.Products)
        {
            text.Append("\n• ").Append(item.Label);
            if (item.LastPrice is { } price && item.PriceUnit is { } unit)
                text.Append(": ").Append(Price(price)).Append(' ').Append(unit);
            if (item.LastTradeDateFa is { } date) text.Append(" (آخرین معامله ").Append(date).Append(')');
        }

        text.Append("\n\nبرای دیدن روند قیمت بپرسید: «روند قیمت ")
            .Append(card.Products.FirstOrDefault()?.Label ?? "محصول").Append(' ').Append(card.Symbol).Append(" در بورس کالا»");
        return text.ToString();
    }

    private static string BucketLine(ImePriceSeries series) =>
        ImeProductPriceCardBuilder.BucketFa(series.Bucket) + (series.Currency is { Length: > 0 } currency && series.Bucket == ImePriceBucket.Export ? $"، {currency}" : string.Empty);

    /// <summary>A price with Persian digits and separators, no decimals from 1,000 up.</summary>
    public static string Price(decimal value)
    {
        var rounded = Math.Round(value, Math.Abs(value) >= 1_000m ? 0 : 2, MidpointRounding.AwayFromZero);
        return ProductionSalesNotes.Digits(rounded.ToString("#,##0.##", CultureInfo.InvariantCulture).Replace('.', '٫').Replace(',', '٬'));
    }
}
