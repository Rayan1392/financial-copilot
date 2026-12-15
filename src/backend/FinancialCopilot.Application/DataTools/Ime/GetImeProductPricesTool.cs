using FinancialCopilot.Application.DataTools.Codal;
using FinancialCopilot.Application.FinancialData.Ime;

namespace FinancialCopilot.Application.DataTools.Ime;

/// <param name="Product">Product text («گندله») or an exact goods name; omit to list the company's products.</param>
/// <param name="From">Jalali date yyyy/MM/dd; default 12 months before <paramref name="To"/>.</param>
/// <param name="To">Jalali date yyyy/MM/dd; default today.</param>
/// <param name="Granularity">"day" (default) or "month".</param>
public sealed record ImeProductPricesToolRequest(string Symbol, string? Product = null, string? From = null, string? To = null, string? Granularity = null);

/// <summary>
/// Feature 208 A6: a company's product prices on the commodity exchange: volume-weighted price per ton (toman), base
/// price, competition %, demand ÷ supply and sold tonnage per day or month, split into cash, credit, forward and export
/// lines. Without a product, the company's product list.
/// </summary>
public sealed class GetImeProductPricesTool(GetImeProductPriceTrendUseCase useCase, SymbolSuggestions suggestions)
{
    public const string Source = GetImeMonthlySalesTool.Source;
    public const string DataSource = GetImeMonthlySalesTool.DataSource;
    public const string Unit = "TOMAN_PER_TON";

    public async Task<CodalToolResponse<ImeProductPriceResult>> ExecuteAsync(ImeProductPricesToolRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var symbol = DataToolText.PersianLetters(request.Symbol?.Trim() ?? string.Empty);
        if (symbol.Length == 0)
            return Fail(new("empty_symbol", "Give a company symbol, e.g. کگهر."));
        if (!TryDate(request.From, out var from) || !TryDate(request.To, out var to))
            return Fail(new("bad_date", "from/to must be Jalali dates like 1405/01/01."));
        var granularity = request.Granularity?.Trim().ToLowerInvariant();
        if (granularity is not (null or "" or "day" or "month"))
            return Fail(new("bad_granularity", "granularity must be day or month."));

        var result = await useCase.ExecuteAsync(
            new ImeProductPriceRequest(null, symbol, DataToolText.PersianLetters(request.Product ?? string.Empty), from, to), cancellationToken);
        if (granularity == "month")
            result = result with { Series = result.Series.Select(series => series with { Days = [] }).ToList() };

        switch (result.Status)
        {
            case ImeProductPriceStatus.Ok:
                return new(null, Source, DataSource, Unit, result);
            case ImeProductPriceStatus.ProductNotFound:
                return new(new("product_not_found", $"'{request.Product}' is not among {symbol}'s commodity exchange products; see data.products."),
                    Source, DataSource, Unit, result);
            case ImeProductPriceStatus.NoGoods:
                return Fail(new("no_data", $"{symbol} has no commodity exchange trade in the window."));
            default:
                var matches = await suggestions.ForAsync(symbol, cancellationToken);
                return new(new("not_found", $"'{symbol}' is not mapped to a commodity exchange producer. See suggestions or use search_symbols."),
                    Source, DataSource, Unit, null, matches);
        }
    }

    private static bool TryDate(string? text, out DateOnly? date)
    {
        date = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        var digits = new string(text.Trim().Select(character => character is >= '۰' and <= '۹' ? (char)('0' + character - '۰') : character).ToArray());
        if (!ImeShamsiDate.TryParse(digits, out var parsed)) return false;
        date = parsed;
        return true;
    }

    private static CodalToolResponse<ImeProductPriceResult> Fail(DataToolError error) => new(error, Source, DataSource, Unit, null);
}
