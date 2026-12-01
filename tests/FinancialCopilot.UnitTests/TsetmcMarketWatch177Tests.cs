using System.Net;
using System.Text;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Tsetmc.MarketWatch;
using FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc;
using FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc.MarketWatch;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 177, slice 1: parser, client, session cursor, share count and shadow comparison of the TSETMC market
/// watch. The provider is never called; the trimmed answers in the spec's evidence folder are the fixtures.
/// </summary>
public sealed class TsetmcMarketWatch177Tests
{
    // Tuesday 2026-12-01, 10:00 Tehran.
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-01T06:30:00Z");
    private static readonly DateOnly Today = new(2026, 12, 1);
    private static readonly TimeSpan Reinit = TimeSpan.FromSeconds(120);
    private static readonly TimeSpan FullEvery = TimeSpan.FromSeconds(600);
    private const string Provider = "TsetmcWebService";

    // ── Parser ───────────────────────────────────────────────────────────────

    [Fact]
    public void Parser_ReadsTheFullSample()
    {
        var answer = TsetmcMarketWatchParser.Parse(Evidence("market-watch-init.sample.txt"), MarketWatchReadKind.Full, 20).Answer;

        Assert.NotNull(answer);
        Assert.Equal((25, 0, 25, 16611802562L, 0),
            (answer.Instruments.Count, answer.PriceChanges.Count, answer.Levels.Count, answer.RefId, answer.RowsSkipped));
        var first = answer.Instruments[0];
        Assert.Equal((70160331666811226L, "IRO9AHRM0G51", "ضهرم9024", 60425m, 3, 500000m, 1m, 1000m, 311),
            (first.InsCode, first.Isin, first.Symbol, first.Yesterday, first.Flow, first.UpperLimit, first.LowerLimit, first.Quantity, first.TypeCode));
        Assert.Equal(new MarketWatchPriceRow(70160331666811226L, new TimeOnly(12, 29, 51), 53220, 59518, 60224, 90, 292, 17379184000, 53220, 63200),
            first.Price);
        Assert.True(first.IsDerivativeContract);
        Assert.Equal("اختیارخ اهرم-46000-1405/09/25", first.Name); // Arabic Ye of the provider becomes Persian
        Assert.Equal(new MarketWatchBookLevel(36366853986603L, 1, 2, 1, 641, 889, 10, 224), answer.Levels[2]);
    }

    [Fact]
    public void Parser_ReadsTheDeltaSample()
    {
        var answer = TsetmcMarketWatchParser.Parse(Evidence("market-watch-plus.sample.txt"), MarketWatchReadKind.Delta, 2000).Answer;

        Assert.NotNull(answer);
        Assert.Equal((0, 25, 25, 16611806891L), (answer.Instruments.Count, answer.PriceChanges.Count, answer.Levels.Count, answer.RefId));
        Assert.Equal(new MarketWatchPriceRow(15420554853151242L, new TimeOnly(17, 48, 39), 15085, 15085, 15085, 1251, 435413748, 6568326589715, 15085, 15086),
            answer.PriceChanges[0]);
        Assert.Equal(174839, answer.PriceChanges[0].TimeAsNumber);
    }

    [Fact]
    public void Parser_ReadsTheDateOfOneInstrument()
    {
        var date = TsetmcMarketWatchParser.ParseInstrumentDate(Evidence("market-watch-one-instrument.sample.txt"));

        Assert.Equal(new MarketWatchInstrumentDate(46348559193224090L, Today, new TimeOnly(15, 17, 38)), date);
        Assert.Null(TsetmcMarketWatchParser.ParseInstrumentDate("46348559193224090,IRO1FOLD0001,x,y,2026-12-01,151738"));
        Assert.Null(TsetmcMarketWatchParser.ParseInstrumentDate(""));
    }

    [Fact]
    public void Parser_RefusesAnAnswerThatIsCutOrChanged()
    {
        var full = Evidence("market-watch-init.sample.txt");
        var sections = full.Split('@');

        Assert.Contains("sections", Refusal(full[..(full.Length / 2)]));                       // cut in the price section
        Assert.Contains("sections", Refusal(string.Join('@', sections.Take(4))));              // refid section missing
        Assert.Contains("refid", Refusal(string.Join('@', sections.Take(4).Append("abc"))));
        Assert.Contains("refid", Refusal(string.Join('@', sections.Take(4).Append(""))));
        Assert.Contains("fewer than", TsetmcMarketWatchParser.Parse(full, MarketWatchReadKind.Full, 2000).Refusal);
        Assert.Contains("empty", Refusal("  "));

        static string Refusal(string text) => TsetmcMarketWatchParser.Parse(text, MarketWatchReadKind.Full, 1).Refusal ?? "";
    }

    [Fact]
    public void Parser_SkipsSingleBadRows_AndRefusesWhenTheyAreMany()
    {
        var good = Enumerable.Range(1, 300).Select(code => PriceRow(code)).ToList();
        var oneBad = Answer(good.Append("9001,12,13"), []);                                     // wrong field count
        var implausible = Answer(good.Append(PriceRow(9002, min: 200, max: 100)), []);          // pmin above pmax
        var outsideBand = Answer(good.Append(PriceRow(9003, min: 50, max: 100, lower: 90, upper: 110)), []);
        var manyBad = Answer(good.Take(10).Concat(Enumerable.Repeat("x,y", 5)), []);

        Assert.Equal((300, 1), Counts(oneBad));
        Assert.Equal((300, 1), Counts(implausible));
        Assert.Equal((300, 1), Counts(outsideBand));
        Assert.Contains("unreadable", TsetmcMarketWatchParser.Parse(manyBad, MarketWatchReadKind.Full, 1).Refusal);

        static (int Instruments, int Skipped) Counts(string text)
        {
            var answer = TsetmcMarketWatchParser.Parse(text, MarketWatchReadKind.Full, 1).Answer!;
            return (answer.Instruments.Count, answer.RowsSkipped);
        }
    }

    [Fact]
    public void Translation_BuildsTheRecordsTheSyncServicesPersist()
    {
        var price = new MarketWatchPriceRow(7, new TimeOnly(10, 0, 5), 100, 104, 105, 12, 3000, 312000, 99, 106);
        var instrument = new MarketWatchInstrumentRow(7, "IRO1TEST0001", "تست", "تست", 101, 1, 108, 94, 1_000_000, 300, price);

        Assert.Equal(
            new TsetmcIntradayTradeRecord(7, Today, new TimeOnly(10, 0, 5), 12, 3000, 312000, 104, 105, 4, 99, 106, 100, 101),
            MarketWatchTranslation.ToIntradayTrade(price, 101, Today));
        Assert.Equal(
            new TsetmcBestLimitRecord(7, 2, 50, 3, 104, 105, 4, 60, new TimeOnly(10, 0)),
            MarketWatchTranslation.ToBestLimit(new MarketWatchBookLevel(7, 2, 4, 3, 104, 105, 50, 60), new TimeOnly(10, 0)));
        Assert.Equal(new TsetmcPriceBandRecord(7, Today, new TimeOnly(10, 0, 5), 108, 94), MarketWatchTranslation.ToPriceBand(instrument, Today));
    }

    // ── Client ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task Client_AsksTheThreeAddresses()
    {
        var handler = new FakeHandler(_ => Text("answer"));
        var client = Client(handler);

        Assert.Equal("answer", await client.GetFullAsync(default));
        await client.GetChangesAsync(174830, 16611802550, default);
        await client.GetInstrumentAsync(46348559193224090, default);

        Assert.Equal(
            [
                "https://example.test/data/MarketWatchInit.aspx?h=0&r=0",
                "https://example.test/data/MarketWatchPlus.aspx?h=174830&r=16611802550",
                "https://example.test/data/MarketWatchPlus.aspx?i=46348559193224090"
            ],
            handler.Urls);
    }

    [Fact]
    public async Task Client_FailsOnStatusSizeTimeoutAndTransport()
    {
        var status = await Assert.ThrowsAsync<MarketWatchCallException>(() =>
            Client(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden))).GetFullAsync(default));
        var size = await Assert.ThrowsAsync<MarketWatchCallException>(() =>
            Client(new FakeHandler(_ => Text(new string('x', 2000))), maxBytes: 1000).GetFullAsync(default));
        var timeout = await Assert.ThrowsAsync<MarketWatchCallException>(() =>
            Client(new FakeHandler(_ => Text("late")) { Delay = TimeSpan.FromSeconds(5) }, timeoutSeconds: 1).GetFullAsync(default));
        var transport = await Assert.ThrowsAsync<MarketWatchCallException>(() =>
            Client(new FakeHandler(_ => throw new HttpRequestException("no route"))).GetFullAsync(default));

        Assert.Contains("403", status.Message);
        Assert.Contains("larger", size.Message);
        Assert.Contains("within 1 seconds", timeout.Message);
        Assert.Contains("no route", transport.Message);
    }

    [Fact]
    public async Task Client_LetsTheCallersCancellationThrough()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Client(new FakeHandler(_ => Text("x")) { Delay = TimeSpan.FromSeconds(5) }).GetFullAsync(cancelled.Token));
    }

    // ── Session cursor ───────────────────────────────────────────────────────

    [Fact]
    public void Cursor_AsksForAFullReadForEachOfItsCauses()
    {
        var state = new MarketWatchSessionState();
        Assert.Equal(MarketWatchReadKind.Full, state.NextRead(Now, Today, Reinit, FullEvery));          // nothing read yet

        state.AcceptFull(FullAnswer(Instrument(1, 100000), Instrument(2, 100007)), Today, Today, Now, TimeSpan.Zero);
        Assert.Equal(MarketWatchReadKind.Delta, state.NextRead(Now.AddSeconds(10), Today, Reinit, FullEvery));
        Assert.Equal(MarketWatchReadKind.Full, state.NextRead(Now.AddSeconds(121), Today, Reinit, FullEvery));   // cursor too old
        Assert.Equal(MarketWatchReadKind.Full, state.NextRead(Now.AddSeconds(10), Today.AddDays(1), Reinit, FullEvery)); // new day

        state.AcceptDelta(DeltaAnswer(1, []), Now.AddSeconds(590), TimeSpan.Zero);
        Assert.Equal(MarketWatchReadKind.Delta, state.NextRead(Now.AddSeconds(599), Today, Reinit, FullEvery));
        Assert.Equal(MarketWatchReadKind.Full, state.NextRead(Now.AddSeconds(600), Today, Reinit, FullEvery));   // full-read interval

        state.MarkFailed();
        Assert.Equal(MarketWatchReadKind.Full, state.NextRead(Now.AddSeconds(591), Today, Reinit, FullEvery));   // after a failure
    }

    [Fact]
    public void Cursor_IsRoundedAndOnlyMovesForward()
    {
        var state = new MarketWatchSessionState();
        state.AcceptFull(FullAnswer(Instrument(1, 100000), Instrument(2, 100007)) with { RefId = 16611802562 }, Today, Today, Now, TimeSpan.Zero);
        Assert.Equal((100005, 16611802550L), state.Cursor);

        var unknown = state.AcceptDelta(
            DeltaAnswer(0, [Price(1, 100019), Price(99, 235959)]), Now.AddSeconds(10), TimeSpan.Zero);   // refid 0: nothing newer

        Assert.Equal(1, unknown);                                   // instrument 99 is not known and does not move the cursor
        Assert.Equal((100015, 16611802550L), state.Cursor);
        Assert.Equal(new TimeOnly(10, 0, 19), state.Snapshot().Instruments.Single(row => row.InsCode == 1).Price.Time);

        state.MarkFailed();
        Assert.Equal((100015, 16611802550L), state.Cursor);         // a failure leaves the cursor where it was
    }

    [Fact]
    public void Cursor_StopsForTheDayWhenTheProvidersDateIsNotToday()
    {
        var state = new MarketWatchSessionState();
        state.AcceptFull(FullAnswer(Instrument(1, 100000)), Today.AddDays(-1), Today, Now, TimeSpan.Zero);

        Assert.Null(state.NextRead(Now.AddSeconds(10), Today, Reinit, FullEvery));
        Assert.Equal(MarketWatchReadKind.Full, state.NextRead(Now.AddDays(1), Today.AddDays(1), Reinit, FullEvery));
        Assert.Equal(Today.AddDays(-1), state.Snapshot().ProviderDate);
    }

    // ── Session ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task Session_ReadsFullThenDelta_AndStampsTheSyncState()
    {
        await using var db = CreateDb();
        var feed = new FakeFeed { Full = Answer([PriceRow(1, time: 100000), PriceRow(2, time: 100007)], [], refId: 1000) };
        var state = new MarketWatchSessionState();
        var clock = new MovingClock(Now);

        var first = await Session(db, feed, state, clock).ReadAsync(false, default);
        clock.Advance(TimeSpan.FromSeconds(10));
        var second = await Session(db, feed, state, clock).ReadAsync(false, default);

        Assert.Equal((MarketWatchReadOutcome.Accepted, MarketWatchReadKind.Full, 2, Today, true),
            (first.Outcome, first.Kind, first.Instruments, first.ProviderDate!.Value, first.IsProviderDateToday));
        Assert.Equal((MarketWatchReadOutcome.Accepted, MarketWatchReadKind.Delta), (second.Outcome, second.Kind));
        Assert.Equal(["full", "date:2", "changes:100005:1000"], feed.Calls);      // the newest instrument is asked for the date
        var stamp = await db.StockMarketSyncStates.SingleAsync();
        Assert.Equal(("Tsetmc_MarketWatch", "TsetmcMarketWatch"), (stamp.Dataset, stamp.PhysicalSource));
    }

    [Fact]
    public async Task Session_RefusedOrFailedRead_LeavesTheCursorAndAsksFullNext()
    {
        await using var db = CreateDb();
        var feed = new FakeFeed { Full = Answer([PriceRow(1, time: 100000)], [], refId: 1000) };
        var state = new MarketWatchSessionState();
        var clock = new MovingClock(Now);
        await Session(db, feed, state, clock).ReadAsync(false, default);

        clock.Advance(TimeSpan.FromSeconds(10));
        feed.Changes = "cut@";
        var refused = await Session(db, feed, state, clock).ReadAsync(false, default);
        clock.Advance(TimeSpan.FromSeconds(10));
        feed.Throws = true;
        var failed = await Session(db, feed, state, clock).ReadAsync(false, default);

        Assert.Equal(MarketWatchReadOutcome.Refused, refused.Outcome);
        Assert.Equal((MarketWatchReadOutcome.Failed, MarketWatchReadKind.Full), (failed.Outcome, failed.Kind));
        Assert.Equal((100000, 1000L), state.Cursor);
    }

    [Fact]
    public async Task Session_RefusesAFullReadWhoseDateAnswerIsOlderOrUnreadable()
    {
        await using var db = CreateDb();
        var feed = new FakeFeed { Full = Answer([PriceRow(1, time: 100000)], [], refId: 1000), DateTime = 95959 };
        var older = await Session(db, feed, new MarketWatchSessionState(), new MovingClock(Now)).ReadAsync(false, default);
        feed.DateText = "nothing";
        var unreadable = await Session(db, feed, new MarketWatchSessionState(), new MovingClock(Now)).ReadAsync(false, default);

        Assert.Equal((MarketWatchReadOutcome.Refused, "the date answer is older than the full read"), (older.Outcome, older.Reason));
        Assert.Equal((MarketWatchReadOutcome.Refused, "the date answer is unreadable"), (unreadable.Outcome, unreadable.Reason));
    }

    [Fact]
    public async Task Session_ProviderDateNotToday_StopsForTheDay()
    {
        await using var db = CreateDb();
        var feed = new FakeFeed { Full = Answer([PriceRow(1, time: 100000)], [], refId: 1000), Date = Today.AddDays(-1) };
        var state = new MarketWatchSessionState();
        var clock = new MovingClock(Now);

        var first = await Session(db, feed, state, clock).ReadAsync(false, default);
        clock.Advance(TimeSpan.FromSeconds(10));
        var second = await Session(db, feed, state, clock).ReadAsync(false, default);

        Assert.Equal((MarketWatchReadOutcome.Accepted, false), (first.Outcome, first.IsProviderDateToday));
        Assert.Equal(MarketWatchReadOutcome.Skipped, second.Outcome);
        Assert.Equal(2, feed.Calls.Count);                           // the full read and its date; nothing after
    }

    [Fact]
    public async Task Session_SwitchedOffOrFullOnly_MakesNoCall()
    {
        await using var db = CreateDb();
        var feed = new FakeFeed { Full = Answer([PriceRow(1, time: 100000)], [], refId: 1000) };
        var state = new MarketWatchSessionState();
        var clock = new MovingClock(Now);

        var off = await Session(db, feed, state, clock, new() { Enabled = false }).ReadAsync(false, default);
        await Session(db, feed, state, clock).ReadAsync(true, default);
        clock.Advance(TimeSpan.FromSeconds(10));
        var notDue = await Session(db, feed, state, clock).ReadAsync(true, default);

        Assert.Equal(MarketWatchReadOutcome.Skipped, off.Outcome);
        Assert.Equal(MarketWatchReadOutcome.Skipped, notDue.Outcome);
        Assert.Equal(["full", "date:1"], feed.Calls);
    }

    // ── Share count ──────────────────────────────────────────────────────────

    [Fact]
    public async Task ShareCount_IsStoredForSharesAndFunds_NotForContracts()
    {
        await using var db = CreateDb();
        var share = AddInstrument(db, 1, "فولاد");
        var fund = AddInstrument(db, 2, "اهرم");
        var option = AddInstrument(db, 3, "ضهرم9024");
        var futures = AddInstrument(db, 4, "جذوب0510");
        var knownContract = AddInstrument(db, 5, "ضنامشخص");
        var zero = AddInstrument(db, 6, "صفر");
        db.OptionContracts.Add(new OptionContractRow { Id = Guid.NewGuid(), TradingInstrumentId = knownContract, UnderlyingInstrumentId = share, Side = "Call" });
        await db.SaveChangesAsync();
        var log = new ListLogger<InstrumentShareCountWriter>();
        var writer = new InstrumentShareCountWriter(db, log);
        MarketWatchInstrumentRow[] rows =
        [
            Instrument(1, 100000, quantity: 1_935_000_000_000, type: 300, isin: "IRO1FOLD0001"),
            Instrument(2, 100000, quantity: 5_500_000_000, type: 305, isin: "IRT1AHRM0001"),
            Instrument(3, 100000, quantity: 1000, type: 311, isin: "IRO9AHRM0G51"),
            Instrument(4, 100000, quantity: 1000, type: 304, isin: "IRO4ZOBI1931"),
            Instrument(5, 100000, quantity: 1000, type: 999, isin: "IRX1UNKN0001"),   // unknown type, but a stored option contract
            Instrument(6, 100000, quantity: 0, type: 300, isin: "IRO1ZERO0001"),
            Instrument(77, 100000, quantity: 10, type: 300, isin: "IRO1NONE0001")     // not stored: no row is created
        ];

        var changed = await writer.WriteAsync(rows, Now, default);
        var again = await writer.WriteAsync(rows, Now.AddMinutes(10), default);
        rows[0] = rows[0] with { Quantity = 2_000_000_000_000 };
        var afterIncrease = await writer.WriteAsync(rows, Now.AddMinutes(20), default);

        db.ChangeTracker.Clear();
        var stored = await db.TradingInstruments.ToDictionaryAsync(row => row.Id);
        Assert.Equal((2, 0, 1), (changed, again, afterIncrease));
        Assert.Equal((2_000_000_000_000m, Now.AddMinutes(20)), (stored[share].TotalShares, stored[share].TotalSharesObservedAt));
        Assert.Equal((5_500_000_000m, Now), (stored[fund].TotalShares, stored[fund].TotalSharesObservedAt));   // unchanged: not touched
        Assert.All([option, futures, knownContract, zero], id => Assert.Null(stored[id].TotalShares));
        Assert.Equal(6, stored.Count);                               // instrument 77 was not created
        var change = Assert.Single(log.Entries);
        Assert.Contains("1935000000000 to 2000000000000", change.Text);
    }

    [Fact]
    public async Task Session_StoresShareCountsOnlyWhenSwitchedOn()
    {
        await using var db = CreateDb();
        var share = AddInstrument(db, 1, "فولاد");
        await db.SaveChangesAsync();
        var feed = new FakeFeed { Full = Answer([PriceRow(1, time: 100000, quantity: 5000)], [], refId: 1000) };

        var off = await Session(db, feed, new MarketWatchSessionState(), new MovingClock(Now)).ReadAsync(false, default);
        var on = await Session(db, feed, new MarketWatchSessionState(), new MovingClock(Now),
            new() { Enabled = true, TotalSharesEnabled = true, MinimumFullReadInstruments = 1 }).ReadAsync(false, default);

        Assert.Equal((0, 1), (off.ShareCountsChanged, on.ShareCountsChanged));
        Assert.Equal(5000m, (await db.TradingInstruments.SingleAsync(row => row.Id == share)).TotalShares);
    }

    // ── Shadow comparison ────────────────────────────────────────────────────

    [Fact]
    public async Task Comparison_CountsEveryClass_AndWritesOnlyItsOwnTable()
    {
        await using var db = CreateDb();
        var equal = AddInstrument(db, 1, "برابر");
        var different = AddInstrument(db, 2, "متفاوت");
        var marketWatchNewer = AddInstrument(db, 3, "دیده‌بان");
        var webServiceNewer = AddInstrument(db, 4, "وب‌سرویس");
        var onlyWebService = AddInstrument(db, 5, "فقط‌وب");
        var option = AddInstrument(db, 6, "ضتست");
        AddInstrument(db, 7, "فقط‌دیده‌بان");
        AddTrade(db, equal, new TimeOnly(10, 0, 0), closing: 104, last: 105, count: 12, volume: 3000, value: 312000);
        AddTrade(db, equal, new TimeOnly(9, 59, 0), closing: 1, last: 1, count: 1, volume: 1, value: 1);      // an older row is not the present view
        AddTrade(db, different, new TimeOnly(10, 0, 0), closing: 104, last: 999, count: 12, volume: 3000, value: 312000);
        AddTrade(db, marketWatchNewer, new TimeOnly(9, 59, 0), 104, 105, 12, 3000, 312000);
        AddTrade(db, webServiceNewer, new TimeOnly(10, 0, 30), 104, 105, 12, 3000, 312000);
        AddTrade(db, onlyWebService, new TimeOnly(10, 0, 0), 104, 105, 12, 3000, 312000);
        AddTrade(db, equal, new TimeOnly(10, 0, 0), 1, 1, 1, 1, 1, receivedAt: Now.AddMinutes(-30), date: Today.AddDays(-1)); // yesterday
        db.OptionOrderBookLevels.AddRange(
            new OptionOrderBookLevelRow { TradingInstrumentId = option, Level = 1, BidPrice = 170, BidVolume = 20, AskPrice = 178, AskVolume = 10, ObservedAt = Now },
            new OptionOrderBookLevelRow { TradingInstrumentId = option, Level = 2, BidPrice = 165, BidVolume = 5, AskPrice = null, AskVolume = null, ObservedAt = Now },
            new OptionOrderBookLevelRow { TradingInstrumentId = option, Level = 3, BidPrice = 160, BidVolume = 5, ObservedAt = Now });
        db.InstrumentTradingStates.AddRange(
            new InstrumentTradingStateRow { Id = Guid.NewGuid(), TradingInstrumentId = equal, TradingDate = Today, LowerLimit = 94, UpperLimit = 108, ObservedAt = Now },
            new InstrumentTradingStateRow { Id = Guid.NewGuid(), TradingInstrumentId = different, TradingDate = Today, LowerLimit = 90, UpperLimit = 108, ObservedAt = Now });
        await db.SaveChangesAsync();
        var state = new MarketWatchSessionState();
        state.AcceptFull(
            new MarketWatchAnswer(
                [
                    Instrument(1, 100000), Instrument(2, 100000), Instrument(3, 100000), Instrument(4, 100000),
                    Instrument(6, 100000), Instrument(7, 100000), Instrument(8, 61500, count: 0)
                ],
                [],
                [
                    new MarketWatchBookLevel(6, 1, 1, 2, 170, 178, 20, 10),      // equal
                    new MarketWatchBookLevel(6, 2, 0, 1, 165, 0, 5, 0),          // equal: stored null is zero
                    new MarketWatchBookLevel(6, 3, 0, 1, 161, 0, 5, 0)           // different bid
                ],
                1000, 3),
            Today, Today, Now, TimeSpan.FromMilliseconds(420));

        var result = await Comparer(db, state).CompareAsync(default);

        Assert.NotNull(result);
        Assert.Equal((2, 1, 1, 1, 1, 1, 2), (result.Matched, result.Equal, result.Different, result.MarketWatchNewer,
            result.WebServiceNewer, result.OnlyWebService, result.OnlyMarketWatch));
        Assert.Equal((3, 1, 2, 1), (result.BookLevelsCompared, result.BookLevelsDifferent, result.BandsCompared, result.BandsDifferent));
        var row = await db.MarketWatchShadowComparisons.SingleAsync();
        Assert.Equal((Today, Today, "Full", 420, 7, 3, 1), (row.TradingDate, row.ProviderDate!.Value, row.ReadKind,
            row.ReadDurationMs, row.InstrumentsRead, row.RowsSkipped, row.OnlyMarketWatchNotTraded));
        Assert.Contains("\"Field\":\"LastTradedPrice\",\"WebService\":999,\"MarketWatch\":105", row.SampleDifferences);
        Assert.Contains("L3.BidPrice", row.SampleDifferences);
        Assert.Contains("LowerLimit", row.SampleDifferences);
        Assert.Equal(7, await db.IntradayTradeSnapshots.CountAsync());             // nothing added to the market tables
        Assert.Empty(db.LatestMarketQuotes);
        Assert.Equal(3, await db.OptionOrderBookLevels.CountAsync());
    }

    [Fact]
    public async Task Comparison_KeepsAtMostTwentySamples()
    {
        await using var db = CreateDb();
        var instruments = new List<MarketWatchInstrumentRow>();
        for (var code = 1; code <= 30; code++)
        {
            AddTrade(db, AddInstrument(db, code, "ن" + code), new TimeOnly(10, 0, 0), closing: 1, last: 1, count: 12, volume: 3000, value: 312000);
            instruments.Add(Instrument(code, 100000));
        }

        await db.SaveChangesAsync();
        var state = new MarketWatchSessionState();
        state.AcceptFull(new MarketWatchAnswer(instruments, [], [], 1, 0), Today, Today, Now, TimeSpan.Zero);

        var result = await Comparer(db, state).CompareAsync(default);

        Assert.Equal(30, result!.Different);
        var samples = System.Text.Json.JsonDocument.Parse((await db.MarketWatchShadowComparisons.SingleAsync()).SampleDifferences);
        Assert.Equal(MarketWatchShadowComparisonRow.MaximumSamples, samples.RootElement.GetArrayLength());
    }

    [Fact]
    public async Task Comparison_RecordsOnlyTheDatesWhenTheProvidersDateIsNotToday_AndNothingBeforeARead()
    {
        await using var db = CreateDb();
        AddTrade(db, AddInstrument(db, 1, "برابر"), new TimeOnly(10, 0, 0), 104, 105, 12, 3000, 312000);
        await db.SaveChangesAsync();
        var state = new MarketWatchSessionState();

        Assert.Null(await Comparer(db, state).CompareAsync(default));
        state.AcceptFull(FullAnswer(Instrument(1, 100000)), Today.AddDays(-1), Today, Now, TimeSpan.Zero);
        var result = await Comparer(db, state).CompareAsync(default);

        Assert.Equal((Today, Today.AddDays(-1), 1, 0, 0), (result!.TradingDate, result.ProviderDate!.Value, result.InstrumentsRead,
            result.Matched, result.OnlyWebService));
        Assert.Equal("[]", (await db.MarketWatchShadowComparisons.SingleAsync()).SampleDifferences);
    }

    // ── Options ──────────────────────────────────────────────────────────────

    [Fact]
    public void Options_DefaultsAreOffAndValid_AndBadValuesAreRefused()
    {
        var defaults = new TsetmcMarketWatchOptions();
        Assert.False(defaults.Enabled || defaults.ShadowEnabled || defaults.TotalSharesEnabled);
        Assert.True(defaults.HasValidIntervals && defaults.HasValidBaseUrl && defaults.HasConsistentSwitches);

        Assert.False(new TsetmcMarketWatchOptions { PollIntervalSeconds = 5 }.HasValidIntervals);
        Assert.False(new TsetmcMarketWatchOptions { ShadowCompareIntervalSeconds = 9 }.HasValidIntervals);
        Assert.False(new TsetmcMarketWatchOptions { FullReadIntervalSeconds = 5 }.HasValidIntervals);
        Assert.False(new TsetmcMarketWatchOptions { BaseUrl = "http://old.tsetmc.com/tsev2/data/" }.HasValidBaseUrl);
        Assert.False(new TsetmcMarketWatchOptions { BaseUrl = "https://old.tsetmc.com/tsev2/data" }.HasValidBaseUrl);
        Assert.False(new TsetmcMarketWatchOptions { ShadowEnabled = true }.HasConsistentSwitches);
        Assert.False(new TsetmcMarketWatchOptions { TotalSharesEnabled = true }.HasConsistentSwitches);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static string Evidence(string file)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "specs"))) directory = directory.Parent;
        return File.ReadAllText(Path.Combine(directory!.FullName, "specs", "177-tsetmc-market-watch-feed", "evidence", file), Encoding.UTF8);
    }

    /// <summary>A 26-field price row as the provider writes it.</summary>
    private static string PriceRow(
        long code, int time = 100000, decimal min = 99, decimal max = 106, decimal lower = 94, decimal upper = 108, decimal quantity = 1000000) =>
        $"{code},IRO1TEST{code:0000},نماد{code},نام {code},{time},100,104,105,12,3000,312000,{min},{max},101,,1,10,1,27,{upper}.00,{lower}.00,{quantity},300,,,N1";

    private static string Answer(IEnumerable<string> prices, IEnumerable<string> levels, long refId = 1) =>
        $"1,2,3@@{string.Join(';', prices)}@{string.Join(';', levels)}@{refId}";

    private static MarketWatchPriceRow Price(long code, int time, long count = 12) =>
        new(code, new TimeOnly(time / 10000, time / 100 % 100, time % 100), 100, 104, 105, count, 3000, 312000, 99, 106);

    private static MarketWatchInstrumentRow Instrument(
        long code, int time, long count = 12, decimal quantity = 1000000, int type = 300, string isin = "IRO1TEST0001") =>
        new(code, isin, "نماد" + code, "نام", 101, 1, 108, 94, quantity, type, Price(code, time, count));

    private static MarketWatchAnswer FullAnswer(params MarketWatchInstrumentRow[] instruments) => new(instruments, [], [], 1000, 0);

    private static MarketWatchAnswer DeltaAnswer(long refId, MarketWatchPriceRow[] changes) => new([], changes, [], refId, 0);

    private static FinancialIngestionDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static Guid AddInstrument(FinancialIngestionDbContext db, long code, string symbol)
    {
        var row = new TradingInstrumentRow
        {
            Id = Guid.NewGuid(), ProviderName = Provider, ExternalInstrumentId = Guid.NewGuid(),
            InstrumentCode = code, Symbol = symbol, IsActive = true, LastSynchronizedAt = Now
        };
        db.TradingInstruments.Add(row);
        return row.Id;
    }

    private static void AddTrade(
        FinancialIngestionDbContext db, Guid instrumentId, TimeOnly time, decimal closing, decimal last, decimal count,
        decimal volume, decimal value, DateTimeOffset? receivedAt = null, DateOnly? date = null) =>
        db.IntradayTradeSnapshots.Add(new IntradayTradeSnapshotRow
        {
            Id = Guid.NewGuid(), ProviderName = Provider, ExternalSnapshotId = Guid.NewGuid(), TradingInstrumentId = instrumentId,
            TradingDate = date ?? Today, TradingTime = time, ClosingPrice = closing, LastTradedPrice = last, PriceYesterday = 101,
            PriceChange = last - 101, TotalTransactions = count, Volume = volume, TotalCapital = value, ReceivedAt = receivedAt ?? Now
        });

    private static TsetmcMarketWatchClient Client(FakeHandler handler, int maxBytes = 8_000_000, int timeoutSeconds = 30) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("https://example.test/data/") },
            Options.Create(new TsetmcMarketWatchOptions
            {
                MaxResponseBytes = maxBytes, FullReadTimeoutSeconds = timeoutSeconds, DeltaReadTimeoutSeconds = timeoutSeconds
            }));

    private static MarketWatchSession Session(
        FinancialIngestionDbContext db, FakeFeed feed, MarketWatchSessionState state, TimeProvider clock,
        TsetmcMarketWatchOptions? options = null) =>
        new(feed, state, new InstrumentShareCountWriter(db, NullLogger<InstrumentShareCountWriter>.Instance), db,
            Options.Create(options ?? new TsetmcMarketWatchOptions { Enabled = true, MinimumFullReadInstruments = 1 }),
            clock, NullLogger<MarketWatchSession>.Instance);

    private static MarketWatchShadowComparer Comparer(FinancialIngestionDbContext db, MarketWatchSessionState state) =>
        new(db, state, Options.Create(new TsetmcMarketWatchOptions()), Options.Create(new TsetmcWebServiceOptions()),
            new MovingClock(Now));

    private static HttpResponseMessage Text(string text) => new(HttpStatusCode.OK) { Content = new StringContent(text, Encoding.UTF8, "text/html") };

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public TimeSpan Delay { get; init; }
        public List<string> Urls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Urls.Add(request.RequestUri!.ToString());
            if (Delay > TimeSpan.Zero) await Task.Delay(Delay, cancellationToken);
            return answer(request);
        }
    }

    /// <summary>A provider that answers from prepared text and records what was asked.</summary>
    private sealed class FakeFeed : ITsetmcMarketWatchClient
    {
        public string Full { get; set; } = "";
        public string Changes { get; set; } = "1,2,3@@@@0";
        public DateOnly Date { get; set; } = Today;
        public int? DateTime { get; set; }
        public string? DateText { get; set; }
        public bool Throws { get; set; }
        public List<string> Calls { get; } = [];

        public Task<string> GetFullAsync(CancellationToken cancellationToken)
        {
            Calls.Add("full");
            return Throws ? throw new MarketWatchCallException("no answer") : Task.FromResult(Full);
        }

        public Task<string> GetChangesAsync(int h, long r, CancellationToken cancellationToken)
        {
            Calls.Add($"changes:{h}:{r}");
            return Throws ? throw new MarketWatchCallException("no answer") : Task.FromResult(Changes);
        }

        public Task<string> GetInstrumentAsync(long insCode, CancellationToken cancellationToken)
        {
            Calls.Add($"date:{insCode}");
            // The time of the date answer defaults to the newest time of the prepared full answer.
            var time = DateTime ?? Full.Split('@')[2].Split(';').Select(row => int.Parse(row.Split(',')[4])).Max();
            return Task.FromResult(DateText ?? $"{insCode},IRO1TEST0001,x,y,{Date:yyyyMMdd},{time},1,2,3");
        }
    }

    private sealed class MovingClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }

    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Text)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }
}
