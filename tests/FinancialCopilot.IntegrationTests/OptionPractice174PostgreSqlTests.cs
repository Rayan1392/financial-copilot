using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Application.OptionPractice;
using FinancialCopilot.Domain.OptionPractice;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Options;
using FinancialCopilot.Infrastructure.OptionPractice;
using FinancialCopilot.Infrastructure.OptionPractice.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit.Abstractions;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 174 against a migrated PostgreSQL database: the user's path, the two checks over stored rows, expiry, history,
/// reset and erase, retention, what two writers at the same time may not break, and the volume of AC-13.
/// </summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class OptionPractice174PostgreSqlTests(PostgreSqlIntegrationFixture fixture, ITestOutputHelper output)
{
    private const string Symbol = "ضمخا9025";
    private static readonly DateOnly Tuesday = new(2026, 12, 1);
    private static readonly DateOnly Wednesday = new(2026, 12, 2);

    // 10:00 and 17:05 Tehran time.
    private static readonly DateTimeOffset TuesdayMorning = DateTimeOffset.Parse("2026-12-01T06:30:00Z");
    private static readonly DateTimeOffset TuesdayEvening = DateTimeOffset.Parse("2026-12-01T13:35:00Z");

    [SkippableFact]
    public async Task OnePath_StartOrderFillValue_AndARerunChangesNothing()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        var (tenant, actor) = (Guid.NewGuid(), Guid.NewGuid());

        var started = await test.UseCases(TuesdayMorning).StartAsync(tenant, actor, default);
        Assert.Equal(1_000_000_000m, started.Account.Cash.Amount);
        Assert.Equal(started.Account.Id, (await test.UseCases(TuesdayMorning).StartAsync(tenant, actor, default)).Account.Id);

        var placed = await test.UseCases(TuesdayMorning).PlaceAsync(Order(tenant, actor, "key-00001"), default);
        Assert.Equal(PracticeFailure.None, placed.Failure);
        Assert.Equal(Tuesday, placed.Order!.TradingDate);

        await test.AddRowAsync(Tuesday, ask: 140m, askDepth: 10, price: 138m, computedAt: TuesdayEvening);
        var run = await test.Run(TuesdayEvening).ExecuteAsync(Tuesday, default);
        Assert.Equal((1, 0, 1, 0), (run.AccountsProcessed, run.AccountsFailed, run.OrdersFilled, run.OrdersUnfilled));

        var view = (await test.UseCases(TuesdayEvening).GetAsync(tenant, actor, default))!;
        Assert.Empty(view.Account.PendingOrders);
        var position = Assert.Single(view.Account.OpenPositions);
        Assert.Equal((2, 280_289m, 276_000m), (position.Quantity, position.Cost.Amount, position.Value!.Value.Amount));
        Assert.Equal(1_000_000_000m - 280_289m, view.Account.Cash.Amount);
        Assert.Equal(PracticeOrderOutcome.Filled, Assert.Single(view.DecidedOrders).Outcome);
        Assert.Equal(276_000m, Assert.Single(view.Records).PositionsValue.Amount);

        var rerun = await test.Run(TuesdayEvening).ExecuteAsync(Tuesday, default);
        Assert.Equal(0, rerun.AccountsProcessed);
        await using var db = test.Practice();
        Assert.Equal(1, await db.DailyRecords.CountAsync());
        var ledger = await db.LedgerEntries.OrderBy(entry => entry.Sequence).ToListAsync();
        Assert.Equal(["Start", "Buy", "Fee"], ledger.Select(entry => entry.Kind));
        Assert.Equal(view.Account.Cash.Amount, ledger.Sum(entry => entry.Amount));
    }

    [SkippableFact]
    public async Task Order_IsIdempotentOnItsKey()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        var (tenant, actor) = (Guid.NewGuid(), Guid.NewGuid());
        Assert.Equal(PracticeFailure.NotStarted,
            (await test.UseCases(TuesdayMorning).PlaceAsync(Order(tenant, actor, "key-00001"), default)).Failure);
        await test.UseCases(TuesdayMorning).StartAsync(tenant, actor, default);

        var first = await test.UseCases(TuesdayMorning).PlaceAsync(Order(tenant, actor, "key-00001"), default);
        var again = await test.UseCases(TuesdayMorning).PlaceAsync(Order(tenant, actor, "key-00001"), default);
        var other = await test.UseCases(TuesdayMorning).PlaceAsync(Order(tenant, actor, "key-00001") with { Quantity = 5 }, default);
        var unknown = await test.UseCases(TuesdayMorning).PlaceAsync(Order(tenant, actor, "key-00002") with { ContractSymbol = "نیست" }, default);

        Assert.Equal((first.Order!.Id, true), (again.Order!.Id, again.Replayed));
        Assert.Equal(PracticeFailure.IdempotencyKeyReused, other.Failure);
        Assert.Equal(PracticeFailure.UnknownContract, unknown.Failure);
        await using var db = test.Practice();
        Assert.Equal(1, await db.Orders.CountAsync());
    }

    [SkippableFact]
    public async Task ParallelStartsAndOrders_LeaveOneAccountAndOneOrder()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        var (tenant, actor) = (Guid.NewGuid(), Guid.NewGuid());
        var starts = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => test.UseCases(TuesdayMorning).StartAsync(tenant, actor, default)));
        Assert.Single(starts.Select(view => view.Account.Id).Distinct());

        var orders = await Task.WhenAll(Enumerable.Range(0, 3).Select(async _ =>
        {
            try
            {
                return await test.UseCases(TuesdayMorning).PlaceAsync(Order(tenant, actor, "key-00001"), default);
            }
            catch (PracticeConcurrencyException)
            {
                return null;
            }
        }));
        Assert.Single(orders.OfType<PracticeOrderOutcomeView>().Select(outcome => outcome.Order!.Id).Distinct());
        await using var db = test.Practice();
        Assert.Equal((1, 1), (await db.Accounts.CountAsync(), await db.Orders.CountAsync()));
    }

    [SkippableFact]
    public async Task StaleAccount_IsNotWritten()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        var (tenant, actor) = (Guid.NewGuid(), Guid.NewGuid());
        await test.UseCases(TuesdayMorning).StartAsync(tenant, actor, default);

        await using var first = test.Practice();
        await using var second = test.Practice();
        var (a, b) = (new EfCorePracticeAccountRepository(first), new EfCorePracticeAccountRepository(second));
        var mine = (await a.FindAsync(tenant, actor, default))!;
        var theirs = (await b.FindAsync(tenant, actor, default))!;
        await a.SaveAsync(mine, default);
        await Assert.ThrowsAsync<PracticeConcurrencyException>(() => b.SaveAsync(theirs, default));
    }

    [SkippableFact]
    public async Task UnusableRows_FillNothing_AndADateSnapshottedDuringTheSessionIsNotReady()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        var (tenant, actor) = (Guid.NewGuid(), Guid.NewGuid());
        await test.UseCases(TuesdayMorning).StartAsync(tenant, actor, default);
        await test.UseCases(TuesdayMorning).PlaceAsync(Order(tenant, actor, "key-00001"), default);

        // A snapshot run by hand at 10:00: the date is not processed at all, so the evening's row is not lost.
        var row = await test.AddRowAsync(Tuesday, 140m, 10, 138m, TuesdayMorning);
        Assert.Null((await test.Run(TuesdayEvening).ExecuteAsync(Tuesday, default)).Date);

        // Computed after the next session opened (BUG-073): processed, but the row is not used.
        await test.SetComputedAtAsync(row, DateTimeOffset.Parse("2026-12-02T05:31:00Z"));
        var late = await test.Run(TuesdayEvening.AddDays(1)).ExecuteAsync(Tuesday, default);
        Assert.Equal((1, 0, 0), (late.AccountsProcessed, late.OrdersFilled, late.OrdersUnfilled));
        Assert.Single((await test.UseCases(TuesdayEvening).GetAsync(tenant, actor, default))!.Account.PendingOrders);
    }

    [SkippableFact]
    public async Task BackfilledAndHaltedRows_AreNotUsed()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        var (tenant, actor) = (Guid.NewGuid(), Guid.NewGuid());
        await test.UseCases(TuesdayMorning).StartAsync(tenant, actor, default);
        await test.UseCases(TuesdayMorning).PlaceAsync(Order(tenant, actor, "key-00001"), default);

        await test.AddRowAsync(Tuesday, 140m, 10, 138m, TuesdayEvening, source: "Backfill");
        Assert.Null((await test.Run(TuesdayEvening).ExecuteAsync(Tuesday, default)).Date);

        await test.AddRowAsync(Wednesday, 140m, 10, 138m, TuesdayEvening.AddDays(1).AddHours(3), flags: "wide_spread,contract_halted");
        var halted = await test.Run(TuesdayEvening.AddDays(1).AddHours(3)).ExecuteAsync(Wednesday, default);
        Assert.Equal((0, 1), (halted.OrdersFilled, halted.OrdersUnfilled));
    }

    [SkippableFact]
    public async Task Quote_WorksWithoutTheFigures()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        var quote = (await test.UseCases(TuesdayMorning).QuoteAsync(Symbol, default))!;
        Assert.Equal((1_400m, 1_480m, true), (quote.Quote.Contract.Strike, quote.Quote.UnderlyingPrice, quote.UnderlyingRecentlyQuoted));
        Assert.Null(quote.Figures.Delta);
    }

    [SkippableFact]
    public async Task Session_FillsFromTheStoredBook_AndLeavesAStaleOneAlone()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        var (tenant, actor) = await test.OrderedAsync();
        var sync = TuesdayMorning.AddMinutes(5);

        // Unchanged since before today: a left-over of yesterday, whatever it shows.
        await test.SetBookAsync(1m, 100, sync.AddDays(-1), new TimeOnly(12, 20));
        Assert.True((await test.Session(sync.AddSeconds(10)).ExecuteAsync(sync, default)).IsEmpty);
        // Changed today, but the underlying has no quote of today.
        await test.SetBookAsync(140m, 10, sync.AddSeconds(5), new TimeOnly(10, 4), quotedOn: Tuesday.AddDays(-1));
        Assert.True((await test.Session(sync.AddSeconds(10)).ExecuteAsync(sync, default)).IsEmpty);

        await test.SetBookAsync(140m, 10, sync.AddSeconds(5), new TimeOnly(10, 4), quotedOn: Tuesday);
        var result = await test.Session(sync.AddSeconds(10)).ExecuteAsync(sync, default);
        Assert.Equal((1, 1), (result.AccountsProcessed, result.OrdersFilled));
        Assert.True((await test.Session(sync.AddSeconds(20)).ExecuteAsync(sync, default)).IsEmpty);
        var view = (await test.UseCases(sync).GetAsync(tenant, actor, default))!;
        Assert.Equal((2, 280_289m), (view.Account.OpenPositions.Single().Quantity, view.Account.OpenPositions.Single().Cost.Amount));

        // The evening values it and fills nothing again.
        await test.AddRowAsync(Tuesday, 140m, 10, 138m, TuesdayEvening);
        var evening = await test.Run(TuesdayEvening).ExecuteAsync(Tuesday, default);
        Assert.Equal((1, 0), (evening.AccountsProcessed, evening.OrdersFilled));
        Assert.Equal(276_000m, (await test.UseCases(TuesdayEvening).GetAsync(tenant, actor, default))!.Records.Single().PositionsValue.Amount);
        var summary = await test.Summary().ExecuteAsync(default);
        Assert.Equal((1, 1, 0, 1, Tuesday, false),
            (summary.Counts.Accounts, summary.Counts.AccountsInUse, summary.Counts.PendingOrders, summary.Counts.FilledOrders,
             summary.ProcessedThrough!.Value, summary.IsBehind));
        Assert.Equal([PracticeRunKind.EndOfDay, PracticeRunKind.Session], summary.Runs.Select(run => run.Kind));
    }

    [SkippableFact]
    public async Task Session_KeepsAHaltForTheEvening()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        var (tenant, actor) = await test.OrderedAsync();
        var sync = TuesdayMorning.AddMinutes(5);
        await test.SetBookAsync(140m, 10, sync.AddSeconds(5), new TimeOnly(10, 4));
        await test.SetStateAsync(Tuesday, "I", "Prohibited");
        await test.Session(sync.AddSeconds(10)).ExecuteAsync(sync, default);
        var order = (await test.UseCases(sync).GetAsync(tenant, actor, default))!.Account.PendingOrders.Single();
        Assert.Equal((PracticeOrderOutcome.Halted, sync.AddSeconds(10)), (order.State.SessionOutcome, order.State.SessionCheckedAt!.Value));
    }

    /// <summary>Orders are judged in the order they were placed: a sell first closes the position and the buy opens another.</summary>
    [SkippableTheory]
    [InlineData(true, new[] { 0, 2 })]
    [InlineData(false, new[] { 2 })]
    public async Task SellAndBuyOfTheSameContract_OnTheSameDate_AreJudgedAsPlaced(bool sellFirst, int[] quantities)
    {
        await using var test = await Scenario.CreateAsync(fixture);
        var (tenant, actor) = await test.OrderedAsync();
        await test.AddRowAsync(Tuesday, 140m, 10, 138m, TuesdayEvening);
        await test.Run(TuesdayEvening).ExecuteAsync(Tuesday, default);

        var (morning, evening) = (TuesdayMorning.AddDays(1), TuesdayEvening.AddDays(1));
        Assert.Equal(PracticeFailure.None, (await test.UseCases(morning).PlaceAsync(
            Order(tenant, actor, "key-sell1") with { Action = PracticeOrderAction.Sell, LimitPrice = 100m }, default)).Failure);
        Assert.Equal(PracticeFailure.None, (await test.UseCases(morning.AddMinutes(sellFirst ? 1 : -1)).PlaceAsync(
            Order(tenant, actor, "key-buy-2"), default)).Failure);
        await test.AddRowAsync(Wednesday, 141m, 10, 139m, evening, bid: 137m, bidDepth: 5);
        var run = await test.Run(evening).ExecuteAsync(Wednesday, default);

        Assert.Equal((1, 0, 2), (run.AccountsProcessed, run.AccountsFailed, run.OrdersFilled));
        await using var db = test.Practice();
        var positions = await db.Positions.ToListAsync();
        Assert.Equal(quantities, positions.Select(row => row.Quantity).Order());
        Assert.Single(positions, row => row.ClosedOn is null);
        Assert.Equal((await db.Accounts.SingleAsync()).Cash, await db.LedgerEntries.SumAsync(row => row.Amount));
    }

    [SkippableFact]
    public async Task Expiry_UsesTheUnderlyingPriceOfAnotherContractsRow()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        await test.SetExpiryAsync(Wednesday);
        var (tenant, actor) = await test.OrderedAsync();
        await test.AddRowAsync(Tuesday, 140m, 10, 138m, TuesdayEvening, expiry: Wednesday);
        await test.Run(TuesdayEvening).ExecuteAsync(Tuesday, default);
        var useCases = test.UseCases(TuesdayMorning.AddDays(1));
        var position = (await useCases.GetAsync(tenant, actor, default))!.Account.OpenPositions.Single();
        var requested = await useCases.RequestExerciseAsync(tenant, actor, position.Id, false, default);
        // (1,480 − 1,400) × 2,000 minus the exercise fee of 1,400.
        Assert.Equal((PracticeFailure.None, 158_600m), (requested.Failure, requested.Estimate!.Value.Amount));

        await test.AddRowAsync(Wednesday, null, null, null, TuesdayEvening.AddDays(1), otherContract: true, underlyingPrice: 1_500m);
        var run = await test.Run(TuesdayEvening.AddDays(1)).ExecuteAsync(Wednesday, default);
        Assert.Equal((1, 1), (run.AccountsProcessed, run.Expiries));
        var view = (await test.UseCases(TuesdayEvening.AddDays(1)).GetAsync(tenant, actor, default))!;
        Assert.Equal(1_000_000_000m - 280_289m + 198_600m, view.Account.Cash.Amount);
        Assert.Empty(view.Account.OpenPositions);
        var history = (await useCases.HistoryAsync(tenant, actor, PracticeHistoryKind.Events, null, 10, default))!;
        Assert.Equal([PracticeEventKind.Exercised, PracticeEventKind.ExerciseRequested, PracticeEventKind.Opened],
            history.Events.Select(item => item.Event.Kind));
        Assert.Equal(1_500m, history.Events[0].Event.Details.UnderlyingPrice);
    }

    [SkippableFact]
    public async Task TermChange_KeepsTheCost_AndItsTermsAreReadBack()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        var (tenant, actor) = await test.OrderedAsync();
        await test.AddRowAsync(Tuesday, 140m, 10, 138m, TuesdayEvening);
        await test.Run(TuesdayEvening).ExecuteAsync(Tuesday, default);
        await test.AddRowAsync(Wednesday, null, null, 120m, TuesdayEvening.AddDays(1), strike: 1_217.5m, size: 1_150);
        await test.Run(TuesdayEvening.AddDays(1)).ExecuteAsync(Wednesday, default);

        var useCases = test.UseCases(TuesdayEvening.AddDays(1));
        var position = (await useCases.GetAsync(tenant, actor, default))!.Account.OpenPositions.Single();
        Assert.Equal((280_289m, 1_217.5m, 1_150, 276_000m),
            (position.Cost.Amount, position.Contract.Strike, position.Contract.Size, position.Value!.Value.Amount));
        var details = (await useCases.HistoryAsync(tenant, actor, PracticeHistoryKind.Events, null, 1, default))!.Events.Single().Event.Details;
        Assert.Equal((new PracticeTerms(1_400m, 1_000, Tuesday.AddDays(60)), new PracticeTerms(1_217.5m, 1_150, Tuesday.AddDays(60))),
            (details.Before, details.After));
    }

    [SkippableFact]
    public async Task History_PagesEveryItemOnce_AndOnlyTheOwnersItems()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        var (tenant, actor) = await test.OrderedAsync();
        var (_, stranger) = await test.OrderedAsync(tenant);
        for (var i = 0; i < 7; i++)
        {
            var useCases = test.UseCases(TuesdayMorning.AddMinutes(i));
            var pending = (await useCases.GetAsync(tenant, actor, default))!.Account.PendingOrders.Single();
            Assert.Equal(PracticeFailure.None, (await useCases.CancelAsync(tenant, actor, pending.Id, default)).Failure);
            await useCases.PlaceAsync(Order(tenant, actor, $"key-page-{i}"), default);
        }

        foreach (var (kind, expected) in new[] { (PracticeHistoryKind.Orders, 7), (PracticeHistoryKind.Ledger, 1) })
        {
            var (seen, cursor) = (new List<string>(), (string?)null);
            do
            {
                var page = (await test.UseCases(TuesdayMorning).HistoryAsync(tenant, actor, kind, cursor, 3, default))!;
                seen.AddRange(page.Orders.Select(order => order.Id.ToString()));
                seen.AddRange(page.Ledger.Select(entry => entry.Sequence.ToString()));
                cursor = page.Next;
            }
            while (cursor is not null);
            Assert.Equal((expected, expected), (seen.Count, seen.Distinct().Count()));
        }

        Assert.Empty((await test.UseCases(TuesdayMorning).HistoryAsync(tenant, stranger, PracticeHistoryKind.Orders, null, 50, default))!.Orders);
        // Another user's order is not found, whoever knows its id (AC-12).
        var mine = (await test.UseCases(TuesdayMorning).GetAsync(tenant, actor, default))!.Account.PendingOrders.Single();
        Assert.Equal(PracticeRejection.OrderNotFound,
            (await test.UseCases(TuesdayMorning).CancelAsync(tenant, stranger, mine.Id, default)).Rejection);
        Assert.Null(await test.UseCases(TuesdayMorning).GetAsync(Guid.NewGuid(), actor, default));
    }

    // ── Change 174 broker-style-terminal: latest prices and the trades list ──

    [SkippableFact]
    public async Task Trades_PageOnlyFilledOrders_NewestFirst_WithTheOrdersCursor()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        var (tenant, actor) = await test.OrderedAsync();
        var (_, stranger) = await test.OrderedAsync(tenant);
        // Two filled orders decided at the same moment: the cursor's identity part must keep both.
        var filled = await test.AddDecidedOrdersAsync(actor,
        [
            ("Filled", 1), ("Unfilled", 2), ("Filled", 3), ("Cancelled", 4), ("Filled", 5), ("Filled", 5), ("Unfilled", 6),
            ("Filled", 7), ("Cancelled", 8), ("Filled", 9), ("Unfilled", 10)
        ]);
        await test.AddDecidedOrdersAsync(stranger, [("Filled", 11)]);

        var (seen, cursor, pages) = (new List<Guid>(), (string?)null, 0);
        do
        {
            var page = (await test.UseCases(TuesdayEvening).HistoryAsync(tenant, actor, PracticeHistoryKind.Trades, cursor, 2, default))!;
            Assert.Equal(PracticeHistoryKind.Trades, page.Kind);
            Assert.All(page.Orders, order => Assert.Equal(PracticeOrderStatus.Filled, order.Status));
            Assert.Empty(page.Events);
            seen.AddRange(page.Orders.Select(order => order.Id));
            (cursor, pages) = (page.Next, pages + 1);
        }
        while (cursor is not null);

        Assert.Equal(filled.OrderByDescending(item => item.At).ThenByDescending(item => item.Id).Select(item => item.Id), seen);
        Assert.Equal(3, pages);
        Assert.Equal(11, (await test.UseCases(TuesdayEvening).HistoryAsync(tenant, actor, PracticeHistoryKind.Orders, null, 50, default))!.Orders.Count);
        Assert.Null(await test.UseCases(TuesdayEvening).HistoryAsync(tenant, actor, PracticeHistoryKind.Trades, "2026-12-01", 2, default));
    }

    [SkippableFact]
    public async Task Account_CarriesTheNewestTradePriceOfEachPosition_FromOneQuery()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        var (tenant, actor) = await test.OrderedAsync();
        await test.AddRowAsync(Tuesday, ask: 140m, askDepth: 10, price: 138m, computedAt: TuesdayEvening);
        await test.Run(TuesdayEvening).ExecuteAsync(Tuesday, default);
        var before = (await test.UseCases(TuesdayEvening).GetAsync(tenant, actor, default))!;
        var held = Assert.Single(before.Account.OpenPositions);
        Assert.Empty(before.LatestPrices);

        // Two sources: the newest positive price counts; a zero from a provider is no price.
        await test.AddQuoteAsync(held.Contract.InstrumentId, 151m, Tuesday, TuesdayEvening, "TsetmcWebService");
        await test.AddQuoteAsync(held.Contract.InstrumentId, 156m, Wednesday, TuesdayEvening.AddHours(17), "Sample");
        await test.AddQuoteAsync(held.Contract.InstrumentId, 0m, Wednesday, TuesdayEvening.AddHours(18), "Zero");

        var view = (await test.UseCases(TuesdayEvening.AddHours(19)).GetAsync(tenant, actor, default))!;
        Assert.Equal(new PracticeLatestPrice(156m, Wednesday), view.LatestPrices[held.Contract.InstrumentId]);

        var commands = new CommandCounter();
        var prices = await test.MarketReader(TuesdayEvening, commands)
            .ListLatestPricesAsync([held.Contract.InstrumentId, test.Other, Guid.NewGuid()], default);
        Assert.Equal([held.Contract.InstrumentId], prices.Keys);
        Assert.Equal(1, commands.Count);
    }

    [SkippableFact]
    public async Task Reset_StartsTheNextCycle_AndRetentionRemovesTheClosedOneLater()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        var (tenant, actor) = await test.OrderedAsync();
        await test.AddRowAsync(Tuesday, 140m, 10, 138m, TuesdayEvening);
        await test.Run(TuesdayEvening).ExecuteAsync(Tuesday, default);
        var reset = await test.UseCases(TuesdayEvening).ResetAsync(tenant, actor, 1, default);
        Assert.Equal((PracticeFailure.None, 2, 1_000_000_000m),
            (reset.Failure, reset.View!.Account.Cycle, reset.View.Account.Cash.Amount));
        Assert.Empty(reset.View.Records);
        Assert.Equal(2, (await test.UseCases(TuesdayEvening).ResetAsync(tenant, actor, 1, default)).View!.Account.Cycle);
        Assert.Equal(PracticeRejection.ResetTooSoon, (await test.UseCases(TuesdayEvening).ResetAsync(tenant, actor, 2, default)).Rejection);

        await using var db = test.Practice();
        var log = new EfCorePracticeRunLog(db);
        Assert.Equal(0, await log.CleanUpAsync(Tuesday.AddDays(400), 5_000, default));
        Assert.Equal(1, await db.DailyRecords.CountAsync());
        // Day 401: the daily record and the run row. Day 731: the closed cycle, with the events of its positions.
        Assert.Equal(2, await log.CleanUpAsync(Tuesday.AddDays(401), 5_000, default));
        Assert.Equal(0, await db.DailyRecords.CountAsync());
        Assert.True(await log.CleanUpAsync(Tuesday.AddDays(731), 5_000, default) > 0);
        Assert.Equal((0, 0, 0), (await db.Orders.CountAsync(), await db.Positions.CountAsync(), await db.PositionEvents.CountAsync()));
        var ledger = await db.LedgerEntries.ToListAsync();
        Assert.Equal((2, 1_000_000_000m), (Assert.Single(ledger).Cycle, ledger[0].Amount));
        Assert.Equal(0, await log.CleanUpAsync(Tuesday.AddDays(731), 5_000, default));
    }

    [SkippableFact]
    public async Task Cleanup_IsBounded()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        await using var db = test.Practice();
        var log = new EfCorePracticeRunLog(db);
        for (var i = 0; i < 5; i++)
            await log.AddAsync(new PracticeRun(
                PracticeRunKind.Session, Tuesday, TuesdayMorning.AddMinutes(i), TuesdayMorning.AddMinutes(i), 0, 0, 0, 0, 0, 0, false), default);
        Assert.Equal(2, await log.CleanUpAsync(Tuesday.AddDays(500), 2, default));
        Assert.Equal(3, await log.CleanUpAsync(Tuesday.AddDays(500), 10, default));
    }

    [SkippableFact]
    public async Task Erase_LeavesNothingOfTheUser_AndEverythingOfTheOthers()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        var (tenant, actor) = await test.OrderedAsync();
        var (_, other) = await test.OrderedAsync(tenant);
        await test.AddRowAsync(Tuesday, 140m, 10, 138m, TuesdayEvening);
        await test.Run(TuesdayEvening).ExecuteAsync(Tuesday, default);
        await test.UseCases(TuesdayEvening).EraseAsync(tenant, actor, default);
        await test.UseCases(TuesdayEvening).EraseAsync(tenant, actor, default);

        Assert.Null(await test.UseCases(TuesdayEvening).GetAsync(tenant, actor, default));
        Assert.Single((await test.UseCases(TuesdayEvening).GetAsync(tenant, other, default))!.Account.OpenPositions);
        await using var db = test.Practice();
        Assert.Equal((1, 1, 1, 1, 1, 3),
            (await db.Accounts.CountAsync(), await db.Orders.CountAsync(), await db.Positions.CountAsync(),
             await db.PositionEvents.CountAsync(), await db.DailyRecords.CountAsync(), await db.LedgerEntries.CountAsync()));
        Assert.Equal(1_000_000_000m, (await test.UseCases(TuesdayEvening).StartAsync(tenant, actor, default)).Account.Cash.Amount);
    }

    [SkippableFact]
    public async Task Erase_WhileAWriterHoldsTheAccount_BringsNothingBack()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        var (tenant, actor) = await test.OrderedAsync();
        await using var db = test.Practice();
        var repository = new EfCorePracticeAccountRepository(db);
        var account = (await repository.FindAsync(tenant, actor, default))!;
        account.ProcessEndOfDay(
            new PracticeDay(Tuesday, new Dictionary<Guid, PracticeDayQuote>(), new Dictionary<Guid, decimal>()), Fees,
            new PracticeMoment(TuesdayEvening, Tuesday, new TimeOnly(17, 5)));
        await test.UseCases(TuesdayEvening).EraseAsync(tenant, actor, default);
        await Assert.ThrowsAsync<PracticeConcurrencyException>(() => repository.SaveAsync(account, default));
        Assert.Equal((0, 0), (await db.Accounts.CountAsync(), await db.DailyRecords.CountAsync()));
    }

    [SkippableFact]
    public async Task ParallelRunsAndCancels_DecideEveryOrderOnce()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        var users = new List<(Guid Tenant, Guid Actor, Guid Order)>();
        for (var i = 0; i < 12; i++)
        {
            var (tenant, actor) = await test.OrderedAsync();
            users.Add((tenant, actor, (await test.UseCases(TuesdayMorning).GetAsync(tenant, actor, default))!.Account.PendingOrders.Single().Id));
        }

        await test.AddRowAsync(Tuesday, 140m, 10, 138m, TuesdayEvening);
        var runs = Enumerable.Range(0, 3).Select(_ => Task.Run(() => test.Run(TuesdayEvening).ExecuteAsync(Tuesday, default)));
        // The cancels use a clock before the cut-off: only the version decides who comes first.
        var cancels = users.Select(user => Task.Run(async () =>
        {
            try
            {
                await test.UseCases(TuesdayMorning).CancelAsync(user.Tenant, user.Actor, user.Order, default);
            }
            catch (PracticeConcurrencyException)
            {
                // The user is asked to try again.
            }
        }));
        await Task.WhenAll(runs.Concat<Task>(cancels));
        await test.Run(TuesdayEvening).ExecuteAsync(Tuesday, default);

        await using var db = test.Practice();
        Assert.Equal(0, await db.Orders.CountAsync(row => row.Status == "Pending"));
        var filled = await db.Orders.CountAsync(row => row.Status == "Filled");
        Assert.Equal((12, filled, filled * 3 + (12 - filled)),
            (await db.Orders.CountAsync(), await db.Positions.CountAsync(), await db.LedgerEntries.CountAsync()));
        foreach (var account in await db.Accounts.ToListAsync())
        {
            Assert.Equal(account.Cash, await db.LedgerEntries.Where(row => row.AccountId == account.Id).SumAsync(row => row.Amount));
            Assert.Equal(0m, account.Reserved);
        }
    }

    [SkippableFact]
    public async Task TwoOrdersForTheSameCash_OnlyOneIsAccepted()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        var (tenant, actor) = (Guid.NewGuid(), Guid.NewGuid());
        await test.UseCases(TuesdayMorning).StartAsync(tenant, actor, default);
        var outcomes = await Task.WhenAll(Enumerable.Range(0, 2).Select(index => Task.Run(() =>
            test.UseCases(TuesdayMorning).PlaceAsync(
                Order(tenant, actor, $"key-cash-{index}") with { Quantity = 1_000, LimitPrice = 900m }, default))));
        Assert.Single(outcomes, outcome => outcome.Failure == PracticeFailure.None);
        await using var db = test.Practice();
        var account = await db.Accounts.SingleAsync();
        Assert.True(account.Reserved <= account.Cash);
        Assert.Equal(1, await db.Orders.CountAsync());
    }

    [SkippableFact]
    public async Task Volume_TwoThousandAccountsWithFivePositions_AreProcessedInTwoMinutes()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        await test.FillAsync(2_000, 5);
        var result = await test.Run(TuesdayEvening).ExecuteAsync(Tuesday, default);
        output.WriteLine($"{result.AccountsProcessed} accounts in {result.Duration.TotalSeconds:0.0} s");
        Assert.Equal((2_000, 0, false), (result.AccountsProcessed, result.AccountsFailed, result.TimedOut));
        Assert.True(result.Duration < TimeSpan.FromMinutes(2), result.Duration.ToString());
        Assert.Equal(0, (await test.Run(TuesdayEvening).ExecuteAsync(Tuesday, default)).AccountsProcessed);
    }

    [SkippableFact]
    public async Task Database_RefusesAReserveAboveTheCash()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        await using var db = test.Practice();
        db.Accounts.Add(new PracticeAccountRow
        {
            Id = Guid.NewGuid(), TenantId = Guid.NewGuid(), ActorId = Guid.NewGuid(), Cycle = 1, Cash = 10, Reserved = 11, StartedAt = TuesdayMorning
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [SkippableFact]
    public async Task Migration_GoesUpAndDown_AndMatchesTheModel()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        await using var db = test.Practice();
        Assert.False(db.Database.HasPendingModelChanges());
        await db.GetService<IMigrator>().MigrateAsync(Migration.InitialDatabase);
        Assert.Empty(await db.Database.SqlQueryRaw<string>(
            "SELECT tablename AS \"Value\" FROM pg_tables WHERE tablename LIKE 'Practice%'").ToListAsync());
        await db.Database.MigrateAsync();
        Assert.Equal(0, await db.Accounts.CountAsync());
    }

    [SkippableFact]
    public async Task WholePath_OverHttp_FromTheStartToTheValuedPosition()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        using var factory = new Factory(test.ConnectionString, TuesdayMorning);
        using var user = Client(factory, dataAdmin: false);
        using var admin = Client(factory, dataAdmin: true);
        const string me = "/api/v1/option-practice/me";

        Assert.Equal(HttpStatusCode.NotFound, (await user.GetAsync(me)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await user.PostAsync(me + "/account", null)).StatusCode);
        var quote = await user.GetFromJsonAsync<JsonElement>(me + "/quote?contract=" + Uri.EscapeDataString(Symbol));
        Assert.Equal((1_400m, 1_000, "call", "2026-12-01"),
            (quote.GetProperty("strike").GetDecimal(), quote.GetProperty("contractSize").GetInt32(),
             quote.GetProperty("side").GetString(), quote.GetProperty("orderTradingDate").GetString()));

        using var placed = await user.PostAsJsonAsync(me + "/orders",
            new { action = "buy", contractSymbol = Symbol, quantity = 2, limitPrice = 150, reason = "آزمایش", idempotencyKey = "http-key-1" });
        Assert.Equal(HttpStatusCode.Created, placed.StatusCode);
        var pending = await user.GetFromJsonAsync<JsonElement>(me);
        Assert.Equal((300_309m, "2026-12-01", "pending"),
            (pending.GetProperty("reserved").GetDecimal(),
             pending.GetProperty("pendingOrders")[0].GetProperty("tradingDate").GetString(),
             pending.GetProperty("pendingOrders")[0].GetProperty("status").GetString()));

        await test.AddRowAsync(Tuesday, 140m, 10, 138m, TuesdayEvening);
        using var run = await admin.PostAsync("/api/v1/admin/option-practice/end-of-day?date=2026-12-01", null);
        Assert.Equal(HttpStatusCode.OK, run.StatusCode);

        var done = await user.GetFromJsonAsync<JsonElement>(me);
        var position = done.GetProperty("positions")[0];
        Assert.Equal((2, 280_289m, 138m, "2026-12-01", 276_000m),
            (position.GetProperty("quantity").GetInt32(), position.GetProperty("cost").GetDecimal(),
             position.GetProperty("lastPrice").GetDecimal(), position.GetProperty("lastPriceDate").GetString(),
             position.GetProperty("value").GetDecimal()));
        Assert.Equal(("filled", 140m, 289m),
            (done.GetProperty("decidedOrders")[0].GetProperty("outcome").GetString(),
             done.GetProperty("decidedOrders")[0].GetProperty("fillPrice").GetDecimal(),
             done.GetProperty("decidedOrders")[0].GetProperty("fee").GetDecimal()));
        Assert.Equal((0m, 1_000_000_000m - 280_289m, 276_000m, "2026-12-01"),
            (done.GetProperty("reserved").GetDecimal(), done.GetProperty("cash").GetDecimal(),
             done.GetProperty("positionsValue").GetDecimal(), done.GetProperty("lastProcessedDate").GetString()));
        Assert.Equal((JsonValueKind.Null, JsonValueKind.Null),
            (position.GetProperty("latestPrice").ValueKind, position.GetProperty("latestTradingDate").ValueKind));

        // Change 174 broker-style-terminal: the newest trade price beside the end-of-day value, and the trades list.
        await test.AddQuoteAsync(test.Call, 152m, Tuesday, TuesdayEvening, "TsetmcWebService");
        var latest = (await user.GetFromJsonAsync<JsonElement>(me)).GetProperty("positions")[0];
        Assert.Equal((152m, "2026-12-01"),
            (latest.GetProperty("latestPrice").GetDecimal(), latest.GetProperty("latestTradingDate").GetString()));
        Assert.Equal(0.00103m, (await user.GetFromJsonAsync<JsonElement>(me)).GetProperty("tradeFeeRate").GetDecimal());
        var trades = await user.GetFromJsonAsync<JsonElement>(me + "/history?kind=trades");
        Assert.Equal(("trades", "filled"),
            (trades.GetProperty("kind").GetString(),
             Assert.Single(trades.GetProperty("orders").EnumerateArray()).GetProperty("outcome").GetString()));
    }

    private static HttpClient Client(Factory factory, bool dataAdmin)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", factory.CreateWebAppToken(includeTenant: true, dataAdmin: dataAdmin));
        return client;
    }

    /// <summary>The real API over the test database; only the clock and the switch are set by the test.</summary>
    private sealed class Factory(string connectionString, DateTimeOffset now) : AuthenticationApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<OptionPracticeOptions>();
                services.AddSingleton(new OptionPracticeOptions { Enabled = true });
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(new FixedTimeProvider(now));
                services.RemoveAll<DbContextOptions<OptionPracticeDbContext>>();
                services.AddDbContext<OptionPracticeDbContext>(options => options.UseNpgsql(connectionString));
                services.RemoveAll<DbContextOptions<FinancialIngestionDbContext>>();
                services.AddDbContext<FinancialIngestionDbContext>(options => options.UseNpgsql(connectionString));
            });
        }
    }

    // ── Change 174 broker-style-terminal: the chain over stored rows ─────────

    [SkippableFact]
    public async Task Chain_ReadsBothSidesWithTheirSessionPrices_AndTheSuggestedUnderlying()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        await test.SeedChainAsync();
        var reader = test.MarketReader(TuesdayEvening);

        // Stored with the Arabic Kaf, asked for with the Persian one.
        var other = await reader.GetChainAsync("کاوه", null, default);
        Assert.NotNull(other);
        Assert.Equal("كاوه", other.UnderlyingSymbol);

        var chain = await reader.GetChainAsync("اخابر", null, default);
        Assert.NotNull(chain);
        Assert.Equal((1_480m, Tuesday, Tuesday.AddDays(60)), (chain.UnderlyingPrice, chain.UnderlyingTradingDate, chain.Expiry));
        Assert.Equal(new PracticeSessionPrices(Tuesday, 1_480m, 1_470m, 1_400m), chain.UnderlyingSession);

        var call = Assert.Single(chain.Contracts, contract => contract.Side == PracticeOptionSide.Call);
        Assert.Equal((Symbol, 1_400m, 1_000, 100L), (call.Symbol, call.Strike, call.Size, call.OpenInterest));
        // The daily row wins over an intraday row of the same session.
        Assert.Equal(new PracticeSessionPrices(Tuesday, 150m, 148m, 140m), call.Session);
        Assert.Equal(new PracticeLevel(139m, 4, 141m, 6), call.Level);

        var put = Assert.Single(chain.Contracts, contract => contract.Side == PracticeOptionSide.Put);
        Assert.Equal("طمخاي9025", put.Symbol);
        // Only intraday rows: the newest one; a price the provider stored as 0 is unknown.
        Assert.Equal(new PracticeSessionPrices(Tuesday, 60m, null, 50m), put.Session);
        Assert.Equal(new PracticeLevel(null, null, null, null), put.Level);

        Assert.Null(await reader.GetChainAsync("ناشناخته", null, default));
        var unlisted = await reader.GetChainAsync("اخابر", Tuesday.AddDays(61), default);
        Assert.NotNull(unlisted);
        Assert.Empty(unlisted.Contracts);

        var underlyings = await reader.ListUnderlyingsAsync(default);
        Assert.Equal(["اخابر", "كاوه"], underlyings.Symbols.Order(StringComparer.Ordinal));
        // «خودرو» traded the most, but its only contract has expired.
        Assert.Equal("كاوه", underlyings.Suggested);
        // The company's name, trimmed, else the instrument's; only listed symbols.
        Assert.Equal(
            new Dictionary<string, string> { ["اخابر"] = "مخابرات ایران", ["كاوه"] = "فولاد کاوه جنوب کیش" },
            underlyings.Names);
    }

    [SkippableFact]
    public async Task Chain_ThroughTheApi_IsComputedOnceForEveryUser()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        await test.SeedChainAsync();
        using var factory = new Factory(test.ConnectionString, TuesdayEvening);
        using var first = Client(factory, dataAdmin: false);
        using var second = Client(factory, dataAdmin: false);

        var one = await first.GetFromJsonAsync<JsonElement>("/api/v1/option-practice/me/chain?underlying=" + Uri.EscapeDataString("اخابر"));
        var two = await second.GetFromJsonAsync<JsonElement>("/api/v1/option-practice/me/chain?underlying=" + Uri.EscapeDataString("اخابر"));

        Assert.Equal(one.GetProperty("computedAt").GetString(), two.GetProperty("computedAt").GetString());
        Assert.Equal(1_400m, one.GetProperty("atTheMoneyStrike").GetDecimal());
        var row = Assert.Single(one.GetProperty("rows").EnumerateArray());
        Assert.Equal((Symbol, "طمخاي9025"), (row.GetProperty("call").GetProperty("symbol").GetString(),
            row.GetProperty("put").GetProperty("symbol").GetString()));
        Assert.Equal(7.14m, row.GetProperty("call").GetProperty("lastChangePercent").GetDecimal());
        Assert.Equal(5.71m, one.GetProperty("underlyingChangePercent").GetDecimal());
    }

    /// <summary>
    /// Task 1.5 on synthetic volume: one expiry of 401 contracts, each with 60 intraday and 20 daily rows, read four times
    /// over pooled connections as in production, after ANALYZE. The first read compiles the queries. Prints the cost; the
    /// bound is loose so a busy machine does not fail it.
    /// </summary>
    [SkippableFact]
    public async Task Chain_OfALargeUnderlying_IsReadWithinASecond()
    {
        await using var test = await Scenario.CreateAsync(fixture);
        await test.SeedLargeChainAsync(contracts: 400, intradayRows: 60, dailyRows: 20);
        var timings = new List<double>();
        var reader = test.PooledMarketReader(TuesdayEvening);
        for (var run = 0; run < 4; run++)
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            var chain = await reader.GetChainAsync("اخابر", Tuesday.AddDays(60), default);
            timings.Add(System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            Assert.Equal(401, chain!.Contracts.Count);
            Assert.All(chain.Contracts.Where(contract => contract.Symbol.StartsWith("ضحجم", StringComparison.Ordinal)),
                contract => Assert.NotNull(contract.Session));
        }

        output.WriteLine($"Chain of 401 contracts: {string.Join(", ", timings.Select(ms => $"{ms:0} ms"))}");
        Assert.True(timings.Skip(1).Min() < 1_000, $"Too slow: {string.Join(", ", timings)}");
    }

    private static PlacePracticeOrderCommand Order(Guid tenant, Guid actor, string key) =>
        new(tenant, actor, PracticeOrderAction.Buy, Symbol, 2, 150m, "انتظار رشد تا سررسید", key);

    private sealed class Scenario : IAsyncDisposable
    {
        private readonly PostgreSqlTestDatabase _database;
        private readonly List<DbContext> _contexts = [];
        private Guid _underlying;
        private Guid _call;
        private Guid _other;

        private Scenario(PostgreSqlTestDatabase database) => _database = database;

        public static async Task<Scenario> CreateAsync(PostgreSqlIntegrationFixture fixture)
        {
            var scenario = new Scenario(await fixture.CreateDatabaseAsync());
            await using (var practice = scenario.Practice()) await practice.Database.MigrateAsync();
            await using var db = scenario._database.CreateContext();
            scenario._underlying = AddInstrument(db, 1001, "اخابر", "IRO1MKBT0001");
            scenario._call = AddInstrument(db, 2001, Symbol, "IRO9MKBT0A01");
            scenario._other = AddInstrument(db, 2002, "ضمخا9026", "IRO9MKBT0B01");
            db.LatestMarketQuotes.Add(new LatestMarketQuoteRow
            {
                Id = Guid.NewGuid(), ProviderName = "TsetmcWebService", TradingInstrumentId = scenario._underlying, LatestPrice = 1_480m,
                SourceKind = "intraday", TradingDate = Tuesday, AsOf = TuesdayMorning
            });
            db.OptionContracts.Add(new OptionContractRow
            {
                Id = Guid.NewGuid(), TradingInstrumentId = scenario._call, UnderlyingInstrumentId = scenario._underlying, Side = "Call",
                StrikePrice = 1_400m, ExpiryDate = Tuesday.AddDays(60), BeginDate = Tuesday.AddDays(-60), ContractSize = 1000,
                OpenInterest = 100, PreviousOpenInterest = 90, OpenInterestObservedAt = TuesdayMorning, FirstSeenAt = TuesdayMorning,
                LastSynchronizedAt = TuesdayMorning
            });
            await db.SaveChangesAsync();
            return scenario;
        }

        /// <summary>A new user who placed the usual order on Tuesday morning.</summary>
        public async Task<(Guid Tenant, Guid Actor)> OrderedAsync(Guid? tenantId = null)
        {
            var (tenant, actor) = (tenantId ?? Guid.NewGuid(), Guid.NewGuid());
            await UseCases(TuesdayMorning).StartAsync(tenant, actor, default);
            Assert.Equal(PracticeFailure.None, (await UseCases(TuesdayMorning).PlaceAsync(Order(tenant, actor, "key-00001"), default)).Failure);
            return (tenant, actor);
        }

        public string ConnectionString => _database.ConnectionString;

        /// <summary>Pooled, as in production: the fixture opens a new connection per query, which would be all AC-13 measures.</summary>
        public OptionPracticeDbContext Practice() =>
            new(new DbContextOptionsBuilder<OptionPracticeDbContext>()
                .UseNpgsql(new NpgsqlConnectionStringBuilder(_database.ConnectionString) { Pooling = true, MaxPoolSize = 20 }.ConnectionString)
                .Options);

        public OptionPracticeUseCases UseCases(DateTimeOffset now)
        {
            var clock = new FixedTimeProvider(now);
            return new OptionPracticeUseCases(
                new EfCorePracticeAccountRepository(Track(Practice())), Market(clock), Options, new OptionAnswersOptions(), clock);
        }

        public OptionPracticeOptions Options { get; } = new() { Enabled = true, EndOfDayEnabled = true, SessionFillEnabled = true };

        public RunPracticeSessionCheckUseCase Session(DateTimeOffset now)
        {
            var (clock, db) = (new FixedTimeProvider(now), Track(Practice()));
            return new RunPracticeSessionCheckUseCase(
                new EfCorePracticeAccountRepository(db), Market(clock), new EfCorePracticeRunLog(db), new OptionAnswersOptions(), clock);
        }

        public GetPracticeAdminSummaryUseCase Summary() =>
            new(new EfCorePracticeRunLog(Track(Practice())), Market(TimeProvider.System), Options);

        public RunPracticeEndOfDayUseCase Run(DateTimeOffset now)
        {
            var (clock, db) = (new FixedTimeProvider(now), Track(Practice()));
            return new RunPracticeEndOfDayUseCase(
                new EfCorePracticeAccountRepository(db), Market(clock), new EfCorePracticeRunLog(db), new OptionAnswersOptions(), clock);
        }

        public async Task<Guid> AddRowAsync(
            DateOnly date, decimal? ask, long? askDepth, decimal? price, DateTimeOffset computedAt, string source = "EndOfDay", string flags = "",
            decimal? bid = null, long? bidDepth = null, decimal strike = 1_400m, int size = 1_000, DateOnly? expiry = null,
            bool otherContract = false, decimal underlyingPrice = 1_480m)
        {
            await using var db = _database.CreateContext();
            var row = new OptionDailyAnalyticsRow
            {
                Id = Guid.NewGuid(), TradingInstrumentId = otherContract ? _other : _call, UnderlyingInstrumentId = _underlying,
                TradingDate = date, Side = "Call", StrikePrice = strike, ContractSize = size, ExpiryDate = expiry ?? Tuesday.AddDays(60),
                UnderlyingPrice = underlyingPrice, Bid = bid, BidDepth = bidDepth,
                PriceBasisKind = price is null ? "none" : "mid", Price = price, Ask = ask, AskDepth = askDepth, Flags = flags,
                ModelVersion = 1, Source = source, ComputedAt = computedAt
            };
            db.OptionDailyAnalytics.Add(row);
            await db.SaveChangesAsync();
            return row.Id;
        }

        public async Task SetComputedAtAsync(Guid row, DateTimeOffset computedAt)
        {
            await using var db = _database.CreateContext();
            await db.OptionDailyAnalytics.Where(item => item.Id == row)
                .ExecuteUpdateAsync(update => update.SetProperty(item => item.ComputedAt, computedAt));
        }

        public async Task SetBookAsync(decimal? ask, long? askDepth, DateTimeOffset observedAt, TimeOnly providerTime, DateOnly? quotedOn = null)
        {
            await using var db = _database.CreateContext();
            await db.OptionOrderBookLevels.Where(row => row.TradingInstrumentId == _call).ExecuteDeleteAsync();
            db.OptionOrderBookLevels.Add(new OptionOrderBookLevelRow
            {
                TradingInstrumentId = _call, Level = 1, AskPrice = ask, AskVolume = askDepth, ObservedAt = observedAt, ProviderTime = providerTime
            });
            await db.SaveChangesAsync();
            if (quotedOn is { } date)
                await db.LatestMarketQuotes.ExecuteUpdateAsync(update => update.SetProperty(row => row.TradingDate, date));
        }

        public async Task SetExpiryAsync(DateOnly expiry)
        {
            await using var db = _database.CreateContext();
            await db.OptionContracts.ExecuteUpdateAsync(update => update.SetProperty(row => row.ExpiryDate, expiry));
        }

        public async Task SetStateAsync(DateOnly date, string code, string status)
        {
            await using var db = _database.CreateContext();
            db.InstrumentTradingStates.Add(new InstrumentTradingStateRow
            {
                Id = Guid.NewGuid(), TradingInstrumentId = _call, TradingDate = date, StatusCode = code, Status = status
            });
            await db.SaveChangesAsync();
        }

        /// <summary>Accounts in bulk: a position in each of <paramref name="contracts"/> and one row of each for the date.</summary>
        public async Task FillAsync(int accounts, int contracts)
        {
            await using var market = _database.CreateContext();
            var ids = Enumerable.Range(0, contracts).Select(index => AddInstrument(market, 3000 + index, "ضحجم" + index, $"IRO9VOL{index:00000}")).ToArray();
            market.OptionDailyAnalytics.AddRange(ids.Select(id => new OptionDailyAnalyticsRow
            {
                Id = Guid.NewGuid(), TradingInstrumentId = id, UnderlyingInstrumentId = _underlying, TradingDate = Tuesday, Side = "Call",
                StrikePrice = 1_400m, ContractSize = 1_000, ExpiryDate = Tuesday.AddDays(60), UnderlyingPrice = 1_480m, PriceBasisKind = "mid",
                Price = 138m, Ask = 140m, AskDepth = 10, Flags = "", ModelVersion = 1, Source = "EndOfDay", ComputedAt = TuesdayEvening
            }));
            await market.SaveChangesAsync();
            var repository = new EfCorePracticeAccountRepository(Track(Practice()));
            var moment = new PracticeMoment(TuesdayMorning.AddDays(-1), Tuesday.AddDays(-1), new TimeOnly(10, 0));
            for (var i = 0; i < accounts; i++)
            {
                var account = PracticeAccount.Start(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new Rial(1_000_000_000m), moment);
                var bought = ids.Select((id, index) => new PracticeContract(
                    id, "ضحجم" + index, _underlying, "اخابر", false, PracticeOptionSide.Call, 1_400m, 1_000, Tuesday.AddDays(60))).ToArray();
                foreach (var contract in bought)
                    account.PlaceBuy(contract, 1, 150m, null, Guid.NewGuid().ToString("N"), moment.Date, Fees, moment);
                account.ProcessEndOfDay(
                    new PracticeDay(moment.Date, bought.ToDictionary(contract => contract.InstrumentId, contract => new PracticeDayQuote(
                        contract.InstrumentId, moment.Date, 1_400m, 1_000, contract.Expiry, 130m, new PracticeLevel(null, null, 131m, 5), false, true)),
                        new Dictionary<Guid, decimal>()),
                    Fees, moment);
                await repository.SaveAsync(account, default);
            }
        }

        public EfCorePracticeMarketReader MarketReader(DateTimeOffset now) => Market(new FixedTimeProvider(now));

        public Guid Call => _call;
        public Guid Other => _other;

        /// <summary>A reader whose queries are counted.</summary>
        public EfCorePracticeMarketReader MarketReader(DateTimeOffset now, CommandCounter commands)
        {
            var db = Track(new FinancialIngestionDbContext(new DbContextOptionsBuilder<FinancialIngestionDbContext>()
                .UseNpgsql(_database.ConnectionString).AddInterceptors(commands).Options));
            var clock = new FixedTimeProvider(now);
            return new EfCorePracticeMarketReader(
                db, new EfCoreOptionChainReader(db, clock), new NoFigures(), new NoChainFigures(), new EfCoreInstrumentTradingStateReader(db),
                NullLogger<EfCorePracticeMarketReader>.Instance);
        }

        public async Task AddQuoteAsync(Guid instrument, decimal price, DateOnly date, DateTimeOffset asOf, string provider)
        {
            await using var db = _database.CreateContext();
            db.LatestMarketQuotes.Add(new LatestMarketQuoteRow
            {
                Id = Guid.NewGuid(), ProviderName = provider, TradingInstrumentId = instrument, LatestPrice = price,
                SourceKind = "intraday", TradingDate = date, AsOf = asOf
            });
            await db.SaveChangesAsync();
        }

        /// <summary>
        /// Decided orders written as rows, copies of the actor's first order, decided <c>Minute</c> minutes after Tuesday
        /// evening; returns the filled ones.
        /// </summary>
        public async Task<IReadOnlyList<(Guid Id, DateTimeOffset At)>> AddDecidedOrdersAsync(
            Guid actor, (string Status, int Minute)[] orders)
        {
            await using var db = Practice();
            var account = await db.Accounts.SingleAsync(row => row.ActorId == actor);
            var template = await db.Orders.AsNoTracking().OrderBy(row => row.CreatedAt).FirstAsync(row => row.AccountId == account.Id);
            var filled = new List<(Guid, DateTimeOffset)>();
            foreach (var (status, minute) in orders)
            {
                var row = (PracticeOrderRow)db.Entry(template).CurrentValues.ToObject();
                var at = TuesdayEvening.AddMinutes(minute);
                row.Id = Guid.NewGuid();
                row.IdempotencyKey = "decided-" + row.Id.ToString("N");
                row.Status = status;
                row.Outcome = status == "Unfilled" ? nameof(PracticeOrderOutcome.NoSeller) : status;
                row.Reserve = 0m;
                (row.DecidedAt, row.DecidedOn) = (at, Tuesday);
                (row.FillPrice, row.Fee) = status == "Filled" ? (140m, 280m) : ((decimal?)null, (decimal?)null);
                db.Orders.Add(row);
                if (status == "Filled") filled.Add((row.Id, at));
            }

            await db.SaveChangesAsync();
            return filled;
        }

        /// <summary>Over pooled connections, as in production: the fixture opens a new connection per query.</summary>
        public EfCorePracticeMarketReader PooledMarketReader(DateTimeOffset now)
        {
            var db = Track(new FinancialIngestionDbContext(new DbContextOptionsBuilder<FinancialIngestionDbContext>()
                .UseNpgsql(new NpgsqlConnectionStringBuilder(_database.ConnectionString) { Pooling = true, MaxPoolSize = 20 }.ConnectionString)
                .Options));
            var clock = new FixedTimeProvider(now);
            return new EfCorePracticeMarketReader(
                db, new EfCoreOptionChainReader(db, clock), new NoFigures(), new NoChainFigures(), new EfCoreInstrumentTradingStateReader(db),
                NullLogger<EfCorePracticeMarketReader>.Instance);
        }

        /// <summary>Contracts of the usual underlying and expiry with a quote, a level and session rows of past days.</summary>
        public async Task SeedLargeChainAsync(int contracts, int intradayRows, int dailyRows)
        {
            await using var db = _database.CreateContext();
            db.ChangeTracker.AutoDetectChangesEnabled = false;
            for (var index = 0; index < contracts; index++)
            {
                var id = AddInstrument(db, 5000 + index, "ضحجم" + index, $"IRO9BIG{index:00000}");
                db.OptionContracts.Add(new OptionContractRow
                {
                    Id = Guid.NewGuid(), TradingInstrumentId = id, UnderlyingInstrumentId = _underlying, Side = index % 2 == 0 ? "Call" : "Put",
                    StrikePrice = 1_000m + 10 * (index / 2), ExpiryDate = Tuesday.AddDays(60), BeginDate = Tuesday.AddDays(-60),
                    ContractSize = 1000, OpenInterest = index, PreviousOpenInterest = index, OpenInterestObservedAt = TuesdayMorning,
                    FirstSeenAt = TuesdayMorning, LastSynchronizedAt = TuesdayMorning
                });
                db.LatestMarketQuotes.Add(new LatestMarketQuoteRow
                {
                    Id = Guid.NewGuid(), ProviderName = "TsetmcWebService", TradingInstrumentId = id, LatestPrice = 100m + index,
                    SourceKind = "intraday", TradingDate = Tuesday, AsOf = TuesdayMorning
                });
                db.OptionOrderBookLevels.Add(new OptionOrderBookLevelRow
                {
                    TradingInstrumentId = id, Level = 1, BidPrice = 99m, BidVolume = 5, AskPrice = 101m, AskVolume = 5,
                    ObservedAt = TuesdayMorning, ProviderTime = new TimeOnly(10, 0)
                });
                for (var row = 0; row < intradayRows; row++)
                    db.IntradayTradeSnapshots.Add(new IntradayTradeSnapshotRow
                    {
                        Id = Guid.NewGuid(), ProviderName = "TsetmcWebService", ExternalSnapshotId = Guid.NewGuid(), TradingInstrumentId = id,
                        TradingDate = Tuesday.AddDays(-(row / 6)), LastTradedPrice = 100m, ClosingPrice = 99m, PriceYesterday = 95m,
                        ReceivedAt = TuesdayMorning.AddDays(-(row / 6)).AddMinutes(-(row % 6) * 10)
                    });
                for (var row = 1; row <= dailyRows; row++)
                    db.DailyInstrumentTrades.Add(new DailyInstrumentTradeRow
                    {
                        Id = Guid.NewGuid(), ProviderName = "TsetmcWebService", ExternalTradeId = Guid.NewGuid(), TradingInstrumentId = id,
                        TradingDate = Tuesday.AddDays(-row), LastTradedPrice = 100m, ClosingPrice = 99m, PriceYesterday = 95m,
                        SourceInsertedAt = TuesdayEvening.AddDays(-row)
                    });
            }

            db.ChangeTracker.DetectChanges();
            await db.SaveChangesAsync();
            // As a production database: the planner has statistics of the tables.
            await db.Database.ExecuteSqlRawAsync("ANALYZE");
        }

        /// <summary>
        /// A put beside the usual call, session rows of both and of the underlying, and two more underlyings with option
        /// trade values: «كاوه» (Arabic Kaf, listed) and «خودرو» (the largest value, its only contract expired).
        /// </summary>
        public async Task SeedChainAsync()
        {
            await using var db = _database.CreateContext();
            var put = AddInstrument(db, 2003, "طمخاي9025", "IRO9MKBT0C01");
            var kaveh = AddInstrument(db, 1002, "كاوه", "IRO1KAVH0001");
            var kavehCall = AddInstrument(db, 2004, "ضكاوه9025", "IRO9KAVH0A01");
            var khodro = AddInstrument(db, 1003, "خودرو", "IRO1IKCO0001");
            var khodroCall = AddInstrument(db, 2005, "ضخود9001", "IRO9IKCO0A01");
            db.OptionContracts.AddRange(
                Contract(put, _underlying, "Put", Tuesday.AddDays(60)),
                Contract(kavehCall, kaveh, "Call", Tuesday.AddDays(30)),
                Contract(khodroCall, khodro, "Call", Tuesday.AddDays(-1)));
            db.LatestMarketQuotes.AddRange(
                Quote(_call, 150m), Quote(put, 60m), Quote(kaveh, 900m));
            db.DailyInstrumentTrades.AddRange(
                Daily(_underlying, 1_480m, 1_470m, 1_400m),
                Daily(_call, 150m, 148m, 140m));
            db.IntradayTradeSnapshots.AddRange(
                Intraday(_call, 151m, 149m, 140m, TuesdayMorning.AddHours(1)),
                Intraday(put, 55m, 54m, 50m, TuesdayMorning),
                Intraday(put, 60m, 0m, 50m, TuesdayMorning.AddHours(1)));
            db.OptionOrderBookLevels.Add(new OptionOrderBookLevelRow
            {
                TradingInstrumentId = _call, Level = 1, BidPrice = 139m, BidVolume = 4, AskPrice = 141m, AskVolume = 6,
                ObservedAt = TuesdayMorning, ProviderTime = new TimeOnly(10, 0)
            });
            db.OptionDailyAnalytics.AddRange(
                Snapshot(_call, _underlying, 1_000_000m), Snapshot(kavehCall, kaveh, 5_000_000m), Snapshot(khodroCall, khodro, 9_000_000m));
            // Names for the search: «اخابر» through its company, «كاوه» only
            // through its instrument, «خودرو» through a company whose option has expired.
            var telecom = new NormalizedCompanyRow
            {
                Id = Guid.NewGuid(), ProviderName = "Change174Test", ExternalCompanyId = "change174-telecom",
                Name = " مخابرات ایران ", TseSymbol = "اخابر", LastSynchronizedAt = TuesdayMorning
            };
            db.Companies.Add(telecom);
            db.TradingInstruments.Local.Single(row => row.Id == kaveh).Name = "فولاد کاوه جنوب کیش";
            await db.SaveChangesAsync();
            await db.TradingInstruments.Where(row => row.Id == _underlying)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.NormalizedCompanyId, telecom.Id));

            static OptionContractRow Contract(Guid id, Guid underlying, string side, DateOnly expiry) => new()
            {
                Id = Guid.NewGuid(), TradingInstrumentId = id, UnderlyingInstrumentId = underlying, Side = side, StrikePrice = 1_400m,
                ExpiryDate = expiry, BeginDate = Tuesday.AddDays(-60), ContractSize = 1000, OpenInterest = 50, PreviousOpenInterest = 40,
                OpenInterestObservedAt = TuesdayMorning, FirstSeenAt = TuesdayMorning, LastSynchronizedAt = TuesdayMorning
            };

            static LatestMarketQuoteRow Quote(Guid id, decimal price) => new()
            {
                Id = Guid.NewGuid(), ProviderName = "TsetmcWebService", TradingInstrumentId = id, LatestPrice = price,
                SourceKind = "intraday", TradingDate = Tuesday, AsOf = TuesdayMorning
            };

            static DailyInstrumentTradeRow Daily(Guid id, decimal last, decimal closing, decimal yesterday) => new()
            {
                Id = Guid.NewGuid(), ProviderName = "TsetmcWebService", ExternalTradeId = Guid.NewGuid(), TradingInstrumentId = id,
                TradingDate = Tuesday, LastTradedPrice = last, ClosingPrice = closing, PriceYesterday = yesterday,
                SourceInsertedAt = TuesdayEvening
            };

            static IntradayTradeSnapshotRow Intraday(Guid id, decimal last, decimal closing, decimal yesterday, DateTimeOffset received) => new()
            {
                Id = Guid.NewGuid(), ProviderName = "TsetmcWebService", ExternalSnapshotId = Guid.NewGuid(), TradingInstrumentId = id,
                TradingDate = Tuesday, LastTradedPrice = last, ClosingPrice = closing, PriceYesterday = yesterday, ReceivedAt = received
            };

            static OptionDailyAnalyticsRow Snapshot(Guid contract, Guid underlying, decimal tradeValue) => new()
            {
                Id = Guid.NewGuid(), TradingInstrumentId = contract, UnderlyingInstrumentId = underlying, TradingDate = Tuesday, Side = "Call",
                StrikePrice = 1_400m, ContractSize = 1_000, ExpiryDate = Tuesday.AddDays(60), UnderlyingPrice = 1_480m, PriceBasisKind = "none",
                TradeValue = tradeValue, Flags = "", ModelVersion = 1, Source = "EndOfDay", ComputedAt = TuesdayEvening
            };
        }

        public async ValueTask DisposeAsync()
        {
            foreach (var context in _contexts) await context.DisposeAsync();
            await _database.DisposeAsync();
        }

        private EfCorePracticeMarketReader Market(TimeProvider clock)
        {
            var db = Track(_database.CreateContext());
            return new EfCorePracticeMarketReader(
                db, new EfCoreOptionChainReader(db, clock), new NoFigures(), new NoChainFigures(), new EfCoreInstrumentTradingStateReader(db),
                NullLogger<EfCorePracticeMarketReader>.Instance);
        }

        private TContext Track<TContext>(TContext context) where TContext : DbContext
        {
            lock (_contexts) _contexts.Add(context);
            return context;
        }

        private static Guid AddInstrument(FinancialIngestionDbContext db, long code, string symbol, string isin)
        {
            var row = new TradingInstrumentRow
            {
                Id = Guid.NewGuid(), ProviderName = "TsetmcWebService", ExternalInstrumentId = Guid.NewGuid(), InstrumentCode = code,
                Symbol = symbol, InstrumentIsin = isin, IsActive = true, LastSynchronizedAt = TuesdayMorning
            };
            db.TradingInstruments.Add(row);
            return row.Id;
        }
    }

    private static readonly PracticeFees Fees = new(0.001m, 0.0005m, 0.005m);

    /// <summary>Counts the commands a context sends.</summary>
    private sealed class CommandCounter : DbCommandInterceptor
    {
        private int _count;
        public int Count => Volatile.Read(ref _count);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _count);
            return ValueTask.FromResult(result);
        }
    }

    private sealed class NoFigures : IOptionContractAnalyticsUseCase
    {
        public Task<OptionContractAnalysisOutcome> ExecuteAsync(OptionContractAnalysisQuery query, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The figures fail; the order form must not.");
    }

    private sealed class NoChainFigures : IOptionChainAnalyticsUseCase
    {
        public Task<OptionChainAnalysisOutcome> ExecuteAsync(OptionChainAnalysisQuery query, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The figures fail; the chain must not.");
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
