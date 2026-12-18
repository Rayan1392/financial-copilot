using System.Text.Json;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;
using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Application.FinancialData.Technical.Overview;
using FinancialCopilot.Application.FinancialData.Technical.Screen;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.Technical;

/// <summary>
/// Feature 199 phase 1 (slice F): whole-market reads for the technical screen and radar. Uses the indexes
/// (TradingDate, Timeframe, Basis, SupersededAt) and (OccurredOn, SignalType, SupersededAt). Close basis only (OQ-473).
/// </summary>
public sealed class EfCoreTechnicalScreenReader(FinancialIngestionDbContext dbContext) : ITechnicalScreenReader
{
    private const string Basis = nameof(PriceBasis.Close);

    /// <summary>Bound on dates per read (C2 history keeps 60 days).</summary>
    public const int MaxDates = 30;

    /// <summary>
    /// Market dates, newest first. A date counts only when at least <see cref="MarketDateShare"/> of the busiest recent
    /// date's instruments have a snapshot on it: one symbol rebuilt by hand on a newer day (2026-12-15, خزر alone on
    /// 23 Azar) must not become the whole market's «as of» date and hide every other symbol.
    /// </summary>
    public async Task<IReadOnlyList<DateOnly>> ListDatesAsync(TechnicalTimeframe timeframe, int take, CancellationToken cancellationToken)
    {
        var name = timeframe.ToString();
        var counts = await dbContext.TechnicalDailySnapshots.AsNoTracking()
            .Where(row => row.Timeframe == name && row.Basis == Basis && row.SupersededAt == null)
            .GroupBy(row => row.TradingDate)
            .Select(group => new { Date = group.Key, Count = group.Count() })
            .OrderByDescending(item => item.Date)
            .Take(MaxDates + DateCountSlack)
            .ToListAsync(cancellationToken);
        return MarketDates(counts.Select(item => (item.Date, item.Count)).ToList(), Math.Clamp(take, 1, MaxDates));
    }

    /// <summary>Share of the busiest date's snapshot count a date needs to count as a market date.</summary>
    public const double MarketDateShare = 0.5;

    private const int DateCountSlack = 10;

    public static IReadOnlyList<DateOnly> MarketDates(IReadOnlyList<(DateOnly Date, int Count)> counts, int take)
    {
        if (counts.Count == 0)
            return [];
        var floor = counts.Max(item => item.Count) * MarketDateShare;
        return counts.Where(item => item.Count >= floor).Select(item => item.Date).OrderByDescending(date => date).Take(take).ToList();
    }

    public async Task<IReadOnlyList<TechnicalScreenSnapshot>> ListSnapshotsAsync(
        TechnicalTimeframe timeframe, IReadOnlyCollection<DateOnly> dates, CancellationToken cancellationToken)
    {
        if (dates.Count == 0)
            return [];
        var name = timeframe.ToString();
        var list = dates.Take(MaxDates).ToList();
        var rows = await dbContext.TechnicalDailySnapshots.AsNoTracking()
            .Where(row => row.Timeframe == name && row.Basis == Basis && row.SupersededAt == null && list.Contains(row.TradingDate))
            .Where(row => !IndexCodes().Contains(row.InsCode))
            .Select(row => new { row.InsCode, row.TradingDate, row.Eligible, row.HaltMarketDays, row.PayloadJson })
            .ToListAsync(cancellationToken);
        var result = new List<TechnicalScreenSnapshot>(rows.Count);
        foreach (var row in rows)
        {
            // A row of an older payload shape is skipped, as the overview does.
            if (TechnicalSnapshotPayload.TryParse(row.PayloadJson) is { } payload)
                result.Add(new TechnicalScreenSnapshot(row.InsCode, row.TradingDate, timeframe, row.Eligible, row.HaltMarketDays, payload));
        }

        return result;
    }

    public async Task<ILookup<long, ScreenZone>> ZonesAsync(DateOnly date, CancellationToken token)
    {
        var current = from s in dbContext.TechnicalDailySnapshots.AsNoTracking()
                      join r in dbContext.Set<StructureRevisionRow>() on
                          new { s.InsCode, s.TradingDate, s.DataVersion } equals
                          new { r.InsCode, r.TradingDate, r.DataVersion }
                      where s.TradingDate == date && s.SupersededAt == null && s.Basis == Basis &&
                          s.Timeframe == nameof(TechnicalTimeframe.Daily) && r.AlgorithmVersion == StructureEngine.Version
                      join z in dbContext.Set<StructureObjectRow>() on r.Id equals z.RevisionId
                      where z.Kind == nameof(ShapeKind.Zone)
                      select new { r.InsCode, z.RevisionId, z.Ordinal, z.GeometryJson, z.Resistance, z.DistancePercent };
        var rows = await current.ToListAsync(token);
        var events = await (from z in current
                            join e in dbContext.Set<StructureEventRow>() on
                                new { z.RevisionId, z.Ordinal } equals new { e.RevisionId, e.Ordinal }
                            where e.OccurredOn <= date
                            select e).AsNoTracking().ToListAsync(token);
        var lookup = events.ToLookup(e => (e.RevisionId, e.Ordinal),
            e => new StructureEvent(e.OccurredOn, Enum.Parse<EventKind>(e.Kind)));
        return rows.ToLookup(z => z.InsCode, z =>
        {
            var shape = JsonSerializer.Deserialize<Shape>(z.GeometryJson, EfCoreTechnicalSnapshotStore.PayloadJson)
                ?? throw new InvalidDataException("Missing zone geometry.");
            return new ScreenZone(z.InsCode, shape with { Events = lookup[(z.RevisionId, z.Ordinal)].ToArray() },
                z.Resistance, z.DistancePercent);
        });
    }

    public async Task<IReadOnlyList<TechnicalSignal>> ListSignalsAsync(
        IReadOnlyCollection<string> signalTypes, DateOnly since, CancellationToken cancellationToken)
    {
        if (signalTypes.Count == 0)
            return [];
        var types = signalTypes.ToList();
        var rows = await dbContext.TechnicalSignals.AsNoTracking()
            .Where(row => row.OccurredOn >= since && types.Contains(row.SignalType) && row.SupersededAt == null && row.Basis == Basis)
            .Where(row => !IndexCodes().Contains(row.InsCode))
            .ToListAsync(cancellationToken);
        return rows.Select(row => new TechnicalSignal(
                row.InsCode,
                Enum.Parse<TechnicalTimeframe>(row.Timeframe),
                Enum.Parse<PriceBasis>(row.Basis),
                row.SignalType,
                Enum.Parse<CrossDirection>(row.Direction),
                row.OccurredOn, row.ConfirmedOn, row.Failed, row.DistancePercent))
            .ToList();
    }

    public async Task<IReadOnlyDictionary<long, TechnicalInstrumentRef>> NamesAsync(
        IReadOnlyCollection<long> insCodes, CancellationToken cancellationToken)
    {
        if (insCodes.Count == 0)
            return new Dictionary<long, TechnicalInstrumentRef>();
        var codes = insCodes.Distinct().ToList();
        var rows = await dbContext.TradingInstruments.AsNoTracking()
            .Where(row => codes.Contains(row.InstrumentCode))
            .Select(row => new { row.InstrumentCode, row.Symbol, row.Name })
            .ToListAsync(cancellationToken);
        return rows
            .GroupBy(row => row.InstrumentCode)
            .ToDictionary(
                group => group.Key,
                group => new TechnicalInstrumentRef(group.Key, PersianLetters(group.First().Symbol), PersianLetters(group.First().Name)));
    }

    /// <summary>The total index (TEDPIX) by ISIN; the change "index gauges" radar line.</summary>
    public const string TotalIndexIsin = "IRX6XTPI0006";

    public async Task<TechnicalScreenSnapshot?> TotalIndexSnapshotAsync(CancellationToken cancellationToken)
    {
        const string daily = nameof(TechnicalTimeframe.Daily);
        var codes = dbContext.TradingInstruments.AsNoTracking()
            .Where(row => row.InstrumentIsin == TotalIndexIsin)
            .Select(row => row.InstrumentCode);
        var rows = await dbContext.TechnicalDailySnapshots.AsNoTracking()
            .Where(row => codes.Contains(row.InsCode) && row.Timeframe == daily && row.Basis == Basis && row.SupersededAt == null)
            .OrderByDescending(row => row.TradingDate)
            .Select(row => new { row.InsCode, row.TradingDate, row.Eligible, row.HaltMarketDays, row.PayloadJson })
            .Take(3)
            .ToListAsync(cancellationToken);
        foreach (var row in rows)
            if (TechnicalSnapshotPayload.TryParse(row.PayloadJson) is { } payload)
                return new TechnicalScreenSnapshot(row.InsCode, row.TradingDate, TechnicalTimeframe.Daily, row.Eligible, row.HaltMarketDays, payload);
        return null;
    }

    /// <summary>
    /// Change "index gauges": index codes (TSETMC market "ID", ISIN prefix IRX). Their snapshots exist for the index card
    /// and the radar line only; they never enter a screen, a radar count or the scanner.
    /// </summary>
    private IQueryable<long> IndexCodes() =>
        dbContext.TradingInstruments.AsNoTracking()
            .Where(row => row.MarketCode == EfCoreTechnicalInstrumentLookup.IndexMarketCode || row.InstrumentIsin.StartsWith("IRX"))
            .Select(row => row.InstrumentCode);

    private static string PersianLetters(string text) => text.Replace('ي', 'ی').Replace('ك', 'ک');
}
