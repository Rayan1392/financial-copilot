using FinancialCopilot.Application.FinancialData.Shareholders;
using FinancialCopilot.Application.FinancialData.Shareholders.Answers;
using FinancialCopilot.Domain.Financial.Shareholders;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Shareholders;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Change 182 «holder-holdings» AC-11 against a migrated PostgreSQL database: the reader returns the holdings of the
/// newest list of every active ordinary share only (older lists, rights and inactive shares left out), dated by the
/// confirmed session, with the catalog company name; the newest closing price since a day; and the card on the real tables.
/// </summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class ShareholderHoldings182PostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-03T06:30:00Z");
    private static readonly DateOnly Dec2 = new(2026, 12, 2);
    private static readonly DateOnly Dec1 = new(2026, 12, 1);
    private static readonly DateOnly Nov24 = new(2026, 11, 24);
    private const string Imidro = "سازمان توسعه ونوسازي معادن وصنايع معدني ايران";

    [SkippableFact]
    public async Task TheReader_ReturnsTheNewestListOfActiveOrdinaryShares_AndTheNewestPrices()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var foolad = AddCompany(db, "فولاد مبارکه اصفهان", "فولاد");
        var mes = AddCompany(db, "ملی صنایع مس ایران", "فملی");
        await db.SaveChangesAsync();
        var fooladShare = AddInstrument(db, 1, "فولاد", "IRO1FOLD0009", foolad);
        var mesShare = AddInstrument(db, 2, "فملي", "IRO1MSMI0001", mes);
        var rights = AddInstrument(db, 3, "فولادح", "IRR1FOLD0001", foolad);
        var gone = AddInstrument(db, 4, "قدیمی", "IRO1GONE0001", mes, active: false);
        var run = AddRun(db, afterSession: Dec2);
        await db.SaveChangesAsync();
        AddSnapshot(db, fooladShare, 1, Dec1, run, null, (Imidro, 1_000, 18m), ("سرمایه گذاری تامین اجتماعی", 400, 9m));
        AddSnapshot(db, fooladShare, 1, Nov24, run, null, (Imidro, 900, 17m));
        AddSnapshot(db, mesShare, 2, Nov24, run, null, (Imidro, 500, 17m));
        AddSnapshot(db, rights, 3, Dec2, run, null, (Imidro, 10, 50m));
        AddSnapshot(db, gone, 4, Dec2, run, null, (Imidro, 10, 50m));
        AddTrade(db, fooladShare, Dec1, 5_000m);
        AddTrade(db, fooladShare, Dec2, 5_100m);
        AddTrade(db, mesShare, Nov24.AddDays(-20), 8_000m);
        await db.SaveChangesAsync();
        await db.MajorShareholderSnapshots.Where(row => row.InstrumentCode == 1 && row.ObservedOn == Dec1)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.ConfirmedThrough, Dec2));
        var reader = new EfCoreShareholderHoldingsReader(db);

        var holdings = await reader.LoadCurrentAsync(default);
        var prices = await reader.LoadClosingPricesAsync([1, 2], Nov24.AddDays(-7), default);

        Assert.Equal(
            [(1L, "فولاد", "فولاد مبارکه اصفهان", 1_000m, Dec2), (1L, "فولاد", "فولاد مبارکه اصفهان", 400m, Dec2), (2L, "فملی", "ملی صنایع مس ایران", 500m, Nov24)],
            holdings.OrderBy(row => row.InstrumentCode).ThenByDescending(row => row.Shares)
                .Select(row => (row.InstrumentCode, row.Symbol, row.CompanyName, row.Shares, row.ListDate)));
        Assert.Equal(ShareholderName.Create(Imidro)!.Key, holdings.First(row => row.Shares == 1_000m).HolderKey);
        Assert.Equal("سازمان توسعه ونوسازی معادن وصنایع معدنی ایران", holdings.First(row => row.Shares == 1_000m).HolderName);
        Assert.Equal([new InstrumentClosingPrice(1, Dec2, 5_100m)], prices);
    }

    [SkippableFact]
    public async Task TheCard_IsBuiltOnTheRealTables()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var foolad = AddCompany(db, "فولاد مبارکه اصفهان", "فولاد");
        await db.SaveChangesAsync();
        var share = AddInstrument(db, 1, "فولاد", "IRO1FOLD0009", foolad);
        var run = AddRun(db, afterSession: Dec2);
        await db.SaveChangesAsync();
        AddSnapshot(db, share, 1, Dec2, run, null, (Imidro, 1_000, 18m));
        AddTrade(db, share, Dec2, 5_000m);
        await db.SaveChangesAsync();
        var useCase = new GetShareholderHoldingsCardUseCase(new EfCoreShareholderHoldingsReader(db));

        var result = await useCase.ExecuteAsync("سازمان توسعه و نوسازی معادن", default);

        var holder = Assert.Single(Assert.IsType<ShareholderHoldingsCard>(result.Card).Holders);
        var row = Assert.Single(holder.Rows);
        Assert.Equal(("فولاد", 18m, 1_000m, (decimal?)500_000m), (row.Symbol, row.Percent, row.Shares, row.ValueToman));
        Assert.Equal(ShareholderHoldingsFailure.NoHolder, (await useCase.ExecuteAsync("بانک ملت", default)).Failure);
    }

    [SkippableFact]
    public async Task TheReader_LeavesOutOtherTradingBoardsOfTheSameShare_Bug106()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var shasta = AddCompany(db, "سرمایه گذاری تامین اجتماعی", "شستا");
        var zob = AddCompany(db, "ذوب آهن اصفهان", "ذوب");
        await db.SaveChangesAsync();
        var main = AddInstrument(db, 10, "شستا", "IRO1TAMN0001", shasta);
        var block = AddInstrument(db, 11, "شستا2", "IRO1TAMN0001", shasta);
        var wholesale = AddInstrument(db, 12, "شستا4", "IRO1TAMN0001", shasta);
        var onlyVariant = AddInstrument(db, 13, "ذوب2", "IRO1ZOBZ0001", zob);
        var run = AddRun(db, afterSession: Dec2);
        await db.SaveChangesAsync();
        const string holder = "سازمان تامين اجتماعي";
        AddSnapshot(db, main, 10, Dec2, run, null, (holder, 1_000, 50m));
        AddSnapshot(db, block, 11, Dec1, run, null, (holder, 1_000, 50m));
        AddSnapshot(db, wholesale, 12, Nov24, run, null, (holder, 1_000, 50m));
        AddSnapshot(db, onlyVariant, 13, Dec2, run, null, (holder, 700, 55m));
        await db.SaveChangesAsync();

        var holdings = await new EfCoreShareholderHoldingsReader(db).LoadCurrentAsync(default);

        Assert.Equal(
            [(10L, "شستا", Dec2), (13L, "ذوب2", Dec2)],
            holdings.OrderBy(row => row.InstrumentCode).Select(row => (row.InstrumentCode, row.Symbol, row.ListDate)));
    }

    private static void AddTrade(FinancialIngestionDbContext db, Guid instrumentId, DateOnly day, decimal close) =>
        db.DailyInstrumentTrades.Add(new DailyInstrumentTradeRow
        {
            Id = Guid.NewGuid(), ProviderName = "test", ExternalTradeId = Guid.NewGuid(), TradingInstrumentId = instrumentId,
            TradingDate = day, ClosingPrice = close, LastTradedPrice = close, PriceYesterday = close, SourceInsertedAt = Now
        });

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

    private static Guid AddInstrument(FinancialIngestionDbContext db, long code, string symbol, string isin, Guid company, bool active = true)
    {
        var row = new TradingInstrumentRow
        {
            Id = Guid.NewGuid(), ProviderName = "TsetmcWebService", ExternalInstrumentId = Guid.NewGuid(), InstrumentCode = code,
            Symbol = symbol, Name = symbol, InstrumentIsin = isin, NormalizedCompanyId = company, IsActive = active, LastSynchronizedAt = Now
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
