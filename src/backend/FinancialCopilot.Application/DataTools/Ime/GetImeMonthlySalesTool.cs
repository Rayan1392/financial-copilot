using FinancialCopilot.Application.DataTools.Codal;
using FinancialCopilot.Application.FinancialData.Ime;

namespace FinancialCopilot.Application.DataTools.Ime;

public sealed record ImeMonthlySalesToolRequest(string Symbol, int? Months = null, string? Month = null);

/// <summary>
/// Feature 205 FR-13: the chat card of «فروش بورس کالای X» (same rules, same numbers, AC-11): the month's spot, export and
/// forward value, the same-trading-days comparisons, the Codal sales estimate or why there is none, and the last months
/// with their Codal sales. Money in thousand rials (IRR_THOUSAND); divide by 10,000,000 for billion tomans.
/// </summary>
public sealed class GetImeMonthlySalesTool(IGetImeSalesPreviewCardUseCase useCase, SymbolSuggestions suggestions)
{
    public const string Source = "Iran Mercantile Exchange physical and export trade statistics (ime.co.ir), stored by Sapio";
    public const string DataSource = "public-market";
    public const string ThousandRials = "IRR_THOUSAND";
    public const int MaxMonths = 12;

    public async Task<CodalToolResponse<ImeSalesPreviewCard>> ExecuteAsync(ImeMonthlySalesToolRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var symbol = DataToolText.PersianLetters(request.Symbol?.Trim() ?? string.Empty);
        if (symbol.Length == 0)
            return Fail(new("empty_symbol", "Give a company symbol, e.g. فولاد."));
        if (request.Months is { } months && (months < 1 || months > MaxMonths))
            return Fail(new("bad_months", $"months must be 1–{MaxMonths}."));
        int? yearMonth = null;
        if (!string.IsNullOrWhiteSpace(request.Month))
        {
            if (!TryParseMonth(request.Month, out var parsed))
                return Fail(new("bad_month", "month must be a Jalali month like 1405/09."));
            yearMonth = parsed;
        }

        var result = await useCase.ExecuteAsync(symbol, yearMonth, cancellationToken, request.Months ?? 6);
        if (result.Card is { } card) return new(null, Source, DataSource, ThousandRials, card);

        var matches = await suggestions.ForAsync(symbol, cancellationToken);
        return matches.Any(match => string.Equals(match.Symbol, symbol, StringComparison.Ordinal))
            ? Fail(new("no_data", $"{symbol} has no commodity exchange sale stored, or no producer is mapped to it yet."))
            : new(new("not_found", $"'{symbol}' is not a company with commodity exchange sales. See suggestions or use search_symbols."),
                Source, DataSource, ThousandRials, null, matches);
    }

    private static bool TryParseMonth(string text, out int yearMonth)
    {
        yearMonth = 0;
        var digits = new string(text.Trim().Select(character => character is >= '۰' and <= '۹' ? (char)('0' + character - '۰') : character).ToArray());
        var parts = digits.Split('/', '-');
        if (parts.Length != 2 || !int.TryParse(parts[0], out var year) || !int.TryParse(parts[1], out var month)) return false;
        yearMonth = year * 100 + month;
        return ImeShamsiDate.IsValidYearMonth(yearMonth);
    }

    private static CodalToolResponse<ImeSalesPreviewCard> Fail(DataToolError error) =>
        new(error, Source, DataSource, ThousandRials, null);
}
