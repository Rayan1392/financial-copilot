using System.Diagnostics;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Domain.Financial.MarketFilters;

namespace FinancialCopilot.Application.DataTools;

/// <summary>
/// The as-of day of an answer. SessionState is TODAY's Tehran session at the time of the call (it tells whether a
/// newer day may still come); TradingDateFinal says whether the as-of day's bars are final.
/// </summary>
public sealed record AsOfInfo(
    string TradingDate,
    string TradingDateJalali,
    string SessionState,
    bool TradingDateFinal,
    string Reason,
    string ReasonFa)
{
    public static AsOfInfo From(MarketAsOf asOf) => new(
        asOf.TradingDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        asOf.TradingDateJalali,
        asOf.SessionStateCode,
        asOf.TradingDateFinal,
        asOf.Reason,
        asOf.ReasonFa);
}

// ---------- screen_market ----------

public sealed record ScreenMarketRequest(
    string Expression,
    string? AsOf = null,
    string? Universe = null,
    IReadOnlyList<string>? Markets = null,
    string? Sort = null,
    bool SortDescending = true,
    int? Limit = null,
    int? Offset = null,
    string? PriceBasis = null);

public sealed record ScreenMarketRow(
    string Symbol,
    string Name,
    long InsCode,
    decimal? Close,
    double? ClosePct,
    double? LastPct,
    decimal Volume,
    decimal Value,
    double? SortValue,
    IReadOnlyDictionary<string, double?> Explain,
    bool AdjustmentInWindow);

public sealed record ScreenMarketResponse(
    DataToolError? Error,
    string? Expression,
    AsOfInfo? AsOf,
    string Universe,
    int UniverseCount,
    int EvaluatedCount,
    int MatchedCount,
    IReadOnlyDictionary<string, int> Excluded,
    IReadOnlyList<ScreenMarketRow> Rows,
    string Sort,
    int Offset,
    int? NextOffset,
    MoneyUnits Units,
    IReadOnlyList<string> DataSources,
    long ComputedInMs,
    string PriceBasis = PriceAdjustmentBasisNames.Raw)
{
    public static ScreenMarketResponse Failed(DataToolError error, string universe = "shares") => new(
        error, null, null, universe, 0, 0, 0, new Dictionary<string, int>(), [], "value", 0, null, new MoneyUnits(),
        [], 0);
}

/// <summary>The <c>screen_market</c> Data Tool (design §5): a Market Filter Expression over the universe on one day.</summary>
public sealed class ScreenMarketTool(IMarketDataReader reader, MarketAsOfResolver asOfResolver, DataToolsOptions options)
{
    public const string TsetmcSource = "TSETMC end-of-day trades stored by Sapio (DailyInstrumentTrades)";
    public const string AdjustedSource = "Sapio adjusted bars, current generation (AdjustedDailyBars, Feature 199)";

    public async Task<ScreenMarketResponse> ExecuteAsync(ScreenMarketRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var stopwatch = Stopwatch.StartNew();
        var settings = options;

        if (!MarketUniversePolicy.TryParse(request.Universe, out var universe, out var universeError))
            return ScreenMarketResponse.Failed(universeError!);
        var universeCode = MarketUniversePolicy.CodeOf(universe);

        // The MCP tools keep published prices unless asked (OQ-535).
        if (!PriceAdjustmentBasisNames.TryParse(request.PriceBasis, PriceAdjustmentBasis.Raw, out var basis))
            return ScreenMarketResponse.Failed(
                new DataToolError("bad_price_basis", "priceBasis must be raw or adjusted.", null), universeCode);

        var parsed = FilterExpression.Parse(request.Expression, settings.Limits);
        if (!parsed.Succeeded)
            return ScreenMarketResponse.Failed(ToToolError(parsed.Error!, "expression"), universeCode);
        var expression = parsed.Expression!;

        FilterExpression? sort = null;
        if (!string.IsNullOrWhiteSpace(request.Sort))
        {
            var sortParsed = FilterExpressionParser.ParseValue(request.Sort, settings.Limits);
            if (!sortParsed.Succeeded)
                return ScreenMarketResponse.Failed(ToToolError(sortParsed.Error!, "sort"), universeCode);
            sort = sortParsed.Expression!;
        }

        var limit = Math.Clamp(request.Limit ?? 50, 1, settings.MaxRows);
        var offset = Math.Max(0, request.Offset ?? 0);

        var (asOf, asOfError) = await asOfResolver.ResolveAsync(request.AsOf, cancellationToken);
        if (asOf is null)
            return ScreenMarketResponse.Failed(asOfError!, universeCode);

        var lookback = Math.Max(expression.LookbackBars, sort?.LookbackBars ?? 1);
        var tradingDays = await reader.GetTradingDaysAsync(asOf.TradingDate, lookback, cancellationToken);
        var instruments = await reader.GetInstrumentsAsync(cancellationToken);
        // Load only the universe's instruments: the stored trades also hold options and orphan codes, which made long
        // windows read several times the rows the screen can use (prod: a 60-day window ran past the time limit).
        var candidates = instruments
            .Where(instrument => MarketUniversePolicy.Includes(universe, instrument, request.Markets))
            .ToList();
        // all_traded keeps every instrument, so a list of ids would only make the query longer.
        Guid[]? candidateIds = universe == MarketUniverse.AllTraded && request.Markets is not { Count: > 0 }
            ? null
            : candidates.Select(instrument => instrument.Id).ToArray();
        var bars = await reader.GetBarsAsync(tradingDays[^1], asOf.TradingDate, candidateIds, cancellationToken);
        var adjustments = lookback > 1
            ? await reader.GetAdjustmentsAsync(tradingDays[^1], asOf.TradingDate, candidateIds, cancellationToken)
            : [];
        var factorsByCode = basis == PriceAdjustmentBasis.Adjusted
            ? (await reader.GetAdjustmentFactorsAsync(tradingDays[^1], asOf.TradingDate,
                    candidateIds is null ? null : candidates.Select(instrument => instrument.InsCode).Distinct().ToArray(),
                    cancellationToken))
                .GroupBy(mark => mark.InsCode)
                .ToDictionary(group => group.Key, group => group.ToDictionary(mark => mark.Date, mark => mark.Factor))
            : null;

        var barsByInstrument = bars.GroupBy(bar => bar.InstrumentId)
            .ToDictionary(group => group.Key, group => (IReadOnlyDictionary<DateOnly, DailyBar>)group.ToDictionary(bar => bar.Date));
        var adjustmentsByInstrument = adjustments.GroupBy(mark => mark.InstrumentId)
            .ToDictionary(group => group.Key, group => group.Select(mark => mark.EffectiveDate).ToArray());

        var members = candidates
            .Where(instrument => universe != MarketUniverse.AllTraded ||
                (barsByInstrument.TryGetValue(instrument.Id, out var own) && own.ContainsKey(asOf.TradingDate)))
            .ToList();

        var excluded = new Dictionary<string, int>(StringComparer.Ordinal);
        var matched = new List<ScreenMarketRow>();
        var evaluated = 0;
        foreach (var instrument in members)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!barsByInstrument.TryGetValue(instrument.Id, out var ownBars))
            {
                Count(excluded, "no_trades_in_window");
                continue;
            }

            var aligned = new AlignedBarSeries(tradingDays, ownBars);
            if (tradingDays.Count < expression.LookbackBars)
            {
                Count(excluded, FilterUnknownReasons.InsufficientHistory);
                continue;
            }

            var hasAdjustment = adjustmentsByInstrument.TryGetValue(instrument.Id, out var adjustmentDates) &&
                adjustmentDates.Any(date => date > tradingDays[^1] && date <= asOf.TradingDate);
            IInstrumentBarSeries series = aligned;
            if (factorsByCode is not null)
            {
                var adjusted = factorsByCode.TryGetValue(instrument.InsCode, out var factors)
                    ? AdjustedBarSeries.Create(aligned, tradingDays.Select(day => factors.TryGetValue(day, out var factor) ? factor : (decimal?)null).ToArray())
                    : null;
                if (adjusted is null)
                {
                    Count(excluded, FilterUnknownReasons.NoAdjustedBars);
                    continue;
                }

                series = adjusted;
            }
            else if (expression.PriceSpan is { } span && expression.ComparesPricesAcrossDays && adjustmentDates is not null &&
                AdjustmentInside(adjustmentDates, tradingDays, span))
            {
                Count(excluded, FilterUnknownReasons.PriceAdjustmentInWindow);
                continue;
            }

            evaluated++;
            var outcome = FilterEvaluator.Evaluate(expression, series);
            if (outcome.Match == FilterMatch.Unknown)
            {
                Count(excluded, outcome.UnknownReason ?? FilterUnknownReasons.MissingData);
                continue;
            }

            if (outcome.Match != FilterMatch.Match)
                continue;

            var explain = new Dictionary<string, double?>(StringComparer.Ordinal);
            foreach (var operand in expression.Operands)
                explain[FilterPrinter.Print(operand)] = Round(FilterEvaluator.Value(operand, series));
            var today = aligned.BarAt(0);
            var sortValue = sort is null
                ? (double?)(double)(today?.Value ?? 0m)
                : FilterEvaluator.Value(sort.Root, series);
            matched.Add(new ScreenMarketRow(
                instrument.Symbol,
                instrument.Name,
                instrument.InsCode,
                today?.Close,
                Round(series.Get(BarField.ClosePercent, 0)),
                Round(series.Get(BarField.LastPercent, 0)),
                today?.Volume ?? 0m,
                today?.Value ?? 0m,
                Round(sortValue),
                explain,
                hasAdjustment));
        }

        // Deterministic order: sort value (nulls last), then traded value desc, then symbol (design §5.7).
        var ordered = (request.SortDescending
                ? matched.OrderBy(row => row.SortValue is null).ThenByDescending(row => row.SortValue)
                : matched.OrderBy(row => row.SortValue is null).ThenBy(row => row.SortValue))
            .ThenByDescending(row => row.Value)
            .ThenBy(row => row.Symbol, StringComparer.Ordinal)
            .ThenBy(row => row.InsCode)
            .ToList();
        var page = ordered.Skip(offset).Take(limit).ToList();
        var next = offset + page.Count < ordered.Count ? offset + page.Count : (int?)null;

        return new ScreenMarketResponse(
            null,
            expression.Normalized,
            AsOfInfo.From(asOf),
            universeCode,
            members.Count,
            evaluated,
            ordered.Count,
            excluded,
            page,
            sort?.Normalized ?? "value",
            offset,
            next,
            new MoneyUnits(),
            basis == PriceAdjustmentBasis.Adjusted ? [TsetmcSource, AdjustedSource] : [TsetmcSource],
            stopwatch.ElapsedMilliseconds,
            PriceAdjustmentBasisNames.NameOf(basis));
    }

    /// <summary>True when an adjustment's first affected day lies between the oldest and newest compared price days.</summary>
    internal static bool AdjustmentInside(IReadOnlyCollection<DateOnly> effectiveDates, IReadOnlyList<DateOnly> tradingDaysNewestFirst, (int Newest, int Oldest) span)
    {
        var newestDay = tradingDaysNewestFirst[Math.Min(span.Newest, tradingDaysNewestFirst.Count - 1)];
        var oldestDay = tradingDaysNewestFirst[Math.Min(span.Oldest, tradingDaysNewestFirst.Count - 1)];
        return effectiveDates.Any(date => date > oldestDay && date <= newestDay);
    }

    internal static DataToolError ToToolError(FilterExpressionError error, string argument) =>
        new($"{argument}_{error.Code}", error.Message, error.Position);

    private static void Count(Dictionary<string, int> counts, string reason) =>
        counts[reason] = counts.TryGetValue(reason, out var count) ? count + 1 : 1;

    internal static double? Round(double? value) => value is null ? null : Math.Round(value.Value, 4);
}

// ---------- get_market_day ----------

public sealed record MarketDayRequest(string? Date = null, string? Universe = null, IReadOnlyList<string>? Markets = null, int? Limit = null, int? Offset = null);

public sealed record MarketDayRow(
    string Symbol,
    string Name,
    long InsCode,
    string Kind,
    decimal Close,
    decimal Last,
    decimal YesterdayClose,
    decimal? Open,
    decimal? High,
    decimal? Low,
    double? ClosePct,
    double? LastPct,
    decimal Volume,
    decimal Value,
    decimal Trades);

public sealed record MarketDayResponse(
    DataToolError? Error,
    AsOfInfo? AsOf,
    string Universe,
    int TotalCount,
    IReadOnlyList<MarketDayRow> Rows,
    int Offset,
    int? NextOffset,
    MoneyUnits Units);

/// <summary>The <c>get_market_day</c> Data Tool: whole-market bars of one trading day, by traded value.</summary>
public sealed class GetMarketDayTool(IMarketDataReader reader, MarketAsOfResolver asOfResolver, DataToolsOptions options)
{
    public async Task<MarketDayResponse> ExecuteAsync(MarketDayRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!MarketUniversePolicy.TryParse(request.Universe, out var universe, out var universeError))
            return new MarketDayResponse(universeError, null, request.Universe ?? "shares", 0, [], 0, null, new MoneyUnits());
        var code = MarketUniversePolicy.CodeOf(universe);
        var (asOf, error) = await asOfResolver.ResolveAsync(request.Date, cancellationToken);
        if (asOf is null)
            return new MarketDayResponse(error, null, code, 0, [], 0, null, new MoneyUnits());

        var limit = Math.Clamp(request.Limit ?? 50, 1, options.MaxRows);
        var offset = Math.Max(0, request.Offset ?? 0);
        var instruments = (await reader.GetInstrumentsAsync(cancellationToken)).ToDictionary(instrument => instrument.Id);
        var bars = await reader.GetBarsAsync(asOf.TradingDate, asOf.TradingDate, null, cancellationToken);
        var rows = bars
            .Where(bar => instruments.TryGetValue(bar.InstrumentId, out var instrument) &&
                MarketUniversePolicy.Includes(universe, instrument, request.Markets))
            .Select(bar =>
            {
                var instrument = instruments[bar.InstrumentId];
                return new MarketDayRow(
                    instrument.Symbol, instrument.Name, instrument.InsCode, MarketUniversePolicy.KindOf(instrument),
                    bar.Close, bar.Last, bar.YesterdayClose, bar.Open, bar.High, bar.Low,
                    ScreenMarketTool.Round(Percent(bar.Close, bar.YesterdayClose)),
                    ScreenMarketTool.Round(Percent(bar.Last, bar.YesterdayClose)),
                    bar.Volume, bar.Value, bar.Trades);
            })
            .OrderByDescending(row => row.Value)
            .ThenBy(row => row.Symbol, StringComparer.Ordinal)
            .ToList();
        var page = rows.Skip(offset).Take(limit).ToList();
        return new MarketDayResponse(null, AsOfInfo.From(asOf), code, rows.Count, page, offset,
            offset + page.Count < rows.Count ? offset + page.Count : null, new MoneyUnits());
    }

    private static double? Percent(decimal price, decimal reference) =>
        price > 0 && reference > 0 ? (double)((price - reference) / reference * 100m) : null;
}

// ---------- search_symbols ----------

public sealed record SearchSymbolsRequest(string Query, int? Limit = null);

public sealed record SymbolMatch(string Symbol, string Name, long InsCode, string Isin, string Kind, string MarketCode, bool IsActive, string? LastBarDate);

public sealed record SearchSymbolsResponse(DataToolError? Error, IReadOnlyList<SymbolMatch> Matches);

/// <summary>The <c>search_symbols</c> Data Tool: exact symbol first, then prefix, then name contains.</summary>
public sealed class SearchSymbolsTool(IMarketDataReader reader)
{
    public const int MaxResults = 20;

    public async Task<SearchSymbolsResponse> ExecuteAsync(SearchSymbolsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var matches = await FindAsync(request.Query, Math.Clamp(request.Limit ?? 10, 1, MaxResults), cancellationToken);
        if (matches is null)
            return new SearchSymbolsResponse(new DataToolError("empty_query", "Give a symbol, a name or an InsCode."), []);
        var lastDates = await reader.GetLastBarDatesAsync(matches.Select(match => match.Id).ToList(), cancellationToken);
        return new SearchSymbolsResponse(null, matches.Select(instrument => new SymbolMatch(
            instrument.Symbol, instrument.Name, instrument.InsCode, instrument.Isin, MarketUniversePolicy.KindOf(instrument),
            instrument.MarketCode, instrument.IsActive,
            lastDates.TryGetValue(instrument.Id, out var last) ? last.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) : null)).ToList());
    }

    internal async Task<IReadOnlyList<MarketInstrument>?> FindAsync(string? query, int limit, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query))
            return null;
        var instruments = await reader.GetInstrumentsAsync(cancellationToken);
        var trimmed = FilterExpressionParser.NormalizeDigits(query.Trim());
        if (long.TryParse(trimmed, out var insCode))
            return instruments.Where(instrument => instrument.InsCode == insCode).Take(limit).ToList();

        var key = SymbolCatalogSnapshot.NormalizeIdentity(trimmed);
        if (key.Length == 0)
            return null;
        return instruments
            .Select(instrument => (instrument, rank: Rank(instrument, key)))
            .Where(item => item.rank < 4)
            .OrderBy(item => item.rank)
            .ThenByDescending(item => item.instrument.IsActive)
            .ThenBy(item => MarketUniversePolicy.KindOf(item.instrument) == "share" ? 0 : 1)
            .ThenBy(item => item.instrument.Symbol.Length)
            .ThenBy(item => item.instrument.InsCode)
            .Take(limit)
            .Select(item => item.instrument)
            .ToList();
    }

    private static int Rank(MarketInstrument instrument, string key)
    {
        var symbol = SymbolCatalogSnapshot.NormalizeIdentity(instrument.Symbol);
        if (symbol == key)
            return 0;
        if (symbol.StartsWith(key, StringComparison.Ordinal))
            return 1;
        var name = SymbolCatalogSnapshot.NormalizeIdentity(instrument.Name);
        if (name == key)
            return 0;
        if (name.Contains(key, StringComparison.Ordinal))
            return 2;
        return 4;
    }
}

// ---------- get_daily_bars ----------

public sealed record DailyBarsRequest(string Symbol, string? From = null, string? To = null, int? Last = null);

public sealed record DailyBarRow(
    string Date,
    string DateJalali,
    decimal Close,
    decimal Last,
    decimal YesterdayClose,
    decimal? Open,
    decimal? High,
    decimal? Low,
    double? ClosePct,
    decimal Volume,
    decimal Value,
    decimal Trades);

public sealed record AdjustmentRow(string EffectiveDate, string EffectiveDateJalali, decimal? Factor);

public sealed record DailyBarsResponse(
    DataToolError? Error,
    SymbolMatch? Instrument,
    string PriceBasis,
    IReadOnlyList<DailyBarRow> Bars,
    IReadOnlyList<AdjustmentRow> Adjustments,
    MoneyUnits Units,
    string Note);

/// <summary>The <c>get_daily_bars</c> Data Tool: raw stored bars of one instrument, with the adjustment events in range.</summary>
public sealed class GetDailyBarsTool(IMarketDataReader reader, SearchSymbolsTool search, TimeProvider timeProvider, DataToolsOptions options)
{
    public const string RawNote = "Prices are raw (not adjusted for capital increases or dividends); see adjustments. Adjusted bars come with Feature 199.";

    public async Task<DailyBarsResponse> ExecuteAsync(DailyBarsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var maxBars = options.MaxBars;
        var found = await search.FindAsync(request.Symbol, 5, cancellationToken);
        if (found is null || found.Count == 0)
            return Fail(new DataToolError("not_found", $"No instrument matches '{request.Symbol}'. Use search_symbols."));
        var exact = found.Where(instrument => SymbolCatalogSnapshot.NormalizeIdentity(instrument.Symbol) ==
            SymbolCatalogSnapshot.NormalizeIdentity(FilterExpressionParser.NormalizeDigits(request.Symbol.Trim())) ||
            instrument.InsCode.ToString(System.Globalization.CultureInfo.InvariantCulture) == request.Symbol.Trim()).ToList();
        var candidates = exact.Count > 0 ? exact : found;
        var active = candidates.Where(instrument => instrument.IsActive).ToList();
        if (active.Count > 1 || (active.Count == 0 && candidates.Count > 1))
            return Fail(new DataToolError("ambiguous_symbol",
                $"'{request.Symbol}' matches several instruments ({string.Join(", ", candidates.Select(c => $"{c.Symbol}/{c.InsCode}"))}). Pass the InsCode."));
        var instrument = active.Count == 1 ? active[0] : candidates[0];

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        DateOnly? from = null;
        var to = today;
        if (!string.IsNullOrWhiteSpace(request.To) && !MarketAsOfResolver.TryParseDate(request.To, out to))
            return Fail(new DataToolError("bad_date", $"'{request.To}' is not a date."));
        if (!string.IsNullOrWhiteSpace(request.From))
        {
            if (!MarketAsOfResolver.TryParseDate(request.From, out var parsedFrom))
                return Fail(new DataToolError("bad_date", $"'{request.From}' is not a date."));
            from = parsedFrom;
        }

        IReadOnlyList<DailyBar> bars;
        if (from is { } start)
        {
            if (start > to)
                return Fail(new DataToolError("bad_range", "from is after to."));
            bars = (await reader.GetBarsAsync(start, to, [instrument.Id], cancellationToken))
                .OrderByDescending(bar => bar.Date).Take(maxBars).ToList();
        }
        else
        {
            bars = await reader.GetLatestBarsAsync(instrument.Id, to, Math.Clamp(request.Last ?? 60, 1, maxBars), cancellationToken);
        }

        var ordered = bars.OrderBy(bar => bar.Date).ToList();
        IReadOnlyList<PriceAdjustmentMark> adjustments = ordered.Count == 0
            ? []
            : await reader.GetAdjustmentsAsync(ordered[0].Date, ordered[^1].Date, [instrument.Id], cancellationToken);
        var lastDates = await reader.GetLastBarDatesAsync([instrument.Id], cancellationToken);
        var match = new SymbolMatch(instrument.Symbol, instrument.Name, instrument.InsCode, instrument.Isin,
            MarketUniversePolicy.KindOf(instrument), instrument.MarketCode, instrument.IsActive,
            lastDates.TryGetValue(instrument.Id, out var lastDate) ? Format(lastDate) : null);
        return new DailyBarsResponse(
            null,
            match,
            "raw",
            ordered.Select(bar => new DailyBarRow(
                Format(bar.Date), MarketAsOfResolver.ToJalali(bar.Date), bar.Close, bar.Last, bar.YesterdayClose,
                bar.Open, bar.High, bar.Low,
                bar.Close > 0 && bar.YesterdayClose > 0 ? Math.Round((double)((bar.Close - bar.YesterdayClose) / bar.YesterdayClose * 100m), 4) : null,
                bar.Volume, bar.Value, bar.Trades)).ToList(),
            adjustments.OrderBy(mark => mark.EffectiveDate)
                .Select(mark => new AdjustmentRow(Format(mark.EffectiveDate), MarketAsOfResolver.ToJalali(mark.EffectiveDate), mark.Factor))
                .ToList(),
            new MoneyUnits(),
            RawNote);
    }

    private static string Format(DateOnly date) => date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static DailyBarsResponse Fail(DataToolError error) =>
        new(error, null, "raw", [], [], new MoneyUnits(), RawNote);
}
