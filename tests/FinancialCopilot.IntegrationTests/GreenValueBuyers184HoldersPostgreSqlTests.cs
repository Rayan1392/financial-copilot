using FinancialCopilot.Application.FinancialData.Shareholders;
using FinancialCopilot.Domain.Financial.Shareholders;
using FinancialCopilot.Infrastructure.Financial.GreenValueBuyers;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 184 slice 2 AC-06 (reader part) against a migrated PostgreSQL database: for each all-green share the query
/// returns the days of its stored lists within the look-back and loads only the newest list and the window's base, from
/// the active instrument of the share's ISIN; an inactive board, a share without lists and days beyond the look-back are
/// left out.
/// </summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class GreenValueBuyers184HoldersPostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-05T08:00:00Z");
    private static readonly DateOnly Today = new(2026, 12, 5);

    [SkippableFact]
    public async Task TheQuery_LoadsTheNewestListAndTheWindowsBase_OfEachGreenShare()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var akhaber = AddInstrument(db, 10, "اخابر", "IRO1MKBT0001");
        var oldBoard = AddInstrument(db, 11, "اخابر", "IRO1MKBT0001", active: false);
        var folad = AddInstrument(db, 20, "فولاد", "IRO1FOLD0001");
        AddInstrument(db, 30, "شستا", "IRO1TAMN0001");
        var run = AddRun(db, afterSession: Today.AddDays(-2));
        await db.SaveChangesAsync();
        AddSnapshot(db, akhaber, 10, Today.AddDays(-600), run, ("X", 800, 8m));
        AddSnapshot(db, akhaber, 10, Today.AddDays(-40), run, ("X", 1_000, 10m));
        AddSnapshot(db, akhaber, 10, Today.AddDays(-10), run, ("X", 1_100, 11m));
        AddSnapshot(db, akhaber, 10, Today.AddDays(-1), run, ("X", 1_200, 12m), ("Z", 300, 3m));
        AddSnapshot(db, oldBoard, 11, Today, run, ("Y", 5, 50m));
        AddSnapshot(db, folad, 20, Today.AddDays(-3), run, ("X", 10, 1m));
        await db.SaveChangesAsync();

        var query = new EfCoreGreenValueMajorHolderBuyersQuery(db, new FixedClock(Now));
        var lists = await query.ReadAsync(["IRO1MKBT0001", "IRO1FOLD0001", "IRO1TAMN0001"], ShareholdingWindow.Days30, CancellationToken.None);

        Assert.Equal(["IRO1FOLD0001", "IRO1MKBT0001"], lists.Select(item => item.Isin).Order(StringComparer.Ordinal));
        var a = lists.Single(item => item.Isin == "IRO1MKBT0001");
        // The inactive board's newer list and the list beyond the look-back are not read.
        Assert.Equal([Today.AddDays(-1), Today.AddDays(-10), Today.AddDays(-40)], a.SnapshotDays);
        Assert.Equal([Today.AddDays(-1), Today.AddDays(-40)], a.Snapshots.Select(snapshot => snapshot.ObservedOn));
        Assert.Equal(["X", "Z"], a.Snapshots[0].Holdings.Select(holding => holding.Name.Display));
        Assert.Equal(Today.AddDays(-2), a.Snapshots[0].AfterSession);
        var f = lists.Single(item => item.Isin == "IRO1FOLD0001");
        Assert.Equal([Today.AddDays(-3)], f.SnapshotDays);
        Assert.Single(f.Snapshots);

        var latest = await query.ReadAsync(["IRO1MKBT0001"], ShareholdingWindow.Latest, CancellationToken.None);
        Assert.Equal([Today.AddDays(-1), Today.AddDays(-10)], latest.Single().Snapshots.Select(snapshot => snapshot.ObservedOn));
    }

    private static Guid AddInstrument(FinancialIngestionDbContext db, long code, string symbol, string isin, bool active = true)
    {
        var row = new TradingInstrumentRow
        {
            Id = Guid.NewGuid(), ProviderName = "TsetmcWebService", ExternalInstrumentId = Guid.NewGuid(), InstrumentCode = code,
            Symbol = symbol, Name = symbol, InstrumentIsin = isin, IsActive = active, LastSynchronizedAt = Now
        };
        db.TradingInstruments.Add(row);
        return row.Id;
    }

    private static Guid AddRun(FinancialIngestionDbContext db, DateOnly afterSession)
    {
        var row = new MajorShareholderSyncRunRow
        {
            Id = Guid.NewGuid(), Trigger = nameof(ShareholderSyncTrigger.Manual), Scope = nameof(ShareholderSyncScope.AllSymbols),
            RequestedBy = "test", Status = nameof(ShareholderSyncStatus.Completed), RequestedAt = Now, PublishedFor = afterSession.AddDays(3),
            AfterSession = afterSession
        };
        db.MajorShareholderSyncRuns.Add(row);
        return row.Id;
    }

    private static void AddSnapshot(
        FinancialIngestionDbContext db, Guid instrumentId, long code, DateOnly day, Guid runId,
        params (string Name, decimal Shares, decimal Percent)[] holders)
    {
        var list = ShareholderList.From(holders.Select(holder => new ShareholderSourceRow(holder.Name, holder.Shares, holder.Percent)));
        var id = Guid.NewGuid();
        db.MajorShareholderSnapshots.Add(new MajorShareholderSnapshotRow
        {
            Id = id, TradingInstrumentId = instrumentId, InstrumentCode = code, ObservedOn = day, FetchedAt = Now,
            Fingerprint = list.Fingerprint, HolderCount = list.Holdings.Count, TotalPercent = list.TotalPercent, SyncRunId = runId,
            Holdings = list.Holdings.Select(holding => new MajorShareholderHoldingRow
            {
                Id = Guid.NewGuid(), SnapshotId = id, HolderName = holding.Name.Display, HolderNameKey = holding.Name.Key,
                NumberOfShares = holding.Shares, Percent = holding.Percent
            }).ToList()
        });
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
