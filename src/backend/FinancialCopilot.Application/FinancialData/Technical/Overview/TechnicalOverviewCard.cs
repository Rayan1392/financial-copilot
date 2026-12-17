using System.Globalization;
using FinancialCopilot.Application.FinancialData.Technical.Bars;
using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Domain.Financial.ValueObjects;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

namespace FinancialCopilot.Application.FinancialData.Technical.Overview;

/// <summary>
/// Feature 199 phase 1 D1: the technical overview card of one symbol, built only from stored rows (snapshots, crossings,
/// the newest adjusted bars). Daily and weekly timeframes (OQ-493); basis close (OQ-473). Field names are the wire
/// contract of the web card and the Telegram picture.
/// </summary>
public sealed record TechnicalOverviewCard(
    string Symbol,
    string Name,
    long InsCode,
    DateOnly TradingDate,
    string Basis,
    decimal? Close,
    decimal? ChangePercent,
    IReadOnlyList<TechnicalOverviewTimeframe> Timeframes,
    IReadOnlyList<TechnicalOverviewPivotSet> Pivots,
    IReadOnlyList<TechnicalOverviewCrossing> RecentCrossings,
    IReadOnlyList<TechnicalOverviewNote> Notes,
    bool Eligible,
    int HaltMarketDays,
    string AlgorithmVersion,
    string DataVersion,
    string Disclaimer,
    TechnicalOverviewLivePrice? LivePrice = null);

/// <summary>
/// D5 (owner 2026-12-15): the latest traded price from the live quote, shown beside the closed-day close. The gauges stay
/// on the closed day's snapshot (TradingView rule); this line only tells where the price is now.
/// </summary>
/// <param name="Live">True during or after today's session from the live quote; false for a previous-day fallback.</param>
public sealed record TechnicalOverviewLivePrice(decimal Price, decimal ChangePercent, DateOnly TradingDate, DateTimeOffset AsOf, bool Live);

/// <param name="Timeframe">"Daily" or "Weekly".</param>
/// <param name="TradingDate">The evaluated bar (the week's last trading day for weekly).</param>
public sealed record TechnicalOverviewTimeframe(
    string Timeframe,
    DateOnly TradingDate,
    TechnicalOverviewGauge Summary,
    TechnicalOverviewGauge Oscillators,
    TechnicalOverviewGauge MovingAverages,
    IReadOnlyList<TechnicalOverviewVote> Votes,
    IReadOnlyList<TechnicalOverviewIndicator> Indicators,
    double? DistanceToSma200Percent);

/// <param name="Label">StrongNegative … StrongPositive; null without a value.</param>
/// <param name="ShowNeedle">OQ-487 coverage rule met; without it the card shows no needle and keeps "n از m رای".</param>
public sealed record TechnicalOverviewGauge(
    double? Value, string? Label, bool ShowNeedle, int Present, int Applicable, int Negative, int Neutral, int Positive);

/// <param name="Signal">Buy, Neutral or Sell (TradingView wording), null without a value.</param>
/// <param name="State">Ok, Degraded, Converging, WarmUp, Unreliable or NotApplicable.</param>
public sealed record TechnicalOverviewVote(string Name, string Group, string? Signal, double? Value, string State);

/// <param name="Code">ATR_PERCENT, MFI, OBV_SLOPE20, BB_BANDWIDTH, RVOL, SUPERTREND.</param>
/// <param name="Direction">+1 / −1 for OBV slope and Supertrend; null otherwise.</param>
/// <param name="Since">First bar of the current Supertrend direction.</param>
public sealed record TechnicalOverviewIndicator(string Code, double? Value, string State, int? Direction = null, DateOnly? Since = null);

/// <param name="Period">Daily, Weekly or Monthly (Shamsi month).</param>
/// <param name="Levels">S3 … R3 in ascending order; DeMark has only S1, P, R1.</param>
public sealed record TechnicalOverviewPivotSet(string Kind, string Period, DateOnly BasedOnFrom, DateOnly BasedOnTo, IReadOnlyList<TechnicalOverviewLevel> Levels);

public sealed record TechnicalOverviewLevel(string Name, double Value);

/// <param name="SignalType">E.g. PRICE_X_SMA50, SMA50_X_SMA200.</param>
/// <param name="State">Confirmed, Pending or Failed (OQ-488).</param>
public sealed record TechnicalOverviewCrossing(
    string SignalType, string Timeframe, string Direction, DateOnly OccurredOn, DateOnly? ConfirmedOn, string State, double DistancePercent);

/// <param name="Code">index, ineligible, halt, low-coverage, degraded-votes, joined-history, stale.</param>
public sealed record TechnicalOverviewNote(string Code, string TextFa);

/// <summary>One instrument found for a symbol: the code whose snapshots are read.</summary>
/// <param name="IsIndex">A market index (change "index gauges"): no volume, no open, no live quote.</param>
public sealed record TechnicalInstrumentRef(long InsCode, string Symbol, string Name, bool IsIndex = false);

/// <summary>
/// Feature 199 change "index gauges": an index named in a question. A total index is known by its ISINs (in order of
/// preference); an industry index by the words the user typed, matched against the industry names of the index codes.
/// </summary>
/// <param name="Text">The canonical question text («شاخص کل», «شاخص خودرو»); it travels in the symbol slot.</param>
public sealed record TechnicalIndexName(string Text, string DisplayFa, IReadOnlyList<string> Isins, string? IndustryText)
{
    public static readonly TechnicalIndexName Total = new("شاخص کل", "شاخص کل", ["IRX6XTPI0006"], null);
    public static readonly TechnicalIndexName TotalEqualWeight = new("شاخص کل هم وزن", "شاخص کل (هم‌وزن)", ["IRX6XTPI0026"], null);
    public static readonly TechnicalIndexName Farabourse = new("شاخص فرابورس", "شاخص کل فرابورس", ["IRX6XOCI0006", "IRXZXOCI0006"], null);
    public static readonly TechnicalIndexName Price = new("شاخص قیمت", "شاخص قیمت", ["IRXYXTPI0006"], null);
    public static readonly TechnicalIndexName PriceEqualWeight = new("شاخص قیمت هم وزن", "شاخص قیمت (هم‌وزن)", ["IRXYXTPI0026"], null);

    public static TechnicalIndexName Industry(string words) => new("شاخص " + words, "شاخص " + words, [], words);
}

/// <summary>Port: the analysed instrument of a typed symbol (Persian or Arabic letters), preferring one with snapshots.</summary>
public interface ITechnicalInstrumentLookup
{
    Task<TechnicalInstrumentRef?> FindAsync(string symbol, CancellationToken cancellationToken);

    /// <summary>Feature 215 (chart): the instrument of a catalogue code, an index included; null when unknown.</summary>
    Task<TechnicalInstrumentRef?> FindByCodeAsync(long insCode, CancellationToken cancellationToken) =>
        Task.FromResult<TechnicalInstrumentRef?>(null);

    /// <summary>
    /// Change "index gauges": the index codes an index name matches; one for a total index or an exact industry name,
    /// several when the industry words match more than one index (the caller asks which), none when unknown.
    /// </summary>
    Task<IReadOnlyList<TechnicalInstrumentRef>> FindIndexAsync(TechnicalIndexName name, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TechnicalInstrumentRef>>([]);
}

public enum TechnicalOverviewStatus
{
    Ready,
    UnknownSymbol,
    NoSnapshot,
    /// <summary>Change "index gauges": the industry words match several indices; <see cref="TechnicalOverviewResult.Candidates"/>.</summary>
    AmbiguousIndex
}

public sealed record TechnicalOverviewResult(
    TechnicalOverviewStatus Status, TechnicalOverviewCard? Card, string Symbol, IReadOnlyList<string>? Candidates = null);

/// <summary>Change «symbol-card-enrich»: the daily gauges of one symbol for the symbol-only summary card.</summary>
public interface ITechnicalDailyGaugesReader
{
    Task<TechnicalOverviewTimeframe?> GetDailyAsync(string symbol, CancellationToken cancellationToken);
}

/// <summary>
/// Change «technical-context» (163/162): the closed-session overview card of one share or fund for the company analysis
/// data pack. Stored rows only and no live quote; null for an unknown symbol, an index or a symbol without a daily
/// snapshot.
/// </summary>
public interface ITechnicalOverviewCardReader
{
    Task<TechnicalOverviewCard?> GetClosedSessionCardAsync(string symbol, CancellationToken cancellationToken);
}

/// <summary>Feature 199 phase 1 D1 use case: reads stored rows only (user-story rule 4); never computes indicators.</summary>
public sealed class TechnicalOverviewQuery(
    ITechnicalInstrumentLookup instruments,
    ITechnicalSnapshotStore snapshots,
    IAdjustedBarStore bars,
    TimeProvider timeProvider,
    IMarketQuoteResolver? quotes = null) : ITechnicalDailyGaugesReader, ITechnicalOverviewCardReader
{
    /// <summary>Time limit of the live quote read; past it the card is shown without the live line.</summary>
    public static readonly TimeSpan LiveQuoteTimeout = TimeSpan.FromSeconds(2);

    public const string Disclaimer =
        "این خلاصه با قواعد ثابت از داده‌های گذشته محاسبه شده و فقط برای آگاهی است؛ توصیهٔ خرید یا فروش نیست.";

    /// <summary>Crossings shown on the card: those that occurred in the last this many calendar days.</summary>
    public const int RecentCrossingDays = 30;

    public async Task<TechnicalOverviewResult> GetAsync(string symbol, CancellationToken cancellationToken)
    {
        var instrument = await instruments.FindAsync(symbol, cancellationToken);
        if (instrument is null)
            return new(TechnicalOverviewStatus.UnknownSymbol, null, symbol);
        return await ForInstrumentAsync(instrument, cancellationToken);
    }

    /// <summary>
    /// Change «symbol-card-enrich»: only the daily timeframe of the newest snapshot (gauges and votes), for the symbol-only
    /// summary card. Same rows and parser as <see cref="GetAsync"/>, without bars, crossings or the live quote. Null for an
    /// unknown symbol, an index or a symbol without a daily snapshot.
    /// </summary>
    public async Task<TechnicalOverviewTimeframe?> GetDailyAsync(string symbol, CancellationToken cancellationToken)
    {
        var instrument = await instruments.FindAsync(symbol, cancellationToken);
        if (instrument is null || instrument.IsIndex)
            return null;
        var rows = await snapshots.ListCurrentAsync(instrument.InsCode, 10, cancellationToken);
        return Newest(rows, TechnicalTimeframe.Daily) is { } daily ? Timeframe(daily.Row, daily.Payload) : null;
    }

    /// <summary>Change «technical-context»: the card of <see cref="GetAsync"/> without the live quote; null for an index.</summary>
    public async Task<TechnicalOverviewCard?> GetClosedSessionCardAsync(string symbol, CancellationToken cancellationToken)
    {
        var instrument = await instruments.FindAsync(symbol, cancellationToken);
        if (instrument is null || instrument.IsIndex)
            return null;
        var rows = await snapshots.ListCurrentAsync(instrument.InsCode, 10, cancellationToken);
        if (Newest(rows, TechnicalTimeframe.Daily) is not { } daily)
            return null;
        var lastBars = await bars.ReadCurrentAsync(instrument.InsCode, 2, cancellationToken);
        var signals = await snapshots.ListSignalsAsync(instrument.InsCode, daily.Row.TradingDate.AddDays(-RecentCrossingDays), cancellationToken);
        return Build(instrument, daily, Newest(rows, TechnicalTimeframe.Weekly), lastBars, signals, HistoricalToday());
    }

    /// <summary>Change "index gauges": the card of a named index; several matches ask which, none is unknown.</summary>
    public async Task<TechnicalOverviewResult> GetIndexAsync(TechnicalIndexName name, CancellationToken cancellationToken)
    {
        var found = await instruments.FindIndexAsync(name, cancellationToken);
        return found.Count switch
        {
            0 => new(TechnicalOverviewStatus.UnknownSymbol, null, name.DisplayFa),
            1 => await ForInstrumentAsync(found[0], cancellationToken),
            _ => new(TechnicalOverviewStatus.AmbiguousIndex, null, name.DisplayFa, found.Select(item => item.Symbol).ToList())
        };
    }

    private async Task<TechnicalOverviewResult> ForInstrumentAsync(TechnicalInstrumentRef instrument, CancellationToken cancellationToken)
    {
        var rows = await snapshots.ListCurrentAsync(instrument.InsCode, 10, cancellationToken);
        if (Newest(rows, TechnicalTimeframe.Daily) is not { } daily)
            return new(TechnicalOverviewStatus.NoSnapshot, null, instrument.Symbol);
        var weekly = Newest(rows, TechnicalTimeframe.Weekly);

        var lastBars = await bars.ReadCurrentAsync(instrument.InsCode, 2, cancellationToken);
        var since = daily.Row.TradingDate.AddDays(-RecentCrossingDays);
        var signals = await snapshots.ListSignalsAsync(instrument.InsCode, since, cancellationToken);
        var card = Build(instrument, daily, weekly, lastBars, signals, HistoricalToday());
        // An index has no live quote in the quote resolver (it knows shares and funds).
        return instrument.IsIndex
            ? new(TechnicalOverviewStatus.Ready, card, instrument.Symbol)
            : new(TechnicalOverviewStatus.Ready, card with { LivePrice = await LiveAsync(card, cancellationToken) }, instrument.Symbol);
    }

    /// <summary>The live quote when it is newer than the card's day or differs from its close; null on any failure.</summary>
    private async Task<TechnicalOverviewLivePrice?> LiveAsync(TechnicalOverviewCard card, CancellationToken cancellationToken)
    {
        if (quotes is null)
            return null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(LiveQuoteTimeout);
            var result = await quotes.ResolveAsync([new SymbolCode(card.Symbol)], timeout.Token);
            return LivePriceFrom(result.Observations.FirstOrDefault(), card);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>Pure rule of the live line; public for tests.</summary>
    public static TechnicalOverviewLivePrice? LivePriceFrom(MarketQuoteObservation? quote, TechnicalOverviewCard card)
    {
        if (quote is null || quote.LatestPrice <= 0)
            return null;
        var tradingDate = quote.TradingDate != default ? quote.TradingDate : DateOnly.FromDateTime(quote.AsOf.UtcDateTime);
        if (tradingDate < card.TradingDate || (tradingDate == card.TradingDate && quote.LatestPrice == card.Close))
            return null;
        return new TechnicalOverviewLivePrice(quote.LatestPrice, Math.Round(quote.PriceChangePercentage, 2), tradingDate, quote.AsOf,
            quote.Source == MarketQuoteSource.LiveQuote);
    }

    private DateOnly HistoricalToday() => DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

    private static (StoredTechnicalSnapshotView Row, TechnicalSnapshotPayload Payload)? Newest(
        IReadOnlyList<StoredTechnicalSnapshotView> rows, TechnicalTimeframe timeframe) =>
        rows.Where(row => row.Timeframe == timeframe.ToString() && row.Basis == nameof(PriceBasis.Close))
            .OrderByDescending(row => row.TradingDate)
            .Select(row => (Row: row, Payload: TechnicalSnapshotPayload.TryParse(row.PayloadJson)))
            .Where(item => item.Payload is not null)
            .Select(item => ((StoredTechnicalSnapshotView, TechnicalSnapshotPayload)?)(item.Row, item.Payload!))
            .FirstOrDefault();

    /// <summary>Pure assembly of the card; public for tests.</summary>
    public static TechnicalOverviewCard Build(
        TechnicalInstrumentRef instrument,
        (StoredTechnicalSnapshotView Row, TechnicalSnapshotPayload Payload) daily,
        (StoredTechnicalSnapshotView Row, TechnicalSnapshotPayload Payload)? weekly,
        IReadOnlyList<AdjustedDailyBarView> lastBars,
        IReadOnlyList<TechnicalSignal> signals,
        DateOnly today)
    {
        var timeframes = new List<TechnicalOverviewTimeframe> { Timeframe(daily.Row, daily.Payload) };
        if (weekly is { } week)
            timeframes.Add(Timeframe(week.Row, week.Payload));

        var last = lastBars.Count > 0 ? lastBars[^1] : null;
        var previous = lastBars.Count > 1 ? lastBars[^2] : null;
        decimal? change = last is not null && previous is { Close: > 0 } && last.TradingDate == daily.Row.TradingDate
            ? Math.Round((last.Close / previous.Close - 1) * 100, 2)
            : null;

        return new TechnicalOverviewCard(
            instrument.Symbol,
            instrument.Name,
            instrument.InsCode,
            daily.Row.TradingDate,
            daily.Row.Basis,
            last?.TradingDate == daily.Row.TradingDate ? last.Close : null,
            change,
            timeframes,
            daily.Payload.Pivots
                // OQ-493 monthly pivots; daily and weekly added as card tabs (owner 2026-12-15). Monthly first (the default tab).
                .Where(pivot => pivot.Kind == PivotKind.Classic)
                .OrderByDescending(pivot => pivot.Period)
                .Select(PivotSet)
                .ToList(),
            signals
                .OrderByDescending(signal => signal.OccurredOn)
                .ThenBy(signal => signal.Timeframe)
                .Take(8)
                .Select(signal => new TechnicalOverviewCrossing(
                    signal.SignalType, signal.Timeframe.ToString(), signal.Direction.ToString(), signal.OccurredOn, signal.ConfirmedOn,
                    signal.Failed ? "Failed" : signal.ConfirmedOn is null ? "Pending" : "Confirmed", Math.Round(signal.DistancePercent, 2)))
                .ToList(),
            Notes(instrument, daily, timeframes, today),
            daily.Row.Eligible,
            daily.Row.HaltMarketDays,
            daily.Row.AlgorithmVersion,
            daily.Row.DataVersion,
            Disclaimer);
    }

    private static TechnicalOverviewTimeframe Timeframe(StoredTechnicalSnapshotView row, TechnicalSnapshotPayload payload)
    {
        var rating = payload.Rating;
        var indicators = payload.Indicators;
        return new TechnicalOverviewTimeframe(
            row.Timeframe,
            row.TradingDate,
            Gauge(rating.Summary),
            Gauge(rating.Oscillators),
            Gauge(rating.MovingAverages),
            rating.Votes.Select(vote => new TechnicalOverviewVote(
                vote.Name, vote.Group.ToString(), vote.Signal?.ToString(), Round(vote.Value), vote.State.ToString())).ToList(),
            [
                Indicator("ATR_PERCENT", indicators.AtrPercent),
                Indicator("MFI", indicators.Mfi),
                Indicator("OBV_SLOPE20", indicators.ObvSlope20) with { Direction = Sign(indicators.ObvSlope20) },
                Indicator("BB_BANDWIDTH", indicators.BollingerBandwidthPercent),
                Indicator("RVOL", indicators.Rvol),
                Indicator("SUPERTREND", indicators.Supertrend) with
                {
                    Direction = Sign(indicators.SupertrendDirection),
                    Since = indicators.SupertrendSince
                }
            ],
            payload.MaDistancePercent.TryGetValue("SMA200", out var distance) ? Round(distance) : null);
    }

    private static TechnicalOverviewGauge Gauge(GroupRating group) => new(
        Round(group.Value), group.Label?.ToString(), group.ShowNeedle, group.Present, group.Applicable,
        group.NegativeVotes, group.NeutralVotes, group.PositiveVotes);

    private static TechnicalOverviewIndicator Indicator(string code, IndicatorValue value) =>
        new(code, value.HasValue ? Round(value.Value) : null, value.State.ToString());

    private static int? Sign(IndicatorValue value) => value.HasValue && value.Value is { } number && number != 0 ? Math.Sign(number) : null;

    private static TechnicalOverviewPivotSet PivotSet(PivotLevels levels)
    {
        var list = new List<TechnicalOverviewLevel>();
        void Add(string name, double? value)
        {
            if (value is { } number && double.IsFinite(number))
                list.Add(new TechnicalOverviewLevel(name, Math.Round(number, 2)));
        }

        Add("S3", levels.S3);
        Add("S2", levels.S2);
        Add("S1", levels.S1);
        Add("P", levels.Pivot);
        Add("R1", levels.R1);
        Add("R2", levels.R2);
        Add("R3", levels.R3);
        return new TechnicalOverviewPivotSet(levels.Kind.ToString(), levels.Period.ToString(), levels.BasedOnFrom, levels.BasedOnTo, list);
    }

    public const string IndexNoteFa =
        "این یک شاخص است: شاخص حجم معاملات و قیمت باز شدن ندارد، پس نشانگرهای حجمی (MFI، OBV و حجم نسبی) برای آن محاسبه نمی‌شوند و در رأی‌ها نیستند.";

    private static IReadOnlyList<TechnicalOverviewNote> Notes(
        TechnicalInstrumentRef instrument,
        (StoredTechnicalSnapshotView Row, TechnicalSnapshotPayload Payload) daily,
        IReadOnlyList<TechnicalOverviewTimeframe> timeframes,
        DateOnly today)
    {
        var notes = new List<TechnicalOverviewNote>();
        var row = daily.Row;
        if (instrument.IsIndex)
            notes.Add(new("index", IndexNoteFa));
        if (!row.Eligible)
            notes.Add(new("ineligible",
                "این نماد در روزهای اخیر کم معامله شده است؛ نتیجه برای آگاهی نشان داده می‌شود و در فیلترها نمی‌آید."));
        if (row.HaltMarketDays >= 5)
            notes.Add(new("halt", (
                $"توقف {Fa(row.HaltMarketDays)} روزه در دورهٔ اخیر؛ میانگین‌های بلندمدت هنوز روزهای پیش از توقف را در بر دارند.")));
        if (timeframes.Any(frame => !frame.Summary.ShowNeedle))
            notes.Add(new("low-coverage",
                "برای بخشی از گیج‌ها رأی کافی نیست (سابقهٔ کوتاه یا دادهٔ ناقص)؛ آن گیج بدون عقربه و با تعداد رأی‌ها نشان داده شده است."));
        var degraded = daily.Payload.Rating.Votes.Count(vote => vote.State is VoteState.Degraded or VoteState.Unreliable);
        if (degraded > 0)
            notes.Add(new("degraded-votes", $"{Fa(degraded)} رأی روزانه روی دادهٔ ناقص محاسبه شده یا کنار گذاشته شده است."));
        foreach (var join in daily.Payload.Joined)
            notes.Add(new("joined-history",
                $"سابقهٔ کد قبلی این نماد ({Fa(join.Bars)} روز معاملاتی تا {TechnicalFa.Date(join.To)}) پیوست شده است."));
        if (today.DayNumber - row.TradingDate.DayNumber > 7)
            notes.Add(new("stale", $"آخرین روز محاسبه‌شده {TechnicalFa.Date(row.TradingDate)} است."));
        return notes;
    }

    private static double? Round(double? value) =>
        value is { } number && double.IsFinite(number) ? Math.Round(number, 4) : null;

    private static string Fa(int value) => TechnicalFa.Integer(value);
}
