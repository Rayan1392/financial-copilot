using FinancialCopilot.Application.DataTools.Codal;
using FinancialCopilot.Application.FinancialData.Ime;

namespace FinancialCopilot.Application.DataTools.Ime;

/// <param name="Days">Window ending today in days, 1–1,830; default 90 (OQ-587).</param>
public sealed record ImeCompanyProductsToolRequest(string Symbol, int? Days = null);

/// <summary>
/// Feature 214 A7: every product of one company on the commodity exchange in a window, as the chat card shows it:
/// value (thousand rial and billion toman), share, sold and offered quantity, last price, month change, competition %
/// and demand ÷ supply, per product and per segment (all, cash, credit, forward, export).
/// </summary>
public sealed class GetImeCompanyProductsTool(GetImeCompanyProductsUseCase useCase, SymbolSuggestions suggestions)
{
    public const string Source = GetImeMonthlySalesTool.Source;
    public const string DataSource = GetImeMonthlySalesTool.DataSource;
    public const string Unit = "IRR_THOUSAND";

    public async Task<CodalToolResponse<ImeCompanyProductsView>> ExecuteAsync(ImeCompanyProductsToolRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var symbol = DataToolText.PersianLetters(request.Symbol?.Trim() ?? string.Empty);
        if (symbol.Length == 0)
            return Fail(new("empty_symbol", "Give a company symbol, e.g. شاراک."));
        if (request.Days is < 1 or > GetImeCompanyProductsUseCase.MaxDays)
            return Fail(new("bad_days", $"days must be 1–{GetImeCompanyProductsUseCase.MaxDays}."));

        var result = await useCase.ExecuteAsync(new ImeCompanyProductsRequest(null, symbol, request.Days), cancellationToken);
        switch (result.Status)
        {
            case ImeCompanyProductsStatus.Ok:
                return new(result.WidenedFromDays is { } days
                        ? new("widened", $"No commodity exchange row in the last {days} days; data covers the last 12 months.")
                        : null,
                    Source, DataSource, Unit, result.View);
            case ImeCompanyProductsStatus.NoGoods:
                return Fail(new("no_data", $"{symbol} has no commodity exchange trade in the last 12 months."));
            default:
                var matches = await suggestions.ForAsync(symbol, cancellationToken);
                return new(new("not_found", $"'{symbol}' is not mapped to a commodity exchange producer. See suggestions or use search_symbols."),
                    Source, DataSource, Unit, null, matches);
        }
    }

    private static CodalToolResponse<ImeCompanyProductsView> Fail(DataToolError error) => new(error, Source, DataSource, Unit, null);
}
