using FinancialCopilot.Application.FinancialData.FundPortfolio.Holders;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Application.FinancialData.Shareholders.Answers;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Domain.Financial.Shareholders;

namespace FinancialCopilot.Application.DataTools.Codal;

/// <summary>
/// Feature 204 phase 2: the envelope of every Codal / Noavaran Data Tool answer. <see cref="Data"/> is the chat card of
/// the same question (its versioned payload), so the MCP numbers are the chat's numbers by construction (AC-2).
/// </summary>
/// <param name="Source">Where the stored data came from (e.g. «Noavaran monthly portfolio disclosures»).</param>
/// <param name="MoneyUnit">IRR (rials) or IRT (tomans): the unit of every money field of <see cref="Data"/>.</param>
public sealed record CodalToolResponse<T>(
    DataToolError? Error,
    string Source,
    string DataSourceClass,
    string MoneyUnit,
    T? Data,
    IReadOnlyList<SymbolMatch>? Suggestions = null)
    where T : class;

public static class CodalToolText
{
    public const string LicensedNoavaran = "licensed-noavaran";
    public const string Rials = "IRR";
    public const string Tomans = "IRT";
    public const string MillionRials = "IRR_MILLION";
    public const string BillionTomans = "IRT_BILLION";
    /// <summary>The answer carries no money amounts (e.g. the disclosure listing).</summary>
    public const string NoMoney = "none";

    public static CodalToolResponse<T> Fail<T>(string source, string moneyUnit, DataToolError error, IReadOnlyList<SymbolMatch>? suggestions = null)
        where T : class =>
        new(error, source, LicensedNoavaran, moneyUnit, null, suggestions);

    public static CodalToolResponse<T> Ok<T>(string source, string moneyUnit, T data) where T : class =>
        new(null, source, LicensedNoavaran, moneyUnit, data);
}

/// <summary>Up to five instruments close to a name that was not found, so the caller can retry with one of them.</summary>
public sealed class SymbolSuggestions(SearchSymbolsTool search)
{
    public async Task<IReadOnlyList<SymbolMatch>> ForAsync(string text, CancellationToken cancellationToken)
    {
        var response = await search.ExecuteAsync(new SearchSymbolsRequest(text, 5), cancellationToken);
        return response.Matches;
    }
}

// ---------- get_major_shareholders ----------

public sealed record MajorShareholdersToolRequest(string Symbol, string? Window = null);

/// <summary>Major shareholders of one share (Feature 182 card): the latest list and its changes over latest/d7/d30/d90.</summary>
public sealed class GetMajorShareholdersTool(IGetMajorShareholdersCardUseCase useCase, SymbolSuggestions suggestions)
{
    public const string Source = "Codal major-shareholder lists stored by Sapio";

    public async Task<CodalToolResponse<MajorShareholdersCard>> ExecuteAsync(MajorShareholdersToolRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var symbol = DataToolText.PersianLetters(request.Symbol?.Trim() ?? string.Empty);
        if (symbol.Length == 0)
            return CodalToolText.Fail<MajorShareholdersCard>(Source, CodalToolText.Tomans, new("empty_symbol", "Give a share symbol, e.g. فولاد."));
        var window = ShareholdingWindow.Latest;
        if (!string.IsNullOrWhiteSpace(request.Window))
        {
            if (ShareholdingWindows.Parse(request.Window.Trim().ToLowerInvariant()) is not { } parsed)
                return CodalToolText.Fail<MajorShareholdersCard>(Source, CodalToolText.Tomans,
                    new("bad_window", "window must be latest, d7, d30 or d90."));
            window = parsed;
        }

        var result = await useCase.ExecuteAsync(null, symbol,
            new MajorShareholdersRequest(MajorShareholdersView.Changes, window), cancellationToken);
        return result.Failure switch
        {
            MajorShareholdersFailure.None when result.Card is not null => CodalToolText.Ok(Source, CodalToolText.Tomans, result.Card),
            MajorShareholdersFailure.NoSnapshot => CodalToolText.Fail<MajorShareholdersCard>(Source, CodalToolText.Tomans,
                new("no_data", $"No major-shareholder list of {symbol} is stored yet.")),
            _ => CodalToolText.Fail<MajorShareholdersCard>(Source, CodalToolText.Tomans,
                new("not_found", $"'{symbol}' is not a listed share. See suggestions or use search_symbols."),
                await suggestions.ForAsync(symbol, cancellationToken))
        };
    }
}

// ---------- get_holder_holdings ----------

public sealed record HolderHoldingsToolRequest(string Holder);

/// <summary>Reverse lookup (change 182 holder-holdings): the shares a holder, named in full or in part, holds ≥ 1% of.</summary>
public sealed class GetHolderHoldingsTool(IGetShareholderHoldingsCardUseCase useCase)
{
    public const string Source = "Codal major-shareholder lists stored by Sapio";

    public async Task<CodalToolResponse<ShareholderHoldingsCard>> ExecuteAsync(HolderHoldingsToolRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var holder = DataToolText.PersianLetters(request.Holder?.Trim() ?? string.Empty);
        var result = await useCase.ExecuteAsync(holder, cancellationToken);
        return result.Failure switch
        {
            ShareholderHoldingsFailure.None when result.Card is not null => CodalToolText.Ok(Source, CodalToolText.Tomans, result.Card),
            ShareholderHoldingsFailure.QueryTooShort => CodalToolText.Fail<ShareholderHoldingsCard>(Source, CodalToolText.Tomans,
                new("query_too_short", "Give more of the holder's name (at least a full word).")),
            ShareholderHoldingsFailure.NoLists => CodalToolText.Fail<ShareholderHoldingsCard>(Source, CodalToolText.Tomans,
                new("no_data", "No major-shareholder lists are stored yet.")),
            _ => CodalToolText.Fail<ShareholderHoldingsCard>(Source, CodalToolText.Tomans,
                new("not_found", $"No major shareholder matches '{holder}'."))
        };
    }
}

// ---------- get_fund_portfolio ----------

public sealed record FundPortfolioToolRequest(string Fund, string? Month = null, int? Limit = null, int? Offset = null);

/// <summary>A fund that matched a name only partly: the caller picks one by its symbol.</summary>
public sealed record FundCandidate(string Name, string? Symbol);

/// <summary>The fund card with <see cref="FundPortfolioCard.Holdings"/> paged (largest weight first, as the card orders them).</summary>
public sealed record FundPortfolioToolData(FundPortfolioCard Card, int HoldingsTotal, int? NextOffset);

/// <summary>A fund's monthly portfolio (Feature 179 card): mix, holdings with weight and value, the month's trades.</summary>
public sealed class GetFundPortfolioTool(IFundAliasCatalog funds, IGetFundPortfolioCardUseCase useCase)
{
    public const string Source = "Noavaran monthly fund portfolio disclosures (Codal)";
    public const int MaxLimit = 100;

    public async Task<CodalToolResponse<FundPortfolioToolData>> ExecuteAsync(FundPortfolioToolRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (fund, error) = await FundResolver.ResolveAsync(funds, request.Fund, cancellationToken);
        if (fund is null)
            return CodalToolText.Fail<FundPortfolioToolData>(Source, CodalToolText.Rials, error!);

        FundPortfolioMonthQuery? month = null;
        if (!string.IsNullOrWhiteSpace(request.Month))
        {
            if (FundMonthText.Parse(request.Month) is not { } parsed)
                return CodalToolText.Fail<FundPortfolioToolData>(Source, CodalToolText.Rials,
                    new("bad_month", "month must be a Jalali year/month like 1405/08 or a month name like آبان."));
            month = parsed;
        }

        var result = await useCase.ExecuteAsync(fund.FundId, null, month, cancellationToken);
        if (result.Failure != FundPortfolioCardFailure.None || result.Card is null)
        {
            var available = string.Join(", ", (result.MonthsOnFile ?? []).Take(12).Select(item => item.PeriodEndJalali ?? item.PeriodEndDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
            return CodalToolText.Fail<FundPortfolioToolData>(Source, CodalToolText.Rials, result.Failure switch
            {
                FundPortfolioCardFailure.MonthNotOnFile => new("month_not_on_file", $"That month is not on file for {fund.DisplayName}. Months on file: {available}."),
                FundPortfolioCardFailure.NoReport => new("no_data", $"No monthly portfolio of {fund.DisplayName} is stored."),
                _ => new("not_found", $"Fund '{request.Fund}' was not found.")
            });
        }

        var card = result.Card;
        var limit = Math.Clamp(request.Limit ?? 50, 1, MaxLimit);
        var offset = Math.Max(0, request.Offset ?? 0);
        var page = card.Holdings.Skip(offset).Take(limit).ToList();
        var next = offset + page.Count < card.Holdings.Count ? offset + page.Count : (int?)null;
        return CodalToolText.Ok(Source, CodalToolText.Rials,
            new FundPortfolioToolData(card with { Holdings = page }, card.Holdings.Count, next));
    }
}

/// <summary>Name → fund over the chat's fund aliases (funds with a stored monthly report).</summary>
public static class FundResolver
{
    public static async Task<(FundAliasEntry? Fund, DataToolError? Error)> ResolveAsync(
        IFundAliasCatalog funds, string? text, CancellationToken cancellationToken)
    {
        var key = FundSecurityName.Normalize(DataToolText.PersianLetters(text?.Trim() ?? string.Empty));
        if (key.Length == 0)
            return (null, new DataToolError("empty_fund", "Give a fund symbol or name, e.g. اطلس."));
        var entries = await funds.GetAsync(cancellationToken);
        var exact = entries.Where(entry =>
                (entry.Symbol is { } symbol && FundSecurityName.Normalize(symbol) == key) ||
                entry.Aliases.Contains(key, StringComparer.Ordinal))
            .ToList();
        if (exact.Count == 1)
            return (exact[0], null);
        var candidates = exact.Count > 1
            ? exact
            : entries.Where(entry => entry.Aliases.Any(alias => alias.Contains(key, StringComparison.Ordinal))).Take(10).ToList();
        if (candidates.Count == 1)
            return (candidates[0], null);
        if (candidates.Count == 0)
            return (null, new DataToolError("not_found", $"No fund with a stored portfolio matches '{text}'."));
        var names = string.Join(", ", candidates.Take(10).Select(entry => entry.Symbol is null ? entry.DisplayName : $"{entry.Symbol} ({entry.DisplayName})"));
        return (null, new DataToolError("ambiguous", $"'{text}' matches several funds: {names}. Pass the symbol."));
    }
}

/// <summary>«1405/08», «۱۴۰۵/۰۸», «آبان», «آبان ۱۴۰۵».</summary>
public static class FundMonthText
{
    private static readonly string[] Months =
        ["فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور", "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"];

    public static FundPortfolioMonthQuery? Parse(string text)
    {
        var value = Domain.Financial.MarketFilters.FilterExpressionParser.NormalizeDigits(DataToolText.PersianLetters(text.Trim()))
            .Replace('-', '/');
        var parts = value.Split('/', StringSplitOptions.TrimEntries);
        if (parts.Length == 2 && int.TryParse(parts[0], out var year) && int.TryParse(parts[1], out var number) &&
            year is >= 1380 and <= 1500 && number is >= 1 and <= 12)
            return new FundPortfolioMonthQuery(number, year);

        var words = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length is < 1 or > 2)
            return null;
        var index = Array.IndexOf(Months, words[0]);
        if (index < 0)
            return null;
        int? withYear = null;
        if (words.Length == 2)
        {
            if (!int.TryParse(words[1], out var parsedYear) || parsedYear is < 1380 or > 1500)
                return null;
            withYear = parsedYear;
        }

        return new FundPortfolioMonthQuery(index + 1, withYear);
    }
}

// ---------- get_fund_holders ----------

public sealed record FundHoldersToolRequest(
    string Symbol, string? Measure = null, int? Months = null, string? Order = null, int? Limit = null);

/// <summary>Reverse lookup (Feature 180 card): the funds that hold, entered, left, bought or sold one share.</summary>
public sealed class GetFundHoldersTool(IGetFundHoldersCardUseCase useCase, SymbolSuggestions suggestions)
{
    public const string Source = "Noavaran monthly fund portfolio disclosures (Codal)";

    public async Task<CodalToolResponse<FundHoldersCard>> ExecuteAsync(FundHoldersToolRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var symbol = DataToolText.PersianLetters(request.Symbol?.Trim() ?? string.Empty);
        if (symbol.Length == 0)
            return CodalToolText.Fail<FundHoldersCard>(Source, CodalToolText.Rials, new("empty_symbol", "Give a share symbol, e.g. شپنا."));
        var measure = FundHoldersMeasure.Holders;
        if (!string.IsNullOrWhiteSpace(request.Measure))
        {
            if (FundHoldersMeasures.Parse(request.Measure.Trim().ToLowerInvariant()) is not { } parsed)
                return CodalToolText.Fail<FundHoldersCard>(Source, CodalToolText.Rials,
                    new("bad_measure", $"measure must be one of: {string.Join(", ", FundHoldersMeasures.All)}."));
            measure = parsed;
        }

        var order = FundHoldersOrder.Weight;
        if (!string.IsNullOrWhiteSpace(request.Order) && !Enum.TryParse(request.Order.Trim(), ignoreCase: true, out order))
            return CodalToolText.Fail<FundHoldersCard>(Source, CodalToolText.Rials, new("bad_order", "order must be weight, value or quantity."));
        if (request.Limit is { } limit && (limit < 1 || limit > CodalCompact.MaxFundLimit))
            return CodalToolText.Fail<FundHoldersCard>(Source, CodalToolText.Rials,
                new("bad_limit", $"limit must be 1–{CodalCompact.MaxFundLimit}."));
        if (request.Months is { } months && (months < 1 || months > FundHoldersWindow.MaximumMonths))
            return CodalToolText.Fail<FundHoldersCard>(Source, CodalToolText.Rials,
                new("bad_months", $"months must be 1–{FundHoldersWindow.MaximumMonths}."));

        var result = await useCase.ExecuteAsync(null, symbol, new FundHoldersRequest(measure, request.Months, order), cancellationToken);
        return result.Failure switch
        {
            FundHoldersFailure.None when result.Card is not null => CodalToolText.Ok(Source, CodalToolText.Rials,
                CodalCompact.FundHolders(result.Card, measure, request.Limit ?? CodalCompact.DefaultFundLimit)),
            FundHoldersFailure.NoReports => CodalToolText.Fail<FundHoldersCard>(Source, CodalToolText.Rials,
                new("no_data", "No fund portfolio reports are stored for that period.")),
            FundHoldersFailure.NoFundHolds => CodalToolText.Fail<FundHoldersCard>(Source, CodalToolText.Rials,
                new("no_fund_holds", $"No fund on file held {symbol} in the last {result.Window.Months} month(s) of reports.")),
            _ => CodalToolText.Fail<FundHoldersCard>(Source, CodalToolText.Rials,
                new("not_found", $"'{symbol}' is not a listed share. See suggestions or use search_symbols."),
                await suggestions.ForAsync(symbol, cancellationToken))
        };
    }
}
