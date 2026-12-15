using FinancialCopilot.Application.FinancialData.Technical.Bars;
using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Infrastructure.Financial.Technical;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 199 phase 1 C1–C3 against a migrated PostgreSQL database: every snapshot store query (SQLite unit tests do
/// not prove PostgreSQL translation, BUG-152), the filtered unique indexes and the supersede order.
/// </summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class TechnicalSnapshot199PostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    private const long Code = 46348559193224090;
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 18, 0, 0, TimeSpan.Zero);

    [SkippableFact]
    public async Task Snapshots_signals_and_runs_round_trip_on_postgresql()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var store = new EfCoreTechnicalSnapshotStore(db);

        var built = TechnicalSnapshotBuilder.Build(Input(0), true, 0, new TechnicalSnapshotSettings());
        foreach (var snapshot in built.Snapshots)
            Assert.Equal(SnapshotWriteOutcome.Written, await store.SaveAsync(snapshot, Now, CancellationToken.None));
        foreach (var snapshot in built.Snapshots)
            Assert.Equal(SnapshotWriteOutcome.Unchanged, await store.SaveAsync(snapshot, Now, CancellationToken.None));
        foreach (var snapshot in TechnicalSnapshotBuilder.Build(Input(5), true, 0, new TechnicalSnapshotSettings()).Snapshots)
            Assert.Equal(SnapshotWriteOutcome.Written, await store.SaveAsync(snapshot, Now.AddHours(1), CancellationToken.None));

        var current = await store.ListCurrentAsync(Code, 10, CancellationToken.None);
        Assert.Equal(2, current.Count);
        Assert.All(current, row => Assert.Equal(2, row.Generation));
        Assert.Equal(4, await db.TechnicalDailySnapshots.CountAsync());

        Assert.NotEmpty(built.Signals);
        var inserted = await store.SaveSignalsAsync(Code, built.Signals, Now, CancellationToken.None);
        Assert.Equal(built.Signals.Count, inserted);
        Assert.Equal(0, await store.SaveSignalsAsync(Code, built.Signals, Now, CancellationToken.None));
        var changed = built.Signals.Select(signal => signal with { Failed = !signal.Failed }).ToList();
        Assert.Equal(changed.Count, await store.SaveSignalsAsync(Code, changed, Now.AddHours(1), CancellationToken.None));
        Assert.Equal(changed.Count, await db.TechnicalSignals.CountAsync(row => row.SupersededAt == null));

        var runId = await store.StartRunAsync(new DateOnly(2026, 12, 14), "nightly", 1, Now, CancellationToken.None);
        await store.FinishRunAsync(runId, new TechnicalSnapshotRunCounts(1, 0, 0, 0, inserted, []), null, Now.AddMinutes(1), CancellationToken.None);
        var run = Assert.Single(await store.ListRunsAsync(5, CancellationToken.None));
        Assert.Equal("Completed", run.Status);

        // BUG-155: the admin trigger carries the actor id and history days (52 chars); varchar(32) rejected it on prod.
        const string adminTrigger = "admin:86ad7abb-206c-4e43-b6d2-06c5c3f3884d:history60";
        var adminRun = await store.StartRunAsync(new DateOnly(2026, 12, 15), adminTrigger, 1, Now.AddHours(2), CancellationToken.None);
        Assert.Equal(adminTrigger, (await db.TechnicalSnapshotRuns.SingleAsync(row => row.Id == adminRun)).Trigger);
    }

    /// <summary>300 weekday bars of a slow wave; <paramref name="lastBump"/> changes the newest close.</summary>
    private static TechnicalInput Input(decimal lastBump)
    {
        var bars = new List<AdjustedDailyBar>();
        var day = new DateOnly(2025, 6, 7);
        for (var i = 0; i < 300; day = day.AddDays(1))
        {
            if (day.DayOfWeek is DayOfWeek.Thursday or DayOfWeek.Friday)
                continue;
            var close = Math.Round(1000m + 150m * (decimal)Math.Sin(i / 12.0) + i, 0) + (i == 299 ? lastBump : 0);
            bars.Add(TechnicalInputReader.ToBar(new AdjustedDailyBarView(day, 1, close - 3, close + 8, close - 9, close, close, 10_000, 1m,
                close - 3, close + 8, close - 9, close, close, 10_000, "None", "None")));
            i++;
        }

        return new TechnicalInput(Code, bars, [], []);
    }
}
