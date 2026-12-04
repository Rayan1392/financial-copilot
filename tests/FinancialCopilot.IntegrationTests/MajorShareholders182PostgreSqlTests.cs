using FinancialCopilot.Application.FinancialData.Shareholders;
using FinancialCopilot.Application.FinancialData.Shareholders.Answers;
using FinancialCopilot.Domain.Financial.Shareholders;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders;
using FinancialCopilot.Infrastructure.Financial.MarketPrices;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 182 AC-08 against a migrated PostgreSQL database: the reader picks the company's ordinary-share instrument
/// with the newest list, returns the days of its snapshots and the lists asked for with the session their run recorded
/// and the provider date of a backfilled one; a company without an ordinary share and a share without a list are told
/// apart; and the card is built on the real tables.
/// </summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class MajorShareholders182PostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-03T06:30:00Z");
    private static readonly DateOnly Dec2 = new(2026, 12, 2);
    private static readonly DateOnly Dec1 = new(2026, 12, 1);
    private static readonly DateOnly Nov24 = new(2026, 11, 24);
    private const long MainBoard = 46348559193224090;
    private const long OtherBoard = 7745894403636165;

    [SkippableFact]
    public async Task TheReader_PicksTheInstrumentWithTheNewestList_AndLoadsTheListsWithTheirDates()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var company = AddCompany(db, "فولاد مبارکه اصفهان", "فولاد");
        var fund = AddCompany(db, "صندوق اهرم", "اهرم");
        var bare = AddCompany(db, "ملی صنایع مس", "فملی");
        await db.SaveChangesAsync();
        // The catalog writes symbols with Arabic letters.
        var main = AddInstrument(db, MainBoard, "فولاد", "IRO1FOLD0009", company);
        var other = AddInstrument(db, OtherBoard, "فولاد4", "IRO3FOLD0009", company);
        AddInstrument(db, 111, "فولادح", "IRR1FOLD0001", company);            // rights: not an ordinary share
        AddInstrument(db, 222, "اهرم", "IRT1AHRM0001", fund);
        AddInstrument(db, 333, "فملي", "IRO1MSMI0001", bare);
        var daily = AddRun(db, afterSession: Dec2);
        var manual = AddRun(db, afterSession: null);
        var backfill = AddRun(db, afterSession: null, scope: ShareholderSyncScope.Backfill);
        await db.SaveChangesAsync();
        AddSnapshot(db, main, MainBoard, Dec2, daily, null, ("سازمان توسعه", 1_000, 10m), ("صندوق بازنشستگي", 560, 5.6m), ("صدرتامين", 250, 2.5m));
        AddSnapshot(db, main, MainBoard, Dec1, manual, null, ("سازمان توسعه", 1_000, 10m), ("صندوق بازنشستگي", 550, 5.5m), ("صدرتامين", 260, 2.6m));
        AddSnapshot(db, main, MainBoard, Nov24, backfill, new DateOnly(2026, 11, 25), ("سازمان توسعه", 1_000, 10m), ("صندوق بازنشستگي", 500, 5m), ("صدرتامين", 310, 3.1m));
        // The other board's list is older: the main board stands for the share.
        AddSnapshot(db, other, OtherBoard, Nov24, daily, null, ("دیگری", 100, 50m));
        await db.SaveChangesAsync();
        // Change 181 «latest-session-date»: the newest list was read the same after 3 December.
        await db.MajorShareholderSnapshots.Where(row => row.InstrumentCode == MainBoard && row.ObservedOn == Dec2)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.ConfirmedThrough, new DateOnly(2026, 12, 3)));
        var reader = new EfCoreMajorShareholdersReader(db);

        var lookup = await reader.FindInstrumentAsync(company, "فولاد", default);
        var bySymbol = await reader.FindInstrumentAsync(null, "فملی", default);
        var notAShare = await reader.FindInstrumentAsync(fund, "اهرم", default);
        var unknown = await reader.FindInstrumentAsync(Guid.NewGuid(), "ناشناخته", default);
        var lists = await reader.LoadAsync(MainBoard, [Dec2, Nov24, new DateOnly(2026, 10, 1)], default);

        Assert.True(lookup.IsListedShare);
        Assert.Equal((MainBoard, "فولاد مبارکه اصفهان"), (lookup.Instrument!.InstrumentCode, lookup.Instrument.CompanyName));
        Assert.Equal([Dec2, Dec1, Nov24], lookup.Instrument.SnapshotDays);
        Assert.Equal(new DateOnly(2026, 12, 3), lookup.Instrument.ConfirmedThrough);
        // A listed share without a stored list, found by its symbol in either spelling.
        Assert.True(bySymbol.IsListedShare);
        Assert.Null(bySymbol.Instrument);
        Assert.False(notAShare.IsListedShare);
        Assert.Null(notAShare.Instrument);
        Assert.False(unknown.IsListedShare);
        Assert.Null(unknown.Instrument);

        Assert.Equal([Dec2, Nov24], lists.Select(list => list.ObservedOn));
        Assert.Equal(((DateOnly?)Dec2, (DateOnly?)null), (lists[0].AfterSession, lists[0].ProviderDate));
        Assert.Equal(((DateOnly?)null, (DateOnly?)new DateOnly(2026, 11, 25)), (lists[1].AfterSession, lists[1].ProviderDate));
        Assert.Equal(((DateOnly?)new DateOnly(2026, 12, 3), (DateOnly?)null), (lists[0].ConfirmedThrough, lists[1].ConfirmedThrough));
        Assert.Equal([("سازمان توسعه", 1_000m, 10m), ("صندوق بازنشستگی", 560m, 5.6m), ("صدرتامین", 250m, 2.5m)],
            lists[0].Holdings.Select(holding => (holding.Name.Display, holding.Shares, holding.Percent)));
        Assert.Equal(lists[0].Holdings[1].Name.Key, lists[1].Holdings[1].Name.Key);
        Assert.Empty(await reader.LoadAsync(MainBoard, [], default));
    }

    [SkippableFact]
    public async Task TheCard_IsBuiltOnTheRealTables_WithoutAPriceOnFile()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var company = AddCompany(db, "فولاد مبارکه اصفهان", "فولاد");
        await db.SaveChangesAsync();
        var main = AddInstrument(db, MainBoard, "فولاد", "IRO1FOLD0009", company);
        var daily = AddRun(db, afterSession: Dec2);
        var backfill = AddRun(db, afterSession: null, scope: ShareholderSyncScope.Backfill);
        await db.SaveChangesAsync();
        AddSnapshot(db, main, MainBoard, Dec2, daily, null, ("سازمان توسعه", 1_000, 10m), ("صندوق بازنشستگي", 560, 5.6m), ("صدرتامين", 250, 2.5m));
        AddSnapshot(db, main, MainBoard, Nov24, backfill, new DateOnly(2026, 11, 25), ("سازمان توسعه", 1_000, 10m), ("صندوق بازنشستگي", 500, 5m), ("صدرتامين", 310, 3.1m));
        await db.SaveChangesAsync();
        var useCase = new GetMajorShareholdersCardUseCase(new EfCoreMajorShareholdersReader(db), new EfCoreRawDailyPriceReader(db));

        var result = await useCase.ExecuteAsync(company, "فولاد", new MajorShareholdersRequest(MajorShareholdersView.Changes, ShareholdingWindow.Days7), default);

        var card = Assert.IsType<MajorShareholdersCard>(result.Card);
        Assert.Equal(("changes", "d7"), (card.View, card.Window));
        Assert.Equal(new MajorShareholdersDay(Dec2, "1405/09/11", true), card.AsOf);
        // The backfilled list is shown on the session it follows.
        Assert.Equal(new MajorShareholdersDay(Nov24, "1405/09/03", true), card.TrackedSince);
        var week = card.ChangeSets.Single(set => set.Window == "d7");
        Assert.Equal((Nov24, false, false), (week.Base.Date, week.Partial, week.CapitalChanged));
        Assert.Equal([("صندوق بازنشستگی", "increased", (decimal?)60m), ("صدرتامین", "decreased", (decimal?)-60m)],
            week.Items.Select(item => (item.Name, item.Kind, item.SharesDelta)));
        Assert.Null(week.PriceDate);
        Assert.Null(week.Bought.ValueToman);
    }

    private static Guid AddCompany(FinancialIngestionDbContext db, string name, string symbol)
    {
        var id = Guid.NewGuid();
        db.Companies.Add(new NormalizedCompanyRow
        {
            Id = id, Name = name, ProviderName = "test", ExternalCompanyId = id.ToString("N"), CompanySymbol = symbol, TseSymbol = symbol,
            LastSynchronizedAt = Now
        });
        return id;
    }

    private static Guid AddInstrument(FinancialIngestionDbContext db, long code, string symbol, string isin, Guid company)
    {
        var row = new TradingInstrumentRow
        {
            Id = Guid.NewGuid(), ProviderName = "TsetmcWebService", ExternalInstrumentId = Guid.NewGuid(), InstrumentCode = code,
            Symbol = symbol, Name = symbol, InstrumentIsin = isin, NormalizedCompanyId = company, IsActive = true, LastSynchronizedAt = Now
        };
        db.TradingInstruments.Add(row);
        return row.Id;
    }

    private static Guid AddRun(FinancialIngestionDbContext db, DateOnly? afterSession, ShareholderSyncScope scope = ShareholderSyncScope.AllSymbols)
    {
        var row = new MajorShareholderSyncRunRow
        {
            Id = Guid.NewGuid(), Trigger = nameof(ShareholderSyncTrigger.Manual), Scope = scope.ToString(), RequestedBy = "test",
            Status = nameof(ShareholderSyncStatus.Completed), RequestedAt = Now.AddSeconds(db.ChangeTracker.Entries().Count()),
            PublishedFor = afterSession?.AddDays(3), AfterSession = afterSession
        };
        db.MajorShareholderSyncRuns.Add(row);
        return row.Id;
    }

    private static void AddSnapshot(
        FinancialIngestionDbContext db, Guid instrumentId, long code, DateOnly day, Guid runId, DateOnly? providerDate,
        params (string Name, decimal Shares, decimal Percent)[] holders)
    {
        var list = ShareholderList.From(holders.Select(holder => new ShareholderSourceRow(holder.Name, holder.Shares, holder.Percent)));
        var id = Guid.NewGuid();
        db.MajorShareholderSnapshots.Add(new MajorShareholderSnapshotRow
        {
            Id = id, TradingInstrumentId = instrumentId, InstrumentCode = code, ObservedOn = day, ProviderDate = providerDate,
            FetchedAt = Now, Fingerprint = list.Fingerprint, HolderCount = list.Holdings.Count, TotalPercent = list.TotalPercent, SyncRunId = runId,
            Holdings = list.Holdings.Select(holding => new MajorShareholderHoldingRow
            {
                Id = Guid.NewGuid(), SnapshotId = id, HolderName = holding.Name.Display, HolderNameKey = holding.Name.Key,
                NumberOfShares = holding.Shares, Percent = holding.Percent
            }).ToList()
        });
    }
}
