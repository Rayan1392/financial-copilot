using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Application.FinancialData.Technical.Overview;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Domain.Financial.ValueObjects;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

namespace FinancialCopilot.Application.FinancialData.Technical.Chart;

/// <summary>Feature 215: which prices the chart draws. Adjusted is the technical card's basis (F199 adjusted bars).</summary>
public enum ChartPriceBasis
{
    Adjusted,
    Raw
}

/// <summary>Feature 215 switch <c>TechnicalChart:Audience</c>: off, data admins only (first day), or every signed-in user.</summary>
public enum ChartAudience
{
    Off,
    Admins,
    All
}

/// <param name="MaxBars">Largest page a caller may ask for.</param>
/// <param name="CacheMinutes">How long one instrument's loaded series is reused across requests.</param>
public sealed record ChartSettings(
    ChartAudience Audience = ChartAudience.Off,
    int DefaultDailyBars = 500,
    int DefaultWeeklyBars = 260,
    int DefaultMonthlyBars = 120,
    int MaxBars = 1500,
    int CacheMinutes = 5)
{
    public bool IsValid =>
        DefaultDailyBars is > 0 && DefaultWeeklyBars > 0 && DefaultMonthlyBars > 0 && MaxBars >= DefaultDailyBars &&
        MaxBars >= DefaultWeeklyBars && MaxBars >= DefaultMonthlyBars && MaxBars <= 5000 && CacheMinutes is >= 0 and <= 60;

    public int DefaultLimit(TechnicalTimeframe timeframe) => timeframe switch
    {
        TechnicalTimeframe.Weekly => DefaultWeeklyBars,
        TechnicalTimeframe.Monthly => DefaultMonthlyBars,
        _ => DefaultDailyBars
    };
}

/// <param name="Before">Only bars strictly before this date (older page); null = up to the newest bar.</param>
public sealed record ChartBarsRequest(
    string? Symbol,
    long? InsCode,
    TechnicalTimeframe Timeframe,
    ChartPriceBasis Basis,
    DateOnly? Before,
    int? Limit,
    PriceBasis PriceSource = PriceBasis.Close);

public sealed record ChartInstrument(long InsCode, string Symbol, string Name, bool IsIndex)
{
    // Keep the numeric field for existing clients. JS cannot round-trip every Int64.
    public string InsCodeKey => InsCode.ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// One bar of the chart. Prices are on the requested basis; <see cref="Volume"/> is null for an index. Flags are the
/// fact and defect names of the stored daily bar (united over a week or month), for markers on the chart.
/// </summary>
public sealed record ChartBar(
    DateOnly Date,
    string ShamsiDate,
    double Open,
    double High,
    double Low,
    double Close,
    double? Volume,
    IReadOnlyList<string> Flags,
    IReadOnlyList<string>? FallbackDates = null,
    bool CloseFallback = false);

/// <summary>
/// Today's price from the live quote. It has no open/high/low, so it is drawn as a price line, not as a candle
/// (Gate B deviation from FR-3, recorded in tasks.md).
/// </summary>
public sealed record ChartLivePrice(decimal Price, decimal ChangePercent, DateOnly TradingDate, DateTimeOffset AsOf, bool Live);

public sealed record ChartBarsPage(
    ChartInstrument Instrument,
    TechnicalTimeframe Timeframe,
    ChartPriceBasis Basis,
    IReadOnlyList<ChartBar> Bars,
    bool HasMore,
    DateOnly NewestDate,
    string Version,
    ChartLivePrice? Live,
    PriceBasis PriceSource = PriceBasis.Close,
    bool LastUnavailable = false);

public enum ChartBarsStatus
{
    Ready,
    UnknownSymbol,
    NoBars,
    InvalidRequest
}

public sealed record ChartBarsResult(ChartBarsStatus Status, ChartBarsPage? Page, string? Error = null);

/// <summary>Reuses one instrument's loaded engine input for a short time (bounded); implemented in Infrastructure.</summary>
public interface IChartSeriesCache
{
    Task<TechnicalInput?> GetOrLoadAsync(long insCode, Func<CancellationToken, Task<TechnicalInput?>> load, CancellationToken cancellationToken);
}

/// <summary>
/// Feature 215 phase C1 task 2.2: the chart's bars. Reads the same joined adjusted series as the technical engine
/// (<see cref="TechnicalInputReader"/>), groups weeks and months with the same rules, and pages backwards. Never computes
/// indicators: the browser does, held to the engine's golden file.
/// </summary>
public sealed class ChartBarsQuery(
    ITechnicalInstrumentLookup instruments,
    TechnicalInputReader inputs,
    IChartSeriesCache cache,
    ChartSettings settings,
    IMarketQuoteResolver? quotes = null)
{
    public static readonly TimeSpan LiveQuoteTimeout = TimeSpan.FromSeconds(2);

    public async Task<ChartBarsResult> GetAsync(ChartBarsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Limit is { } asked && (asked < 1 || asked > settings.MaxBars))
            return new(ChartBarsStatus.InvalidRequest, null, $"limit must be between 1 and {settings.MaxBars}");
        if (request.InsCode is null && string.IsNullOrWhiteSpace(request.Symbol))
            return new(ChartBarsStatus.InvalidRequest, null, "symbol or insCode is required");

        var instrument = request.InsCode is { } code
            ? await instruments.FindByCodeAsync(code, cancellationToken)
            : await instruments.FindAsync(request.Symbol!, cancellationToken);
        if (instrument is null)
            return new(ChartBarsStatus.UnknownSymbol, null);

        var input = await cache.GetOrLoadAsync(instrument.InsCode, token => inputs.ReadAsync(instrument.InsCode, token), cancellationToken);
        if (input is null || input.Bars.Count == 0)
            return new(ChartBarsStatus.NoBars, null);

        var page = Page(instrument, input, request, settings.DefaultLimit(request.Timeframe));
        if (page.Bars.Count == 0 && request.Before is null)
            return new(ChartBarsStatus.NoBars, null);
        if (request.Before is null && !instrument.IsIndex)
            page = page with { Live = await LiveAsync(instrument, page.NewestDate, input.Bars[^1].Raw.Close, cancellationToken) };
        return new(ChartBarsStatus.Ready, page);
    }

    /// <summary>Pure paging and grouping; public for tests.</summary>
    public static ChartBarsPage Page(TechnicalInstrumentRef instrument, TechnicalInput input, ChartBarsRequest request, int defaultLimit)
    {
        var daily = Series(input.Bars, request.Basis, !instrument.IsIndex, request.PriceSource);
        var series = request.Timeframe switch
        {
            TechnicalTimeframe.Weekly => daily.ToWeekly(),
            TechnicalTimeframe.Monthly => daily.ToMonthly(),
            _ => daily
        };

        var end = series.Count;
        if (request.Before is { } before)
        {
            end = 0;
            while (end < series.Count && series.Dates[end] < before)
                end++;
        }

        var limit = request.Limit ?? defaultLimit;
        var start = Math.Max(0, end - limit);
        var bars = new List<ChartBar>(end - start);
        // Period flags are unions. Keep the actual missing sessions separate from the final close.
        var cursor = 0;
        var missing = 0;
        for (var index = 0; index < end; index++)
        {
            List<string>? gaps = null;
            var fallback = false;
            if (request.PriceSource == PriceBasis.Last)
            {
                while (cursor < daily.Count && daily.Dates[cursor] <= series.Dates[index])
                {
                    var item = input.Bars[cursor];
                    fallback = (request.Basis == ChartPriceBasis.Raw ? item.Raw.Last : item.Last) is not > 0;
                    if (fallback)
                    {
                        missing++;
                        if (index >= start) (gaps ??= []).Add(ShamsiDate(daily.Dates[cursor]));
                    }
                    cursor++;
                }
            }
            if (index >= start)
                bars.Add(Bar(series, index, !instrument.IsIndex) with { FallbackDates = gaps, CloseFallback = fallback });
        }

        var reference = new ChartInstrument(instrument.InsCode, instrument.Symbol, instrument.Name, instrument.IsIndex);
        return new ChartBarsPage(reference, request.Timeframe, request.Basis, bars, start > 0, series.Dates[^1],
            Version(input, request.Basis, request.PriceSource), null, request.PriceSource,
            end == series.Count && missing == daily.Count);
    }

    /// <summary>The daily series on the chart's basis. Raw keeps the exchange's prices (no factor, no history rescale).</summary>
    public static TechnicalSeries Series(IReadOnlyList<AdjustedDailyBar> bars, ChartPriceBasis basis, bool hasVolume, PriceBasis source = PriceBasis.Close)
    {
        if (basis == ChartPriceBasis.Adjusted)
            return TechnicalSeries.Daily(bars, source, hasVolume);
        var raw = bars.Select(bar => bar with
        {
            Factor = 1m,
            Open = bar.Raw.Open,
            High = bar.Raw.High,
            Low = bar.Raw.Low,
            Close = bar.Raw.Close,
            Last = bar.Raw.Last,
            VolumeFactor = 1m,
            Volume = bar.Raw.Volume
        }).ToList();
        return TechnicalSeries.Daily(raw, source, hasVolume);
    }

    /// <summary>
    /// Changes when the stored series changes (new day, new adjustment generation, history join), so the browser's
    /// cached pages are dropped. Not a security token.
    /// </summary>
    public static string Version(TechnicalInput input, ChartPriceBasis basis, PriceBasis source = PriceBasis.Close)
    {
        var first = input.Bars[0];
        var last = input.Bars[^1];
        var text = string.Create(CultureInfo.InvariantCulture,
            $"{input.InsCode}|{basis}|{TechnicalSnapshotBuilder.DataVersion(input)}|{input.Bars.Count}|{first.TradingDate:yyyyMMdd}|{first.Factor}|{last.TradingDate:yyyyMMdd}|{last.Close}|{string.Join(',', input.Joined.Select(join => join.OldInsCode))}");
        if (source == PriceBasis.Last)
        {
            var revision = new StringBuilder(text).Append("|Last");
            foreach (var bar in input.Bars)
            {
                var value = basis == ChartPriceBasis.Raw ? bar.Raw.Last : bar.Last;
                revision.Append('|').Append(value?.ToString(CultureInfo.InvariantCulture) ?? "-");
            }
            text = revision.ToString();
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16].ToLowerInvariant();
    }

    private static readonly PersianCalendar Shamsi = new();

    public static string ShamsiDate(DateOnly date)
    {
        var day = date.ToDateTime(TimeOnly.MinValue);
        return string.Create(CultureInfo.InvariantCulture, $"{Shamsi.GetYear(day):0000}/{Shamsi.GetMonth(day):00}/{Shamsi.GetDayOfMonth(day):00}");
    }

    private static ChartBar Bar(TechnicalSeries series, int index, bool hasVolume) => new(
        series.Dates[index],
        ShamsiDate(series.Dates[index]),
        Round(series.Open[index]),
        Round(series.High[index]),
        Round(series.Low[index]),
        Round(series.Close[index]),
        hasVolume ? Math.Round(series.Volume[index]) : null,
        Flags(series.Facts[index], series.Defects[index]));

    private static double Round(double value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);

    private static IReadOnlyList<string> Flags(BarFactFlags facts, BarDefectFlags defects)
    {
        if (facts == BarFactFlags.None && defects == BarDefectFlags.None)
            return [];
        var names = new List<string>();
        foreach (var fact in Enum.GetValues<BarFactFlags>())
            if (fact != BarFactFlags.None && facts.HasFlag(fact))
                names.Add(fact.ToString());
        foreach (var defect in Enum.GetValues<BarDefectFlags>())
            if (defect != BarDefectFlags.None && defects.HasFlag(defect))
                names.Add(defect.ToString());
        return names;
    }

    /// <summary>The live quote when it is for a day after the newest bar, or differs from its close; null on any failure.</summary>
    private async Task<ChartLivePrice?> LiveAsync(TechnicalInstrumentRef instrument, DateOnly newest, decimal newestRawClose, CancellationToken cancellationToken)
    {
        if (quotes is null)
            return null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(LiveQuoteTimeout);
            var result = await quotes.ResolveAsync([new SymbolCode(instrument.Symbol)], timeout.Token);
            return LiveFrom(result.Observations.FirstOrDefault(), newest, newestRawClose);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>Pure rule of the live line (same as the technical card's); public for tests.</summary>
    public static ChartLivePrice? LiveFrom(MarketQuoteObservation? quote, DateOnly newest, decimal newestRawClose)
    {
        if (quote is null || quote.LatestPrice <= 0)
            return null;
        var tradingDate = quote.TradingDate != default ? quote.TradingDate : DateOnly.FromDateTime(quote.AsOf.UtcDateTime);
        if (tradingDate < newest || (tradingDate == newest && quote.LatestPrice == newestRawClose))
            return null;
        return new ChartLivePrice(quote.LatestPrice, Math.Round(quote.PriceChangePercentage, 2), tradingDate, quote.AsOf,
            quote.Source == MarketQuoteSource.LiveQuote);
    }
}
