using FinancialCopilot.Application.FinancialData.MonthlyReportCatchUp;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Domain.Financial.MonthlyReportCatchUp;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.MonthlyReportCatchUp;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.IntegrationTests;

/// <summary>BUG-133: the catch-up's letters, stop point and stored-report check on the real tables.</summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class MonthlyReportCatchUpBug133PostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    private static readonly DateTimeOffset Published = new(2026, 11, 28, 14, 40, 58, TimeSpan.Zero);
    private static readonly JalaliReportMonth Aban = new(1405, 8);

    [SkippableFact]
    public async Task Letters_AreStoredOnce_DueInPublicationOrder_AndKeepTheirState()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var repository = new EfCoreMonthlyReportPublicationRepository(db);
        var now = Published.AddDays(9);

        Assert.Equal(new MonthlyReportCatchUpState(null, false), await repository.GetStateAsync(default));
        Assert.True(await repository.TryAddAsync(Letter(2, "غالبر", "30", Published.AddMinutes(-13), now), now, default));
        Assert.True(await repository.TryAddAsync(Letter(1, "بپیوند", "13957", Published, now), now, default));
        Assert.False(await repository.TryAddAsync(Letter(1, "بپیوند", "13957", Published, now), now, default));
        Assert.True(await repository.TryAddAsync(MonthlyReportPublication.NotFetchable(
            3, "نامعلوم", "x", null, Aban, false, Published, MonthlyReportPublicationStatus.Unresolved), now, default));

        Assert.Equal(new long[] { 1, 2 }, (await repository.GetKnownAsync([1, 2, 99], default)).Order());
        var due = await repository.GetDueAsync(now, 10, default);
        Assert.Equal(new long[] { 2, 1 }, due.Select(letter => letter.TracingNo));

        var first = due[0];
        first.RecordMiss(now, TimeSpan.FromHours(72 * 10), "no data");
        await repository.SaveAsync(first, now, default);
        db.ChangeTracker.Clear();
        Assert.Equal(new long[] { 1 }, (await repository.GetDueAsync(now, 10, default)).Select(letter => letter.TracingNo));
        var reloaded = Assert.Single(await repository.GetDueAsync(now.AddMinutes(30), 10, default), letter => letter.TracingNo == 2);
        Assert.Equal((MonthlyReportPublicationStatus.Waiting, 1, "no data"), (reloaded.Status, reloaded.Attempts, reloaded.LastError));
        Assert.Equal((2, Published.AddMinutes(-13)), await repository.GetOpenSummaryAsync(default));

        await repository.SaveStateAsync(new MonthlyReportCatchUpState("1405/09/07 18:10:58", true), now, default);
        await repository.SaveStateAsync(new MonthlyReportCatchUpState("1405/09/16 14:46:47", true), now, default);
        Assert.Equal(new MonthlyReportCatchUpState("1405/09/16 14:46:47", true), await repository.GetStateAsync(default));
    }

    [SkippableFact]
    public async Task Probe_OriginalNeedsAnAcceptedReport_CorrectionNeedsOneReceivedAfterIt()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var received = new DateTimeOffset(2026, 12, 7, 11, 22, 9, TimeSpan.Zero);
        // Aban 1405 ends 2026-11-21; output type 1 and another month must not count.
        AddReport(db, "30", new DateOnly(2026, 11, 21), outputType: 0, accepted: true, received);
        AddReport(db, "13957", new DateOnly(2026, 11, 21), outputType: 1, accepted: true, received);
        AddReport(db, "13957", new DateOnly(2026, 10, 22), outputType: 0, accepted: true, received);
        await db.SaveChangesAsync();
        var probe = new EfCoreStoredMonthlyReportProbe(db);
        var now = received;

        Assert.True(await probe.HasReportAsync(Letter(1, "غالبر", "30", Published, now), default));
        Assert.False(await probe.HasReportAsync(Letter(2, "بپیوند", "13957", Published, now), default));
        Assert.True(await probe.HasReportAsync(Letter(3, "غالبر", "30", received.AddMinutes(-6), now, correction: true), default));
        Assert.False(await probe.HasReportAsync(Letter(4, "غالبر", "30", received.AddMinutes(5), now, correction: true), default));
    }

    [SkippableFact]
    public async Task Pass_OnTheRealTables_FetchesTheMissingReport()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var now = Published.AddDays(9);
        var runner = new MonthlyReportCatchUpRunner(
            new OneLetterSource(), new EfCoreMonthlyReportPublicationRepository(db), new EligibleResolver(),
            new EfCoreStoredMonthlyReportProbe(db), new StoringFetcher(db, now),
            new MonthlyReportCatchUpOptions { Enabled = true }, new FixedTime(now));

        var first = await runner.RunAsync(default);
        var second = await runner.RunAsync(default);

        Assert.Equal((1, 1, 1), (first.LettersAdded, first.Fetched, first.FetchCalls));
        Assert.Equal((0, 0), (second.LettersAdded, second.FetchCalls));
        var row = await db.MonthlyReportPublications.AsNoTracking().SingleAsync();
        Assert.Equal(("Fetched", "13957", 1), (row.Status, row.ExternalCompanyId, row.Attempts));
        var state = await db.MonthlyReportCatchUpStates.AsNoTracking().SingleAsync();
        Assert.Equal(("1405/09/07 18:10:58", true), (state.LastPublishKey, state.InitialPassDone));
    }

    private static MonthlyReportPublication Letter(
        long tracingNo, string symbol, string company, DateTimeOffset published, DateTimeOffset now, bool correction = false) =>
        MonthlyReportPublication.Discovered(tracingNo, symbol, $"شرکت {symbol}", company, Aban, correction, published, now, TimeSpan.Zero);

    private static void AddReport(
        FinancialIngestionDbContext db, string company, DateOnly periodEnd, int outputType, bool accepted, DateTimeOffset received)
    {
        var id = Guid.NewGuid();
        db.MonthlyReports.Add(new NormalizedMonthlyReportRow
        {
            Id = id, ProviderName = ProviderSources.NoavaranCurrentApiName, ExternalCompanyId = company,
            ExternalReportId = id.ToString("N"), PeriodStart = periodEnd.AddDays(-29), PeriodEnd = periodEnd,
            SourcePayloadChecksum = id.ToString("N"), LastSynchronizedAt = received, LogicalReportKey = id.ToString("N"),
            RevisionFingerprint = id.ToString("N"), IsAccepted = accepted, RevisionStatus = accepted ? "Accepted" : "Superseded",
            ReportType = "ProductSales", OutputType = outputType
        });
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class OneLetterSource : IMonthlyActivityLetterSource
    {
        public Task<MonthlyActivityLetterPage> ListMonthlyActivityLettersAsync(int page, CancellationToken cancellationToken) =>
            Task.FromResult(new MonthlyActivityLetterPage(
                page == 1 ? [new MonthlyActivityLetter(1646908, "بپیوند", "برق و انرژی پیوند گسترپارس", Aban, false, Published, "1405/09/07 18:10:58")] : [],
                1, 0));
    }

    private sealed class EligibleResolver : IMonthlyReportCompanyResolver
    {
        public Task<MonthlyReportCompany> ResolveAsync(string symbol, CancellationToken cancellationToken) =>
            Task.FromResult(new MonthlyReportCompany(MonthlyReportCompanyResolution.Eligible, "13957"));
    }

    /// <summary>Stands in for the provider: the fetch stores the report row.</summary>
    private sealed class StoringFetcher(FinancialIngestionDbContext db, DateTimeOffset now) : IMonthlyReportFetcher
    {
        public async Task<string?> FetchAsync(string externalCompanyId, JalaliReportMonth period, CancellationToken cancellationToken)
        {
            AddReport(db, externalCompanyId, new DateOnly(2026, 11, 21), 0, true, now);
            await db.SaveChangesAsync(cancellationToken);
            return null;
        }
    }
}
