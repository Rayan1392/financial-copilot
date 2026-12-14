using System.Globalization;
using FinancialCopilot.Application.FinancialData.BalanceSheetReport;
using FinancialCopilot.Application.FinancialData.CashFlowReport;
using FinancialCopilot.Application.FinancialData.FundCatalog;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Domain.Financial.FundCatalog;

namespace FinancialCopilot.Application.DataTools.Codal;

// Feature 204 phase 2, PR 2: financial statements, monthly sales, fund lists and the disclosure listing. Each tool wraps
// the use case the chat answer of the same question uses, so the numbers are the chat's (AC-2).

// ---------- get_financial_statement ----------

public sealed record FinancialStatementToolRequest(string Symbol, string? Statement = null, int? Quarters = null);

/// <summary>Exactly one of the three reports is set, by <see cref="Statement"/>.</summary>
public sealed record FinancialStatementToolData(
    string Statement,
    QuarterlyFinancialReportTableResult? Income,
    BalanceSheetReportResult? Balance,
    CashFlowReportResult? CashFlow);

/// <summary>
/// Income statement by quarter (Feature 144 quarterly table), balance sheet (Feature 154 report) or cash flow
/// (Feature 161 report) of one company, from the Noavaran statements Sapio stores. Amounts are million rials.
/// </summary>
public sealed class GetFinancialStatementTool(
    IQuarterlyFinancialReportsQueryUseCase quarterly,
    IBalanceSheetReportQueryUseCase balanceSheet,
    ICashFlowReportQueryUseCase cashFlow,
    SymbolSuggestions suggestions)
{
    public const string Source = "Noavaran financial statements (Codal)";
    public const string Income = "income";
    public const string Balance = "balance";
    public const string CashFlow = "cashflow";
    public const int MaxQuarters = 8;
    public const int DefaultQuarters = 5;

    public async Task<CodalToolResponse<FinancialStatementToolData>> ExecuteAsync(
        FinancialStatementToolRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var symbol = DataToolText.PersianLetters(request.Symbol?.Trim() ?? string.Empty);
        if (symbol.Length == 0)
            return Fail(new("empty_symbol", "Give a company symbol, e.g. فولاد."));
        var statement = string.IsNullOrWhiteSpace(request.Statement) ? Income : request.Statement.Trim().ToLowerInvariant();
        if (request.Quarters is { } quarters && (quarters < 1 || quarters > MaxQuarters))
            return Fail(new("bad_quarters", $"quarters must be 1–{MaxQuarters}."));

        switch (statement)
        {
            case Income:
            {
                var result = await quarterly.ExecuteAsync(
                    new QuarterlyFinancialReportTableQuery(string.Empty, symbol, request.Quarters ?? DefaultQuarters), cancellationToken);
                return result.Outcome switch
                {
                    QuarterlyFinancialReportOutcome.SuccessfulTable or QuarterlyFinancialReportOutcome.PartialTable =>
                        Ok(new(Income, CodalCompact.Income(result), null, null)),
                    QuarterlyFinancialReportOutcome.CompanyNotFound => await NotFoundAsync(symbol, cancellationToken),
                    QuarterlyFinancialReportOutcome.CompanyAmbiguous => Fail(Ambiguous(symbol)),
                    QuarterlyFinancialReportOutcome.InvalidQuery => Fail(new("bad_request", result.Reason ?? "The request is not valid.")),
                    _ => Fail(NoData(symbol, result.Reason ?? result.Outcome.ToString()))
                };
            }
            case Balance:
            {
                var result = await balanceSheet.ExecuteAsync(new BalanceSheetReportRequest(symbol), cancellationToken);
                return await MapReportAsync(result.Outcome, result.OutcomeReason ?? result.OutcomeMessage, symbol,
                    () => new(Balance, null, CodalCompact.Balance(result), null), cancellationToken);
            }
            case CashFlow:
            {
                var result = await cashFlow.ExecuteAsync(new CashFlowReportRequest(symbol), cancellationToken);
                return await MapReportAsync(result.Outcome, result.OutcomeReason ?? result.Message, symbol,
                    () => new(CashFlow, null, null, CodalCompact.CashFlow(result)), cancellationToken);
            }
            default:
                return Fail(new("bad_statement", "statement must be income, balance or cashflow."));
        }
    }

    private async Task<CodalToolResponse<FinancialStatementToolData>> MapReportAsync(
        string outcome, string? reason, string symbol, Func<FinancialStatementToolData> data, CancellationToken cancellationToken) =>
        outcome switch
        {
            BalanceSheetOutcomes.Available => Ok(data()),
            BalanceSheetOutcomes.CompanyUnresolved => await NotFoundAsync(symbol, cancellationToken),
            BalanceSheetOutcomes.CompanyAmbiguous => Fail(Ambiguous(symbol)),
            _ => Fail(NoData(symbol, reason ?? outcome))
        };

    private async Task<CodalToolResponse<FinancialStatementToolData>> NotFoundAsync(string symbol, CancellationToken cancellationToken) =>
        CodalToolText.Fail<FinancialStatementToolData>(Source, CodalToolText.MillionRials,
            new("not_found", $"'{symbol}' is not a company with stored statements. See suggestions or use search_symbols."),
            await suggestions.ForAsync(symbol, cancellationToken));

    private static DataToolError Ambiguous(string symbol) =>
        new("ambiguous", $"'{symbol}' matches more than one company. Pass the exact symbol (search_symbols).");

    private static DataToolError NoData(string symbol, string reason) =>
        new("no_data", $"No usable statement of {symbol} is stored (reason: {reason}).");

    private static CodalToolResponse<FinancialStatementToolData> Ok(FinancialStatementToolData data) =>
        CodalToolText.Ok(Source, CodalToolText.MillionRials, data);

    private static CodalToolResponse<FinancialStatementToolData> Fail(DataToolError error) =>
        CodalToolText.Fail<FinancialStatementToolData>(Source, CodalToolText.MillionRials, error);
}

// ---------- get_monthly_activity ----------

public sealed record MonthlyActivityToolRequest(string Symbol, int? Months = null);

/// <summary>
/// Monthly sales of one company (Feature 076 trend snapshots behind the chat's «فروش ماهانه X» chart): the latest
/// month, the same month last year, the 12-month average, year-to-date and one point per fiscal month. Amounts are
/// billion tomans, as the chat shows them.
/// </summary>
public sealed class GetMonthlyActivityTool(IMonthlyActivityTrendQueryUseCase useCase, SymbolSuggestions suggestions)
{
    public const string Source = "Noavaran monthly production and sales reports (Codal)";
    public const int MaxMonths = 24;

    public async Task<CodalToolResponse<MonthlyActivityTrendResponse>> ExecuteAsync(
        MonthlyActivityToolRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var symbol = DataToolText.PersianLetters(request.Symbol?.Trim() ?? string.Empty);
        if (symbol.Length == 0)
            return Fail(new("empty_symbol", "Give a company symbol, e.g. فولاد."));
        if (request.Months is { } months && (months < 1 || months > MaxMonths))
            return Fail(new("bad_months", $"months must be 1–{MaxMonths}."));

        var result = await useCase.ExecuteAsync(new MonthlyActivityTrendQuery(
            string.Empty, symbol, LastAvailableMonths: request.Months), cancellationToken);
        if (result is not null)
            return CodalToolText.Ok(Source, CodalToolText.BillionTomans, result);

        // The use case answers null both for an unknown company and for one with no stored month: the symbol search
        // tells them apart.
        var matches = await suggestions.ForAsync(symbol, cancellationToken);
        return matches.Any(match => string.Equals(match.Symbol, symbol, StringComparison.Ordinal))
            ? Fail(new("no_data", $"No monthly activity report of {symbol} is stored."))
            : CodalToolText.Fail<MonthlyActivityTrendResponse>(Source, CodalToolText.BillionTomans,
                new("not_found", $"'{symbol}' is not a company with stored monthly reports. See suggestions or use search_symbols."),
                matches);
    }

    private static CodalToolResponse<MonthlyActivityTrendResponse> Fail(DataToolError error) =>
        CodalToolText.Fail<MonthlyActivityTrendResponse>(Source, CodalToolText.BillionTomans, error);
}

// ---------- list_funds ----------

public sealed record ListFundsToolRequest(string Category, int? Limit = null, int? Offset = null);

/// <summary>The category card with <see cref="FundCategoryListCard.Rows"/> paged (largest market value first).</summary>
public sealed record ListFundsToolData(FundCategoryListCard Card, int? NextOffset);

/// <summary>The funds of one Feature 187 category (the chat's «فهرست صندوق‌های X»), sorted by market value.</summary>
public sealed class ListFundsTool(IGetFundCategoryListCardUseCase useCase)
{
    public const string Source = "Sapio fund catalog (Feature 187 categories) with TSETMC prices";
    public const int MaxLimit = 100;

    public static string Categories => string.Join(", ", FundCategories.Listed.Select(FundCategories.Code));

    public async Task<CodalToolResponse<ListFundsToolData>> ExecuteAsync(ListFundsToolRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (FundCategories.FromCode(request.Category) is not { } category || category == FundCategory.Unknown)
            return Fail(new("bad_category", $"category must be one of: {Categories}."));

        var result = await useCase.ExecuteAsync(category, cancellationToken);
        if (result.CatalogEmpty)
            return Fail(new("no_data", "The fund catalog has not been built yet."));
        if (result.Card is null)
            return Fail(new("no_data", $"No fund is listed under {FundCategories.Code(category)} yet."));

        var card = result.Card;
        var limit = Math.Clamp(request.Limit ?? 50, 1, MaxLimit);
        var offset = Math.Max(0, request.Offset ?? 0);
        var page = card.Rows.Skip(offset).Take(limit).ToList();
        var next = offset + page.Count < card.Rows.Count ? offset + page.Count : (int?)null;
        return CodalToolText.Ok(Source, CodalToolText.Rials, new ListFundsToolData(card with { Rows = page }, next));
    }

    private static CodalToolResponse<ListFundsToolData> Fail(DataToolError error) =>
        CodalToolText.Fail<ListFundsToolData>(Source, CodalToolText.Rials, error);
}

// ---------- list_disclosures ----------

public sealed record ListDisclosuresToolRequest(
    string? Symbol = null,
    IReadOnlyList<string>? Types = null,
    string? From = null,
    string? To = null,
    int? Page = null,
    int? PageSize = null);

/// <summary>
/// Codal letters Sapio stores (Spec 112 feed: monthly production/sales, income statement, balance sheet, cash flow),
/// newest first, over at most <see cref="MaxDays"/> days, with the coverage and freshness of the feed.
/// </summary>
public sealed class ListDisclosuresTool(IDisclosureListingUseCase useCase, TimeProvider timeProvider)
{
    public const string Source = "Codal disclosures stored by Sapio (Noavaran feed)";
    public const int MaxDays = 90;
    public const int DefaultDays = 30;
    public const int MaxPageSize = 50;
    public const string Channel = "mcp";

    private static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);

    private static readonly IReadOnlyDictionary<string, CompanyDisclosureType> TypeCodes =
        new Dictionary<string, CompanyDisclosureType>(StringComparer.OrdinalIgnoreCase)
        {
            ["monthly"] = CompanyDisclosureType.MonthlyProductionSales,
            ["income"] = CompanyDisclosureType.IncomeStatement,
            ["balance"] = CompanyDisclosureType.BalanceSheet,
            ["cashflow"] = CompanyDisclosureType.CashFlowStatement
        };

    public static string Types => string.Join(", ", TypeCodes.Keys);

    public async Task<CodalToolResponse<DisclosureListingResult>> ExecuteAsync(
        ListDisclosuresToolRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var types = new List<CompanyDisclosureType>();
        foreach (var code in request.Types ?? [])
        {
            if (!TypeCodes.TryGetValue(code.Trim(), out var type))
                return Fail(new("bad_type", $"types must be from: {Types}."));
            types.Add(type);
        }

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().ToOffset(TehranOffset).DateTime);
        DateOnly to = today, from;
        if (!string.IsNullOrWhiteSpace(request.To) && !MarketAsOfResolver.TryParseDate(request.To, out to))
            return Fail(BadDate(request.To));
        if (!string.IsNullOrWhiteSpace(request.From))
        {
            if (!MarketAsOfResolver.TryParseDate(request.From, out from))
                return Fail(BadDate(request.From));
        }
        else
        {
            from = to.AddDays(-(DefaultDays - 1));
        }

        if (from > to)
            return Fail(new("bad_range", "from must not be after to."));
        if (to.DayNumber - from.DayNumber + 1 > MaxDays)
            return Fail(new("range_too_long", $"The date range may cover at most {MaxDays} days."));
        if (request.Page is < 1)
            return Fail(new("bad_page", "page must be 1 or more."));
        if (request.PageSize is { } size && (size < 1 || size > MaxPageSize))
            return Fail(new("bad_page_size", $"pageSize must be 1–{MaxPageSize}."));

        var symbol = string.IsNullOrWhiteSpace(request.Symbol) ? null : DataToolText.PersianLetters(request.Symbol.Trim());
        try
        {
            var result = await useCase.ExecuteAsync(new DisclosureListingQuery(
                types.Count == 0 ? null : types, symbol, PublishedFrom: from, PublishedTo: to,
                Page: request.Page ?? 1, PageSize: request.PageSize ?? 20, Channel: Channel,
                ExactSymbol: symbol is not null), cancellationToken);
            return CodalToolText.Ok(Source, CodalToolText.NoMoney, result);
        }
        catch (DisclosureListingValidationException exception)
        {
            return Fail(new("bad_request", exception.Message));
        }
    }

    private static DataToolError BadDate(string text) =>
        new("bad_date", string.Create(CultureInfo.InvariantCulture,
            $"'{text}' is not a date. Use yyyy-MM-dd (2026-12-09) or Jalali yyyy/MM/dd (1405/09/18)."));

    private static CodalToolResponse<DisclosureListingResult> Fail(DataToolError error) =>
        CodalToolText.Fail<DisclosureListingResult>(Source, CodalToolText.NoMoney, error);
}
