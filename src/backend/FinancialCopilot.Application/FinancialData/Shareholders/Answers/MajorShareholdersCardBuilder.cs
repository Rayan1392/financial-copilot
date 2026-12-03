using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData.MarketPrices;
using FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;
using FinancialCopilot.Domain.Financial.Shareholders;

namespace FinancialCopilot.Application.FinancialData.Shareholders.Answers;

/// <summary>
/// Feature 182 requirements 9–15: the card from the stored lists. Pure: the caller reads the snapshots and the price.
/// </summary>
public static class MajorShareholdersCardBuilder
{
    /// <summary>A closing price older than this before the newest list's day is not used for values (requirement 13).</summary>
    public const int MaximumPriceAgeDays = 7;

    /// <param name="snapshots">The newest snapshot and the bases of the windows; other days are ignored.</param>
    /// <param name="snapshotDays">The days of all snapshots of the instrument.</param>
    /// <param name="price">The newest stored daily price on or before the newest list's day; null when none.</param>
    public static MajorShareholdersCard Build(
        string symbol,
        string companyName,
        MajorShareholdersRequest request,
        IReadOnlyList<MajorShareholdersSnapshot> snapshots,
        IReadOnlyList<DateOnly> snapshotDays,
        DailyPricePoint? price)
    {
        var byDay = snapshots.ToDictionary(snapshot => snapshot.ObservedOn);
        var newest = byDay[snapshotDays.Max()];
        var asOf = Day(newest);
        var usable = price is not null && price.ClosingPrice > 0 && price.TradingDate >= asOf.Date.AddDays(-MaximumPriceAgeDays)
            ? price
            : null;

        var sets = new List<MajorShareholdersChangeSet>();
        foreach (var window in ShareholdingWindows.All)
        {
            if (ShareholdingWindowBases.Choose(snapshotDays, window) is not { } chosen ||
                !byDay.TryGetValue(chosen.Date, out var @base))
                continue;
            var set = ShareholdingChangeSet.Build(window, chosen, newest.ObservedOn, @base.Holdings, newest.Holdings, usable?.ClosingPrice);
            sets.Add(new MajorShareholdersChangeSet(
                ShareholdingWindows.Code(window),
                Day(@base),
                asOf,
                set.Partial,
                set.CapitalChanged,
                set.Items.Any(item => item.ValueToman is not null) ? usable!.TradingDate : null,
                set.Items.Select(ToChange).ToArray(),
                new MajorShareholdersChangeTotal(set.Bought.Holders, set.Bought.Shares, set.Bought.ValueToman),
                new MajorShareholdersChangeTotal(set.Sold.Holders, set.Sold.Shares, set.Sold.ValueToman),
                set.Entered,
                set.Left));
        }

        var asked = ShareholdingWindows.Code(request.Window);
        var total = newest.Holdings.Sum(holding => holding.Percent);
        var oldestDay = snapshotDays.Min();
        return new MajorShareholdersCard(
            MajorShareholdersCard.CurrentSchemaVersion,
            symbol,
            companyName,
            MajorShareholdersOperations.Code(request.View),
            sets.Any(set => set.Window == asked) ? asked : ShareholdingWindows.Code(ShareholdingWindow.Latest),
            asOf,
            byDay.TryGetValue(oldestDay, out var oldest)
                ? Day(oldest)
                : new MajorShareholdersDay(oldestDay, FiscalCalendarPolicy.ToJalali(oldestDay), false),
            new MajorShareholdersTotals(newest.Holdings.Count, total, Math.Max(0m, 100m - total)),
            newest.Holdings
                .Select((holding, index) => new MajorShareholdersHolder(index + 1, holding.Name.Key, holding.Name.Display, holding.Shares, holding.Percent))
                .ToArray(),
            sets);
    }

    /// <summary>
    /// Requirement 10: a backfilled list is stored on the session it follows; a daily list shows the session its run
    /// recorded, else the day it was read.
    /// </summary>
    public static MajorShareholdersDay Day(MajorShareholdersSnapshot snapshot)
    {
        if (snapshot.ProviderDate is not null) return Session(snapshot.ObservedOn);
        return snapshot.AfterSession is { } session
            ? Session(session)
            : new MajorShareholdersDay(snapshot.ObservedOn, FiscalCalendarPolicy.ToJalali(snapshot.ObservedOn), false);

        static MajorShareholdersDay Session(DateOnly day) => new(day, FiscalCalendarPolicy.ToJalali(day), true);
    }

    private static MajorShareholdersChange ToChange(ShareholdingChangeItem item) => new(
        item.Key,
        item.Name,
        item.Kind switch
        {
            HolderChangeKind.Entered => "entered",
            HolderChangeKind.Left => "left",
            HolderChangeKind.Increased => "increased",
            _ => "decreased"
        },
        item.PreviousShares,
        item.CurrentShares,
        item.PreviousPercent,
        item.CurrentPercent,
        item.SharesDelta,
        item.PercentDelta,
        item.ValueToman);
}

/// <summary>Feature 182 requirements 8–15: instrument → snapshot days → bases → lists → price → card.</summary>
public sealed class GetMajorShareholdersCardUseCase(
    IMajorShareholdersReader reader,
    IRawDailyPriceReader prices) : IGetMajorShareholdersCardUseCase
{
    public async Task<MajorShareholdersResult> ExecuteAsync(
        Guid? companyId, string symbol, MajorShareholdersRequest request, CancellationToken cancellationToken)
    {
        var lookup = await reader.FindInstrumentAsync(companyId, symbol, cancellationToken);
        if (!lookup.IsListedShare) return new MajorShareholdersResult(null, MajorShareholdersFailure.NotAListedShare);
        if (lookup.Instrument is not { SnapshotDays.Count: > 0 } instrument)
            return new MajorShareholdersResult(null, MajorShareholdersFailure.NoSnapshot);

        // The newest list, the bases of the windows that exist, and the oldest for «tracked since»: at most six snapshots.
        var days = new HashSet<DateOnly> { instrument.SnapshotDays.Max(), instrument.SnapshotDays.Min() };
        foreach (var window in ShareholdingWindows.All)
            if (ShareholdingWindowBases.Choose(instrument.SnapshotDays, window) is { } chosen)
                days.Add(chosen.Date);

        var snapshots = await reader.LoadAsync(instrument.InstrumentCode, days, cancellationToken);
        var newest = snapshots.FirstOrDefault(snapshot => snapshot.ObservedOn == instrument.SnapshotDays.Max());
        // The list was removed between the two reads (a same-day correction): answer as if none were stored.
        if (newest is null || newest.Holdings.Count == 0) return new MajorShareholdersResult(null, MajorShareholdersFailure.NoSnapshot);

        var priceDay = MajorShareholdersCardBuilder.Day(newest).Date;
        var price = (await prices.GetDailyPricesAsync(instrument.InstrumentCode, priceDay, 1, cancellationToken)).LastOrDefault();
        // A base that is no longer stored leaves its change set out; the builder skips it.
        var card = MajorShareholdersCardBuilder.Build(symbol, instrument.CompanyName, request, snapshots, instrument.SnapshotDays, price);
        return new MajorShareholdersResult(card, MajorShareholdersFailure.None);
    }
}
