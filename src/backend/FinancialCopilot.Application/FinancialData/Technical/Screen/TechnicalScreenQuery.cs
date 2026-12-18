using FinancialCopilot.Application.AI.Orchestration.Timing;
using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Application.FinancialData.Technical.Overview;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

namespace FinancialCopilot.Application.FinancialData.Technical.Screen;

/// <summary>One stored snapshot of an instrument as the screen reads it.</summary>
public sealed record TechnicalScreenSnapshot(
    long InsCode,
    DateOnly TradingDate,
    TechnicalTimeframe Timeframe,
    bool Eligible,
    int HaltMarketDays,
    TechnicalSnapshotPayload Payload)
{
    public double? Distance(string average) =>
        Payload.MaDistancePercent.TryGetValue(average, out var value) && value is { } number && double.IsFinite(number) ? number : null;
}

/// <summary>The market dates of each timeframe the screen reads, newest first (index = age in bars).</summary>
public sealed class TechnicalScreenCalendar(IReadOnlyDictionary<TechnicalTimeframe, IReadOnlyList<DateOnly>> dates)
{
    public IReadOnlyList<DateOnly> Dates(TechnicalTimeframe timeframe) =>
        dates.TryGetValue(timeframe, out var list) ? list : [];

    public DateOnly? Newest(TechnicalTimeframe timeframe) => Dates(timeframe) is { Count: > 0 } list ? list[0] : null;
}

/// <summary>Everything stored about one instrument that a screen reads.</summary>
public sealed class TechnicalScreenInstrument(
    long insCode,
    IReadOnlyList<TechnicalScreenSnapshot> snapshots,
    IReadOnlyList<TechnicalSignal> signals,
    TechnicalScreenCalendar calendar, IReadOnlyList<ScreenZone>? zones = null)
{
    public IReadOnlyList<ScreenZone> Zones { get; } = zones ?? [];
    public long InsCode { get; } = insCode;

    public IReadOnlyList<TechnicalSignal> Signals { get; } = signals;

    /// <summary>The snapshot on the timeframe's screen date; an instrument not snapshotted that day has none.</summary>
    public TechnicalScreenSnapshot? Latest(TechnicalTimeframe timeframe) =>
        calendar.Newest(timeframe) is { } date ? At(timeframe, date) : null;

    public TechnicalScreenSnapshot? At(TechnicalTimeframe timeframe, DateOnly date) =>
        snapshots.FirstOrDefault(snapshot => snapshot.Timeframe == timeframe && snapshot.TradingDate == date);
}

/// <summary>Port: bulk reads of the current (not superseded) close-basis rows for a whole-market screen.</summary>
public interface ITechnicalScreenReader
{
    Task<ILookup<long, ScreenZone>> ZonesAsync(DateOnly date, CancellationToken token) =>
        throw new NotSupportedException();

    /// <summary>The newest <paramref name="take"/> dates that have snapshots of the timeframe, newest first.</summary>
    Task<IReadOnlyList<DateOnly>> ListDatesAsync(TechnicalTimeframe timeframe, int take, CancellationToken cancellationToken);

    /// <summary>Snapshots of the timeframe on the given dates (all instruments; eligibility is decided by the caller).</summary>
    Task<IReadOnlyList<TechnicalScreenSnapshot>> ListSnapshotsAsync(
        TechnicalTimeframe timeframe, IReadOnlyCollection<DateOnly> dates, CancellationToken cancellationToken);

    /// <summary>Current crossings of the given types that occurred on or after <paramref name="since"/>.</summary>
    Task<IReadOnlyList<TechnicalSignal>> ListSignalsAsync(
        IReadOnlyCollection<string> signalTypes, DateOnly since, CancellationToken cancellationToken);

    /// <summary>Symbol and name of each code (Persian letters).</summary>
    Task<IReadOnlyDictionary<long, TechnicalInstrumentRef>> NamesAsync(IReadOnlyCollection<long> insCodes, CancellationToken cancellationToken);

    /// <summary>
    /// Change "index gauges": the newest current daily snapshot of the total index (TEDPIX). Index snapshots never appear
    /// in <see cref="ListSnapshotsAsync"/> or <see cref="ListSignalsAsync"/> (no index in a screen, radar count or scanner).
    /// </summary>
    Task<TechnicalScreenSnapshot?> TotalIndexSnapshotAsync(CancellationToken cancellationToken) =>
        Task.FromResult<TechnicalScreenSnapshot?>(null);
}

/// <param name="Symbols">Optional scope (e.g. «واچ‌لیست من», 033): only these symbols; Persian or Arabic letters.</param>
/// <param name="Take">Rows returned (1..100); <see cref="TechnicalScreenResult.Total"/> counts all matches.</param>
/// <param name="SymbolNotes">
/// Optional first explanation line per symbol (Persian letters), e.g. «P/E ۶٫۲» from a valuation filter. With a scope
/// and no condition, the list is the scope's eligible symbols (a P/E-only list, owner 2026-12-15).
/// </param>
/// <param name="SymbolOrder">
/// Optional sort key per symbol (Persian letters), smallest first, applied before the declared tie-breakers; e.g. P/E for
/// «سهم‌های با P/E زیر ۸» (owner 2026-12-16). Symbols without a key come last.
/// </param>
public sealed record TechnicalScreenRequest(
    IReadOnlyList<TechnicalScreenCondition> Conditions,
    IReadOnlyCollection<string>? Symbols = null,
    int Take = 30,
    int Skip = 0,
    IReadOnlyDictionary<string, string>? SymbolNotes = null,
    IReadOnlyDictionary<string, decimal>? SymbolOrder = null);

public enum TechnicalScreenStatus
{
    Ready,
    Invalid,
    NoSnapshots
}

/// <param name="Explanations">One line per condition, in the request's order (explain-why).</param>
public sealed record TechnicalScreenRow(
    string Symbol,
    string Name,
    long InsCode,
    DateOnly TradingDate,
    string? SummaryLabel,
    double? Summary,
    IReadOnlyList<string> Explanations);

/// <summary>One instrument that met every condition, with its daily snapshot on the screen date (null if none).</summary>
public sealed record TechnicalScreenInstrumentMatch(
    long InsCode,
    IReadOnlyList<TechnicalScreenMatch> Matches,
    bool Eligible,
    TechnicalScreenSnapshot? Daily);

/// <param name="AsOf">The daily screen date; null when no daily snapshots exist.</param>
/// <param name="LowestRsi">
/// BUG-167: with an RSI-below condition, the eligible instrument with the lowest RSI on that condition's timeframe and date
/// (met or not), so an empty oversold list can say how close the market came.
/// </param>
public sealed record TechnicalScreenMatches(
    DateOnly? AsOf,
    IReadOnlyList<TechnicalScreenInstrumentMatch> Matches,
    TechnicalScreenLowestRsi? LowestRsi = null);

/// <summary>The lowest RSI 14 of the screen date among eligible instruments (BUG-167).</summary>
public sealed record TechnicalScreenLowestRsi(long InsCode, TechnicalTimeframe Timeframe, double Value);

/// <param name="AsOf">The daily screen date (newest market date with snapshots).</param>
/// <param name="Conditions">Persian title of each condition, in the request's order.</param>
/// <param name="Ineligible">Instruments that met every condition but are left out by B11 (low trading, halt).</param>
/// <param name="EmptyHint">
/// BUG-167: one Persian line for an empty market-wide list with an RSI-below condition, naming the lowest RSI of the day
/// («پایین‌ترین RSI روزانه در این روز: ولکار با ۴۲٫۳»), so 0 does not look like a fault.
/// </param>
public sealed record TechnicalScreenResult(
    TechnicalScreenStatus Status,
    string? Error,
    DateOnly? AsOf,
    IReadOnlyList<string> Conditions,
    IReadOnlyList<TechnicalScreenRow> Rows,
    int Total,
    int Ineligible,
    string Disclaimer,
    string? EmptyHint = null);

/// <summary>
/// Feature 199 phase 1 (slice F, own engine; scanner contract later): screens the eligible universe on stored daily and
/// weekly snapshots and crossings. Every condition must hold (AND); a condition on daily and the same on weekly is the
/// simple multi-timeframe scope. Ineligible rows never enter the result (user-story rule 6). Deterministic order
/// (rule 5): youngest event first, then the summary rating, then the symbol.
/// </summary>
public sealed class TechnicalScreenQuery(
    ITechnicalScreenReader reader,
    // Change «first-answer-speed»: the admin log shows how long the market-wide reads took.
    TurnStageTimer? stageTimer = null)
{
    public const int MaxConditions = 4;
    public const int MaxTake = 100;

    public const string Disclaimer =
        "این فهرست با قواعد ثابت از داده‌های پایان روز ساخته شده و فقط برای آگاهی است؛ توصیهٔ خرید یا فروش نیست.";

    public static string? Validate(TechnicalScreenRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Conditions.Count == 0 && request.Symbols is not { Count: > 0 })
            return "At least one condition (or a symbol scope) is required.";
        if (request.Conditions.Count > MaxConditions)
            return $"At most {MaxConditions} conditions.";
        return request.Conditions.Select(condition => condition.Validate()).FirstOrDefault(error => error is not null);
    }

    public async Task<TechnicalScreenResult> ExecuteAsync(TechnicalScreenRequest request, CancellationToken cancellationToken)
    {
        var titles = request.Conditions.Select(TechnicalScreenTitles.Title).ToList();
        if (Validate(request) is { } error)
            return new(TechnicalScreenStatus.Invalid, error, null, titles, [], 0, 0, Disclaimer);

        TechnicalScreenMatches found;
        using (stageTimer?.Measure(TurnStages.ScreenMatch))
            found = await MatchAsync(request.Conditions, cancellationToken);
        if (found.AsOf is not { } asOf)
            return new(TechnicalScreenStatus.NoSnapshots, null, null, titles, [], 0, 0, Disclaimer);
        var matched = found.Matches;

        IReadOnlyDictionary<long, TechnicalInstrumentRef> names;
        using (stageTimer?.Measure(TurnStages.NamesRead))
            names = await reader.NamesAsync(matched.Select(item => item.InsCode).ToList(), cancellationToken);
        var scope = request.Symbols is { Count: > 0 } symbols
            ? symbols.Select(TechnicalScreenTitles.PersianLetters).ToHashSet(StringComparer.Ordinal)
            : null;

        var inScope = matched
            .Where(item => names.TryGetValue(item.InsCode, out var name) && (scope is null || scope.Contains(TechnicalScreenTitles.PersianLetters(name.Symbol))))
            .ToList();
        var ineligible = inScope.Count(item => !item.Eligible);
        var rows = inScope
            .Where(item => item.Eligible)
            .Select(item =>
            {
                var daily = item.Daily!;
                var name = names[item.InsCode];
                var summary = daily.Payload.Rating.Summary;
                return new
                {
                    Row = new TechnicalScreenRow(
                        name.Symbol, name.Name, item.InsCode, daily.TradingDate,
                        summary.ShowNeedle ? summary.Label?.ToString() : null,
                        summary.ShowNeedle && summary.Value is { } value ? Math.Round(value, 2) : null,
                        Explanations(request, name.Symbol, item.Matches)),
                    Age = item.Matches.Select(match => match.AgeMarketDays).Where(age => age is not null).DefaultIfEmpty(null).Min()
                };
            })
            // The caller's own order first (a valuation list by its ratio), then the declared tie-breakers (FR-5):
            // youngest event, then the summary gauge, then the symbol.
            .OrderBy(item => OrderKey(request, item.Row.Symbol))
            .ThenBy(item => item.Age ?? int.MaxValue)
            .ThenByDescending(item => item.Row.Summary ?? double.MinValue)
            .ThenBy(item => item.Row.Symbol, StringComparer.Ordinal)
            .ThenBy(item => item.Row.InsCode)
            .Select(item => item.Row)
            .ToList();

        string? emptyHint = null;
        if (rows.Count == 0 && scope is null && found.LowestRsi is { } lowest)
        {
            var lowestNames = await reader.NamesAsync([lowest.InsCode], cancellationToken);
            if (lowestNames.TryGetValue(lowest.InsCode, out var lowestName))
                emptyHint = $"پایین‌ترین RSI {TechnicalFa.Timeframe(lowest.Timeframe.ToString())} در این روز: {lowestName.Symbol} با " +
                            TechnicalFa.Number((decimal)Math.Round(lowest.Value, 1), 1);
        }

        return new TechnicalScreenResult(
            TechnicalScreenStatus.Ready, null, asOf, titles, rows.Skip(Math.Max(0, request.Skip)).Take(Math.Clamp(request.Take, 1, MaxTake)).ToList(), rows.Count,
            ineligible, Disclaimer, emptyHint);
    }

    private static decimal OrderKey(TechnicalScreenRequest request, string symbol) =>
        request.SymbolOrder is { } order && order.TryGetValue(TechnicalScreenTitles.PersianLetters(symbol), out var key)
            ? key
            : decimal.MaxValue;

    /// <summary>
    /// Every instrument that meets all <paramref name="conditions"/> on the stored snapshots and crossings, eligible or
    /// not (the caller decides; the screen and the general scanner both leave ineligible ones out). Unordered.
    /// </summary>
    public async Task<TechnicalScreenMatches> MatchAsync(IReadOnlyList<TechnicalScreenCondition> conditions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(conditions);
        var timeframes = conditions.Select(condition => condition.Timeframe).Append(TechnicalTimeframe.Daily).Distinct().ToList();
        var dates = new Dictionary<TechnicalTimeframe, IReadOnlyList<DateOnly>>();
        var snapshots = new List<TechnicalScreenSnapshot>();
        foreach (var timeframe in timeframes)
        {
            var depth = Math.Max(
                conditions.Where(condition => condition.Timeframe == timeframe).Select(Depth).DefaultIfEmpty(1).Max(), 1);
            var list = await reader.ListDatesAsync(timeframe, depth, cancellationToken);
            dates[timeframe] = list;
            if (list.Count == 0)
                continue;
            var snapshotDates = conditions.Any(condition => condition.Timeframe == timeframe && condition.SnapshotDepth > 1)
                ? list
                : [list[0]];
            using (stageTimer?.Measure(TurnStages.SnapshotsRead))
                snapshots.AddRange(await reader.ListSnapshotsAsync(timeframe, snapshotDates, cancellationToken));
        }

        var calendar = new TechnicalScreenCalendar(dates);
        if (calendar.Newest(TechnicalTimeframe.Daily) is not { } asOf)
            return new TechnicalScreenMatches(null, []);

        var zones = conditions.Any(c => c is ZoneCondition)
            ? await reader.ZonesAsync(asOf, cancellationToken) : null;
        var signalTypes = conditions.SelectMany(condition => condition.SignalTypes).Distinct().ToList();
        var signals = signalTypes.Count == 0
            ? []
            : await reader.ListSignalsAsync(signalTypes, OldestDate(conditions, calendar), cancellationToken);

        var signalsByCode = signals.ToLookup(signal => signal.InsCode);
        var candidates = snapshots.GroupBy(snapshot => snapshot.InsCode)
            .Select(group => new TechnicalScreenInstrument(group.Key, group.ToList(), signalsByCode[group.Key].ToList(), calendar, zones?[group.Key].ToList()))
            .ToList();

        var matched = new List<TechnicalScreenInstrumentMatch>();
        foreach (var instrument in candidates)
        {
            var matches = new List<TechnicalScreenMatch>(conditions.Count);
            foreach (var condition in conditions)
            {
                if (condition.Evaluate(instrument, calendar) is not { } match)
                    break;
                matches.Add(match);
            }

            if (matches.Count == conditions.Count)
            {
                var daily = instrument.Latest(TechnicalTimeframe.Daily);
                matched.Add(new TechnicalScreenInstrumentMatch(instrument.InsCode, matches, daily is { Eligible: true }, daily));
            }
        }

        return new TechnicalScreenMatches(asOf, matched, LowestRsi(conditions, candidates));
    }

    private static TechnicalScreenLowestRsi? LowestRsi(
        IReadOnlyList<TechnicalScreenCondition> conditions, IReadOnlyList<TechnicalScreenInstrument> candidates)
    {
        if (conditions.OfType<RsiCondition>().FirstOrDefault(condition => condition.Below) is not { } rsi)
            return null;
        TechnicalScreenLowestRsi? lowest = null;
        foreach (var instrument in candidates)
        {
            if (instrument.Latest(rsi.Timeframe) is not { Eligible: true } snapshot)
                continue;
            var vote = snapshot.Payload.Rating.Votes.FirstOrDefault(item => item.Name == RsiCondition.VoteName);
            if (vote is not { HasSignal: true, Value: { } value } || !double.IsFinite(value))
                continue;
            if (lowest is null || value < lowest.Value || (value == lowest.Value && instrument.InsCode < lowest.InsCode))
                lowest = new TechnicalScreenLowestRsi(instrument.InsCode, rsi.Timeframe, value);
        }

        return lowest;
    }

    private static IReadOnlyList<string> Explanations(
        TechnicalScreenRequest request, string symbol, IReadOnlyList<TechnicalScreenMatch> matches)
    {
        var lines = matches.Select(match => match.ExplanationFa).ToList();
        if (request.SymbolNotes is { } notes && notes.TryGetValue(TechnicalScreenTitles.PersianLetters(symbol), out var note))
            lines.Insert(0, note);
        return lines;
    }

    private static int Depth(TechnicalScreenCondition condition) => condition switch
    {
        ZoneCondition zone => zone.WithinBars,
        MaCrossCondition cross => cross.WithinBars,
        _ => condition.SnapshotDepth
    };

    private static DateOnly OldestDate(IReadOnlyList<TechnicalScreenCondition> conditions, TechnicalScreenCalendar calendar) =>
        conditions.OfType<MaCrossCondition>()
            .Select(condition => calendar.Dates(condition.Timeframe) is { Count: > 0 } list
                ? list[Math.Min(condition.WithinBars, list.Count) - 1]
                : DateOnly.MaxValue)
            .DefaultIfEmpty(DateOnly.MaxValue)
            .Min();
}

/// <summary>Persian titles of conditions (list header, chat text).</summary>
public static class TechnicalScreenTitles
{
    public static string Title(TechnicalScreenCondition condition)
    {
        var frame = TechnicalFa.Timeframe(condition.Timeframe.ToString());
        return condition switch
        {
            ZoneCondition zone => zone.Title,
            RatingCondition rating => $"{RatingCondition.GaugeFa(rating.Gauge)} {frame} {(rating.Positive ? (rating.StrongOnly ? "مثبت قوی" : "مثبت یا مثبت قوی") : (rating.StrongOnly ? "منفی قوی" : "منفی یا منفی قوی"))}",
            RsiCondition rsi => $"RSI {frame} {(rsi.Below ? "زیر" : "بالای")} {TechnicalFa.Number((decimal)rsi.Level, 1)}",
            MacdCrossCondition macd => $"تقاطع MACD {(macd.Direction == CrossDirection.Up ? "به بالا" : "به پایین")} در {Window(macd.WithinBars, condition.Timeframe)}",
            MaCrossCondition cross => $"{MaCrossCondition.CrossName(cross.SignalType, cross.Direction)} در {Window(cross.WithinBars, condition.Timeframe)}{(cross.ConfirmedOnly ? "، فقط تأییدشده" : "")}",
            MaPositionCondition position => $"قیمت {(position.Above ? "بالای" : "زیر")} {TechnicalScreenAverages.NameFa(position.Average)} ({frame})",
            NearMaCondition near => $"نزدیک {TechnicalScreenAverages.NameFa(near.Average)} (حداکثر {TechnicalFa.Percent(near.MaxPercent)}، {frame})",
            _ => condition.Code
        };
    }

    private static string Window(int bars, TechnicalTimeframe timeframe) => bars == 1
        ? (timeframe == TechnicalTimeframe.Weekly ? "هفتهٔ آخر" : "آخرین روز معاملاتی")
        : $"{TechnicalFa.Integer(bars)} {(timeframe == TechnicalTimeframe.Weekly ? "هفتهٔ" : "روز معاملاتی")} اخیر";

    public static string PersianLetters(string text) => text.Trim().Replace('ي', 'ی').Replace('ك', 'ک');
}
