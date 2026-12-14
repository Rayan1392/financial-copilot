using FinancialCopilot.Application.FinancialData.Ime;
using FinancialCopilot.Domain.Financial.Ime;
using FinancialCopilot.Infrastructure.Financial.Ime;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 205 Slice A: the IME response parser against a real day (fixture), and the one importer, producer
/// administration and backfill over SQLite.
/// </summary>
public sealed class Ime205ImportTests : IAsyncLifetime
{
    private static readonly DateOnly Day = new(2026, 12, 13); // 1405/09/22
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);

    private SqliteConnection _connection = null!;
    private FinancialIngestionDbContext _db = null!;
    private Guid _companyId;

    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        await _connection.OpenAsync();
        _db = new FinancialIngestionDbContext(new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseSqlite(_connection)
            .ReplaceService<IModelCustomizer, SqliteComparableDateTimeOffsetModelCustomizer>().Options);
        await _db.Database.EnsureCreatedAsync();
        _companyId = Guid.NewGuid();
        _db.Companies.Add(new NormalizedCompanyRow
        {
            Id = _companyId,
            ProviderName = "NoavaranAmin",
            ExternalCompanyId = "1001",
            Name = "پتروشیمی شازند",
            CompanySymbol = "شاراک",
            TseSymbol = "شاراک",
            LogicalVendor = "NoavaranAmin",
            SourceMode = "Api",
            LastSynchronizedAt = Now
        });
        await _db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private static byte[] Fixture() =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Ime", "day-1405-09-22-sample.json"));

    /// <summary>SQLite cannot order by DateTimeOffset; PostgreSQL in production needs no conversion.</summary>
    private sealed class SqliteComparableDateTimeOffsetModelCustomizer(ModelCustomizerDependencies dependencies)
        : ModelCustomizer(dependencies)
    {
        public override void Customize(ModelBuilder modelBuilder, DbContext context)
        {
            base.Customize(modelBuilder, context);
            foreach (var property in modelBuilder.Model.GetEntityTypes()
                         .SelectMany(entity => entity.GetProperties())
                         .Where(property => property.ClrType == typeof(DateTimeOffset) || property.ClrType == typeof(DateTimeOffset?)))
                property.SetValueConverter(new DateTimeOffsetToBinaryConverter());
        }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeSource(Func<ImeDateRange, ImeFetchResult> respond) : IImeTradeSource
    {
        public List<ImeDateRange> Calls { get; } = [];

        public Task<ImeFetchResult> FetchAsync(ImeDateRange range, CancellationToken cancellationToken)
        {
            Calls.Add(range);
            return Task.FromResult(respond(range));
        }
    }

    private static ImeFetchResult FixtureResult()
    {
        var raw = Fixture();
        var (rows, error) = ImeTradeHttpSource.Parse(raw);
        return new ImeFetchResult(rows is not null, 1, 200, TimeSpan.FromSeconds(1), raw, rows, error);
    }

    private static ImeFetchResult Failure() => new(false, 3, 503, TimeSpan.FromSeconds(3), null, null, "HTTP 503");

    private ImportImeTradesUseCase Importer(IImeTradeSource source) =>
        new(source, new EfCoreImeTradeStore(_db), new EfCoreImeProducerRepository(_db), new FixedTime(Now));

    private ImeProducerAdministration Administration() =>
        new(new EfCoreImeProducerRepository(_db), new EfCoreImeTradeStore(_db), new EfCoreImeCompanyDirectory(_db), new FixedTime(Now));

    [Fact]
    public void Parser_reads_every_row_and_field_of_the_fixture()
    {
        var (rows, error) = ImeTradeHttpSource.Parse(Fixture());
        Assert.Null(error);
        Assert.Equal(13, rows!.Count);

        var meafg = rows.Single(row => row.Symbol == "SHPC-MEAFG-00");
        Assert.Equal(5.6m, meafg.Quantity);
        Assert.Equal(12440993.6m, meafg.TotalPrice);
        Assert.Equal("نقدی (مچینگ)", meafg.ContractType);
        Assert.Equal("1405/09/22", meafg.Date);

        var unsold = rows.First(row => row.Symbol == "NIMI-PELL-00");
        Assert.Equal(0m, unsold.Quantity);
        Assert.Null(unsold.Price);
        Assert.False(string.IsNullOrEmpty(rows.Single(row => row.Symbol == "EHS-OAIOC-00").SettlementDate));
    }

    [Fact]
    public void Parser_reports_a_malformed_body_instead_of_throwing()
    {
        var (rows, error) = ImeTradeHttpSource.Parse("{\"d\":\"not json\"}"u8.ToArray());
        Assert.Null(rows);
        Assert.NotNull(error);
    }

    [Fact]
    public void Request_body_uses_shamsi_dates()
    {
        var body = ImeTradeHttpSource.BuildBody(new ImeDateRange(Day, Day));
        Assert.Contains("1405/09/22", body, StringComparison.Ordinal);
        Assert.Contains("Language:8", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Import_stores_every_valid_row_once_and_discovers_producers()
    {
        var importer = Importer(new FakeSource(_ => FixtureResult()));
        var range = new ImeDateRange(Day, Day);

        var first = await importer.ExecuteAsync(range, ImeImportKind.Admin, "admin", CancellationToken.None);
        Assert.Equal(ImeImportStatus.Succeeded, first.Status);
        Assert.Equal(13, first.Counts.RowsReceived);
        Assert.Equal(13, first.Counts.RowsInserted);
        Assert.Equal(0, first.Counts.MappedRows);
        Assert.Equal(13, await _db.ImeTrades.CountAsync());
        Assert.Equal(3, await _db.ImeTrades.CountAsync(trade => trade.ProducerCode == "SHPC"));
        Assert.True(await _db.ImeTrades.AnyAsync(trade => trade.Quantity == 0), "Unsold offers are kept.");
        Assert.Equal(8, await _db.ImeProducers.CountAsync()); // NIMI IMID SND SMO SHPC EHS AGHP IALC

        var again = await importer.ExecuteAsync(range, ImeImportKind.ScheduledMorning, "schedule", CancellationToken.None);
        Assert.Equal(0, again.Counts.RowsInserted);
        Assert.Equal(13, again.Counts.RowsExisting);
        Assert.Equal(13, await _db.ImeTrades.CountAsync());
        Assert.Equal(2, await _db.ImeImportRequests.CountAsync(request => request.Status == "Succeeded"));
    }

    [Fact]
    public async Task Failed_fetch_is_recorded_and_stores_nothing()
    {
        var result = await Importer(new FakeSource(_ => Failure())).ExecuteAsync(new ImeDateRange(Day, Day), ImeImportKind.ScheduledAfternoon, "schedule", CancellationToken.None);
        Assert.Equal(ImeImportStatus.Failed, result.Status);
        Assert.Equal(0, await _db.ImeTrades.CountAsync());
        var request = await _db.ImeImportRequests.SingleAsync();
        Assert.Equal("Failed", request.Status);
    }

    [Fact]
    public async Task Mapping_links_past_trades_and_a_name_conflict_holds_back_the_new_ones()
    {
        var importer = Importer(new FakeSource(_ => FixtureResult()));
        await importer.ExecuteAsync(new ImeDateRange(Day, Day), ImeImportKind.Admin, "admin", CancellationToken.None);
        var shazand = await _db.ImeProducers.SingleAsync(producer => producer.ProducerCode == "SHPC");

        var mapped = await Administration().MapAsync(shazand.Id, _companyId, "admin", CancellationToken.None);
        Assert.Equal(ImeAdminOutcome.Done, mapped.Outcome);
        Assert.Equal(3, mapped.ReResolvedTrades);
        _db.ChangeTracker.Clear();
        Assert.Equal(3, await _db.ImeTrades.CountAsync(trade => trade.ResolvedCompanyId == _companyId));

        // Next day: the same code arrives with another producer name.
        var nextDay = Day.AddDays(1);
        var renamed = new FakeSource(_ =>
        {
            var result = FixtureResult();
            var rows = result.Rows!.Where(row => row.Symbol!.StartsWith("SHPC", StringComparison.Ordinal))
                .Select(row => row with { Date = "1405/09/23", ProducerName = "شرکت تازه" }).ToList();
            return result with { Rows = rows };
        });
        var conflict = await Importer(renamed).ExecuteAsync(new ImeDateRange(nextDay, nextDay), ImeImportKind.Admin, "admin", CancellationToken.None);
        Assert.Equal(1, conflict.Counts.NewConflicts);
        Assert.Equal(3, conflict.Counts.ConflictRows);
        _db.ChangeTracker.Clear();
        Assert.Equal(0, await _db.ImeTrades.CountAsync(trade => trade.TradeDate == nextDay && trade.ResolvedCompanyId != null));
        // Trades seen under the accepted name stay linked; only the new name's trades wait for the review.
        Assert.Equal(3, await _db.ImeTrades.CountAsync(trade => trade.ResolvedCompanyId == _companyId));

        var blocked = await Administration().MapAsync(shazand.Id, _companyId, "admin", CancellationToken.None);
        Assert.NotEqual(ImeAdminOutcome.Done, blocked.Outcome);

        var reviewed = await Administration().ReviewConflictAsync(shazand.Id, ImeConflictDecision.SameProducer, null, "admin", CancellationToken.None);
        Assert.Equal(ImeAdminOutcome.Done, reviewed.Outcome);
        _db.ChangeTracker.Clear();
        Assert.Equal(6, await _db.ImeTrades.CountAsync(trade => trade.ResolvedCompanyId == _companyId));
    }

    [Fact]
    public async Task Backfill_reads_months_newest_first_retries_and_finishes()
    {
        var failOnce = true;
        var source = new FakeSource(range =>
        {
            if (ImeShamsiDate.YearMonthOf(range.From) == 140507 && failOnce)
            {
                failOnce = false;
                return Failure();
            }

            return new ImeFetchResult(true, 1, 200, TimeSpan.Zero, "{\"d\":\"[]\"}"u8.ToArray(), [], null);
        });
        var settings = new ImeBackfillSettings(140507, 3, TimeSpan.Zero, []);
        var service = new ImeBackfillService(new EfCoreImeBackfillStore(_db), Importer(source), settings, new FixedTime(Now));

        Assert.Equal(ImeBackfillStartOutcome.Invalid, (await service.StartAsync(140509, "admin", CancellationToken.None)).Outcome);
        Assert.Equal(ImeBackfillStartOutcome.Invalid, (await service.StartAsync(140506, "admin", CancellationToken.None)).Outcome);
        var started = await service.StartAsync(null, "admin", CancellationToken.None);
        Assert.Equal(ImeBackfillStartOutcome.Started, started.Outcome);
        Assert.Equal(140508, started.Run!.FromYearMonth);
        Assert.Equal(ImeBackfillStartOutcome.AlreadyRunning, (await service.StartAsync(null, "admin", CancellationToken.None)).Outcome);

        var steps = new List<ImeBackfillStep>();
        for (var i = 0; i < 6 && (steps.Count == 0 || steps[^1] != ImeBackfillStep.Finished); i++)
            steps.Add(await service.StepAsync(CancellationToken.None));

        Assert.Equal(ImeBackfillStep.Finished, steps[^1]);
        Assert.Equal([140508, 140507, 140507], source.Calls.Select(range => ImeShamsiDate.YearMonthOf(range.From)));
        _db.ChangeTracker.Clear();
        var run = await _db.ImeBackfillRuns.SingleAsync();
        Assert.Equal("Completed", run.Status);
        Assert.Equal(ImeBackfillStep.Idle, await service.StepAsync(CancellationToken.None));
    }

    [Fact]
    public async Task A_new_backfill_run_retries_months_an_earlier_run_gave_up_on()
    {
        var failing = true;
        var source = new FakeSource(_ => failing
            ? Failure()
            : new ImeFetchResult(true, 1, 200, TimeSpan.Zero, "{\"d\":\"[]\"}"u8.ToArray(), [], null));
        var service = new ImeBackfillService(new EfCoreImeBackfillStore(_db), Importer(source),
            new ImeBackfillSettings(140508, 2, TimeSpan.Zero, []), new FixedTime(Now));

        await service.StartAsync(null, "admin", CancellationToken.None);
        for (var i = 0; i < 4; i++) await service.StepAsync(CancellationToken.None);
        _db.ChangeTracker.Clear();
        Assert.Equal("Failed", (await _db.ImeBackfillRuns.SingleAsync()).Status);

        failing = false;
        Assert.Equal(ImeBackfillStartOutcome.Started, (await service.StartAsync(null, "admin", CancellationToken.None)).Outcome);
        Assert.Equal(ImeBackfillStep.Progressed, await service.StepAsync(CancellationToken.None));
        Assert.Equal(ImeBackfillStep.Finished, await service.StepAsync(CancellationToken.None));
        _db.ChangeTracker.Clear();
        Assert.Equal("Done", (await _db.ImeBackfillMonths.SingleAsync()).Status);
        Assert.Equal(3, source.Calls.Count);
    }
}
