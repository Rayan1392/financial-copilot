using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.OptionPractice;
using FinancialCopilot.Domain.OptionPractice;
using static FinancialCopilot.UnitTests.OptionPractice174Data;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 174: the two runs and the user use cases over fakes.</summary>
public sealed class OptionPractice174RunTests
{
    // ── End of day ───────────────────────────────────────────────────────────

    [Fact]
    public async Task EndOfDay_ProcessesDatesOldestFirst_ContinuesAfterAFailedAccount_AndChangesNothingAgain()
    {
        var (good, bad) = (Started(), Started());
        Buy(good);
        Buy(bad);
        var test = new Setup([good, bad], [Tuesday, Wednesday]) { Accounts = { FailFor = bad.Id } };

        var first = await test.EndOfDay().ExecuteAsync(Wednesday, default);
        Assert.Equal((Wednesday, 1, 1, 1), (first.Date!.Value, first.AccountsProcessed, first.AccountsFailed, first.OrdersFilled));
        var failure = Assert.Single(first.Failures);
        // The kind of failure only: a message could carry what a user wrote.
        Assert.Equal((bad.Id, "InvalidOperationException"), (failure.AccountId, failure.Error));
        Assert.Equal([Tuesday, Wednesday], good.NewDailyRecords.Select(record => record.Date));

        test.Accounts.FailFor = null;
        var second = await test.EndOfDay().ExecuteAsync(Wednesday, default);
        Assert.Equal((1, 0), (second.AccountsProcessed, second.AccountsFailed));
        Assert.Equal(2, good.NewDailyRecords.Count);
        Assert.Equal(0, (await test.EndOfDay().ExecuteAsync(Wednesday, default)).AccountsProcessed);
    }

    [Fact]
    public async Task EndOfDay_WithoutData_DoesNothing_AndLeavesARunRow()
    {
        var account = Started();
        Buy(account);
        var test = new Setup([account], []);
        var result = await test.EndOfDay().ExecuteAsync(Tuesday, default);
        Assert.Equal((null, 0), (result.Date, result.AccountsProcessed));
        Assert.Single(account.PendingOrders);
        Assert.Equal(PracticeRunKind.EndOfDay, Assert.Single(test.Runs.Added).Kind);
    }

    [Fact]
    public async Task EndOfDay_ReadsTheMarketOncePerDate_NotPerAccount()
    {
        var accounts = Enumerable.Range(0, 30).Select(_ => Started()).ToArray();
        foreach (var account in accounts) Buy(account);
        var test = new Setup(accounts, [Tuesday, Wednesday]);
        var result = await test.EndOfDay().ExecuteAsync(Wednesday, default);
        Assert.Equal((30, 30), (result.AccountsProcessed, result.OrdersFilled));
        Assert.Equal(2, test.Market.DayReads);
    }

    [Fact]
    public async Task EndOfDay_ProcessesAtMostThirtyDatesPerAccountAndRun()
    {
        var account = Started();
        Buy(account);
        var dates = new List<DateOnly> { Tuesday };
        while (dates.Count < 40) dates.Add(PracticeCalendar.NextSessionDay(dates[^1]));
        var test = new Setup([account], [.. dates]);
        await test.EndOfDay().ExecuteAsync(dates[^1], default);
        Assert.Equal(30, account.NewDailyRecords.Count);
        await test.EndOfDay().ExecuteAsync(dates[^1], default);
        Assert.Equal(dates, account.NewDailyRecords.Select(record => record.Date));
    }

    [Fact]
    public async Task EndOfDay_StopsAtItsTimeLimit_AndTheNextRunContinues()
    {
        var accounts = Enumerable.Range(0, 5).Select(_ => Started()).ToArray();
        foreach (var account in accounts) Buy(account);
        var test = new Setup(accounts, [Tuesday]) { Clock = { Step = TimeSpan.FromMinutes(3) } };
        var first = await test.EndOfDay().ExecuteAsync(Tuesday, default);
        Assert.True(first.TimedOut);
        Assert.InRange(first.AccountsProcessed, 1, 4);

        test.Clock.Step = TimeSpan.Zero;
        var second = await test.EndOfDay().ExecuteAsync(Tuesday, default);
        Assert.Equal((false, 5), (second.TimedOut, first.AccountsProcessed + second.AccountsProcessed));
    }

    [Fact]
    public async Task EndOfDay_RetriesWhenTheUserWroteInBetween_AndGivesUpAfterThreeAttempts()
    {
        var account = Started();
        Buy(account);
        var test = new Setup([account], [Tuesday]) { Accounts = { Conflicts = 2 } };
        // The fake returns the same object, so the first attempt already changed it: what matters is the retry itself.
        await test.EndOfDay().ExecuteAsync(Tuesday, default);
        Assert.Equal(1, test.Accounts.Saves);

        var other = Started();
        Buy(other);
        var failing = new Setup([other], [Tuesday]) { Accounts = { Conflicts = 100, Reload = () => Pending() } };
        Assert.Equal((0, 1), await failing.EndOfDay().ExecuteAsync(Tuesday, default) is var result
            ? (result.AccountsProcessed, result.AccountsFailed) : default);
        Assert.Equal(3, failing.Accounts.Saves);

        PracticeAccount Pending()
        {
            var fresh = Started();
            Buy(fresh);
            return fresh;
        }
    }

    [Fact]
    public async Task EndOfDay_SaysWhenItIsBehindTheSnapshots()
    {
        var test = new Setup([], [Tuesday]) { Market = { Newest = Wednesday } };
        Assert.True((await test.EndOfDay().ExecuteAsync(Tuesday, default)).IsBehind);
        test.Market.Newest = Tuesday;
        Assert.False((await test.EndOfDay().ExecuteAsync(Tuesday, default)).IsBehind);
    }

    [Fact]
    public async Task EndOfDay_RecordsTheRunBeforeTheCleanup()
    {
        var test = new Setup([], [Tuesday]) { Runs = { CleanUpFails = true } };
        await Assert.ThrowsAsync<InvalidOperationException>(() => test.EndOfDay().ExecuteAsync(Tuesday, default));
        Assert.Single(test.Runs.Added);
    }

    // ── Session ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task Session_FillsWhatTheSyncMayJudge()
    {
        var account = Started();
        Buy(account, quantity: 2, at: "10:00");
        var test = new Setup([account], []) { Market = { Books = [Book(140m, 5)] }, Clock = { Now = At(Tuesday, "10:06").Instant } };

        Assert.True((await test.Session().ExecuteAsync(At(Tuesday, "10:00").Instant, default)).IsEmpty);
        var result = await test.Session().ExecuteAsync(At(Tuesday, "10:05").Instant, default);
        Assert.Equal((1, 1, 1), (result.ContractsChecked, result.AccountsProcessed, result.OrdersFilled));
        Assert.Equal(PracticeRunKind.Session, Assert.Single(test.Runs.Added).Kind);
    }

    [Theory]
    [InlineData("08:59:59")]
    [InlineData("12:30:01")]
    public async Task Session_DoesNothingOutsideTheHours(string syncTime)
    {
        var account = Started();
        Buy(account, at: "08:00");
        var test = new Setup([account], []) { Market = { Books = [Book(140m, 5)] } };
        Assert.True((await test.Session().ExecuteAsync(At(Tuesday, syncTime).Instant, default)).IsEmpty);
        Assert.Equal(0, test.Market.BookReads);
    }

    [Fact]
    public async Task Session_SkipsAnAccountWithAnEarlierDateToProcess()
    {
        var behind = Holding(quantity: 1);
        Buy(behind, contract: Contract(Guid.NewGuid()), on: Saturday, at: "09:30");
        var contract = behind.PendingOrders.Single().Contract;
        var test = new Setup([behind], [Tuesday, Wednesday])
        {
            Market = { Books = [Book(140m, 5, Saturday, contract)] }, Clock = { Now = At(Saturday, "10:06").Instant }
        };
        var result = await test.Session().ExecuteAsync(At(Saturday, "10:05").Instant, default);
        Assert.Equal((0, 1), (result.AccountsProcessed, result.AccountsSkipped));
        Assert.Single(behind.PendingOrders);
    }

    [Fact]
    public async Task Session_OrdersWithoutACurrentBook_DoNotHoldBackTheOthers()
    {
        var stale = Contract(Guid.NewGuid());
        var (first, second) = (Started(), Started());
        Buy(first, contract: stale, at: "09:30");
        Buy(second, at: "09:40");
        var test = new Setup([first, second], [])
        {
            Market = { Books = [Book(140m, 5, contract: stale) with { UnderlyingQuotedOn = null }, Book(140m, 5)] },
            Clock = { Now = At(Tuesday, "10:06").Instant }
        };
        var result = await test.Session().ExecuteAsync(At(Tuesday, "10:05").Instant, default);
        Assert.Equal((1, 1, 1), (result.ContractsChecked, result.AccountsProcessed, result.OrdersFilled));
        Assert.Null(first.PendingOrders.Single().State.SessionCheckedAt);
    }

    [Fact]
    public async Task Session_ContinuesAfterAFailedAccount()
    {
        var (good, bad) = (Started(), Started());
        Buy(good);
        Buy(bad);
        var test = new Setup([bad, good], [])
        {
            Market = { Books = [Book(140m, 5)] }, Accounts = { FailFor = bad.Id }, Clock = { Now = At(Tuesday, "10:06").Instant }
        };
        var result = await test.Session().ExecuteAsync(At(Tuesday, "10:05").Instant, default);
        Assert.Equal((1, 1), (result.AccountsProcessed, result.AccountsFailed));
    }

    // ── What a user does ─────────────────────────────────────────────────────

    [Fact]
    public async Task Place_IsIdempotentOnItsKey_EvenAfterTheContractLeftTheListing()
    {
        var account = Started();
        var test = new Setup([account], []) { Clock = { Now = At(Tuesday, "10:00").Instant } };
        var command = new PlacePracticeOrderCommand(
            account.TenantId, account.ActorId, PracticeOrderAction.Buy, "ضخود0001", 2, 150m, " دلیل ", "key-00001");
        Assert.Equal(PracticeFailure.UnknownContract, (await test.UseCases().PlaceAsync(command, default)).Failure);

        test.Market.Quote = new PracticeContractQuote(Contract(), new PracticeLevel(null, null, 140m, 5), null, 1_480m, Tuesday);
        var placed = await test.UseCases().PlaceAsync(command, default);
        Assert.Equal((PracticeFailure.None, false, "دلیل"), (placed.Failure, placed.Replayed, placed.Order!.Terms.Reason));

        test.Market.Quote = null;
        var again = await test.UseCases().PlaceAsync(command, default);
        Assert.Equal((placed.Order.Id, true), (again.Order!.Id, again.Replayed));
        foreach (var other in new[] { command with { Quantity = 3 }, command with { LimitPrice = 151m }, command with { Reason = "x" },
                                      command with { Action = PracticeOrderAction.Sell }, command with { ContractSymbol = "ضخود0002" } })
            Assert.Equal(PracticeFailure.IdempotencyKeyReused, (await test.UseCases().PlaceAsync(other, default)).Failure);
        Assert.Single(account.Orders);
    }

    [Fact]
    public async Task Cancel_AnswersForEveryState()
    {
        var account = Started();
        var order = Buy(account).Order!;
        var test = new Setup([account], []) { Clock = { Now = At(Tuesday, "12:10").Instant } };
        var useCases = test.UseCases();
        Assert.Equal(PracticeRejection.AwaitingJudgement,
            (await useCases.CancelAsync(account.TenantId, account.ActorId, order.Id, default)).Rejection);
        Assert.Equal(PracticeRejection.OrderNotFound,
            (await useCases.CancelAsync(account.TenantId, account.ActorId, Guid.NewGuid(), default)).Rejection);
        Assert.Equal(PracticeFailure.NotStarted,
            (await useCases.CancelAsync(Guid.NewGuid(), Guid.NewGuid(), order.Id, default)).Failure);

        test.Clock.Now = At(Tuesday, "11:00").Instant;
        Assert.Equal(PracticeFailure.None, (await useCases.CancelAsync(account.TenantId, account.ActorId, order.Id, default)).Failure);
        Assert.True((await useCases.CancelAsync(account.TenantId, account.ActorId, order.Id, default)).Replayed);

        var filled = Holding(quantity: 1);
        var other = new Setup([filled], []);
        Assert.Equal(PracticeRejection.OrderDecided,
            (await other.UseCases().CancelAsync(filled.TenantId, filled.ActorId, filled.Orders[0].Id, default)).Rejection);
    }

    [Fact]
    public async Task View_SaysWhatCanStillBeWithdrawn()
    {
        var account = Started();
        var today = Buy(account).Order!;
        var tomorrow = Buy(account, contract: Contract(Guid.NewGuid()), at: "12:00").Order!;
        var test = new Setup([account], []) { Clock = { Now = At(Tuesday, "12:10").Instant } };
        var view = (await test.UseCases().GetAsync(account.TenantId, account.ActorId, default))!;
        Assert.Equal([today.Id], view.AwaitingJudgement);
        Assert.DoesNotContain(tomorrow.Id, view.AwaitingJudgement);
        Assert.Equal((false, Tuesday, Wednesday), (view.ResetAllowed, view.Today, view.OrderTradingDate));
        Assert.Equal(new OptionAnswersOptions().Fees.Trade, view.TradeFeeRate);
        Assert.Null(await test.UseCases().GetAsync(account.TenantId, Guid.NewGuid(), default));
    }

    [Fact]
    public async Task Quote_CarriesTheBreakEvenLineAndTheDateAnOrderWouldBeJudgedOn()
    {
        var test = new Setup([], [])
        {
            Market = { Quote = new PracticeContractQuote(Contract(), new PracticeLevel(null, null, 140m, 5), null, 1_480m, Tuesday.AddDays(-30)) },
            Clock = { Now = At(Tuesday, "12:10").Instant }
        };
        var quote = (await test.UseCases().QuoteAsync("ضخود0001", default))!;
        Assert.Equal((Wednesday, false, 0.5m), (quote.TradingDate, quote.UnderlyingRecentlyQuoted, quote.Figures.Delta));
        Assert.Equal(1_400.7m, quote.BreakEvenAtZero);
    }

    [Theory]
    [InlineData("x")]
    [InlineData("1_2")]
    [InlineData("-5")]
    [InlineData("9999999999999999999_00000000000000000000000000000000")]
    public async Task History_RefusesACursorItDidNotMake(string cursor)
    {
        var account = Started();
        var useCases = new Setup([account], []).UseCases();
        foreach (var kind in Enum.GetValues<PracticeHistoryKind>())
            Assert.Null(await useCases.HistoryAsync(account.TenantId, account.ActorId, kind, cursor, 20, default));
    }

    private sealed class Setup(PracticeAccount[] accounts, DateOnly[] dates)
    {
        public FakeAccounts Accounts { get; init; } = new(accounts);
        public FakeMarket Market { get; init; } = new(dates);
        public FakeRuns Runs { get; init; } = new();
        public FakeClock Clock { get; init; } = new();

        public RunPracticeEndOfDayUseCase EndOfDay() => new(Accounts, Market, Runs, new OptionAnswersOptions(), Clock);
        public RunPracticeSessionCheckUseCase Session() => new(Accounts, Market, Runs, new OptionAnswersOptions(), Clock);
        public OptionPracticeUseCases UseCases() => new(Accounts, Market, new OptionPracticeOptions(), new OptionAnswersOptions(), Clock);
    }

    private sealed class FakeClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = Evening(Saturday).Instant;
        public TimeSpan Step { get; set; }

        public override DateTimeOffset GetUtcNow() => Now += Step;
    }

    private sealed class FakeRuns : IPracticeRunLog
    {
        public List<PracticeRun> Added { get; } = [];
        public bool CleanUpFails { get; set; }

        public Task AddAsync(PracticeRun run, CancellationToken cancellationToken)
        {
            Added.Add(run);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<PracticeRun>> ListAsync(int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PracticeRun>>(Added);

        public Task<DateOnly?> FindNewestProcessedDateAsync(CancellationToken cancellationToken) => Task.FromResult<DateOnly?>(null);

        public Task<PracticeCounts> CountAsync(CancellationToken cancellationToken) => Task.FromResult(new PracticeCounts(0, 0, 0, 0, 0, 0));

        public Task<int> CleanUpAsync(DateOnly today, int maximumRows, CancellationToken cancellationToken) =>
            CleanUpFails ? throw new InvalidOperationException("test failure") : Task.FromResult(0);
    }

    private sealed class FakeMarket(DateOnly[] dates) : IPracticeMarketReader
    {
        public int DayReads { get; private set; }
        public int BookReads { get; private set; }
        public DateOnly? Newest { get; set; }
        public PracticeBook[] Books { get; set; } = [];
        public PracticeContractQuote? Quote { get; set; }

        public Task<PracticeContractQuote?> FindContractAsync(string contractSymbol, CancellationToken cancellationToken) => Task.FromResult(Quote);

        public Task<PracticeContractFigures> GetFiguresAsync(string contractSymbol, CancellationToken cancellationToken) =>
            Task.FromResult(new PracticeContractFigures(120m, 0.6m, 0.5m));

        public Task<decimal?> FindUnderlyingPriceAsync(Guid underlyingInstrumentId, CancellationToken cancellationToken) =>
            Task.FromResult<decimal?>(1_480m);

        public Task<IReadOnlyList<DateOnly>> ListEndOfDayDatesAsync(DateOnly from, DateOnly through, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DateOnly>>(dates.Where(date => date >= from && date <= through).Order().ToArray());

        public Task<DateOnly?> FindNewestSnapshotDateAsync(CancellationToken cancellationToken) => Task.FromResult(Newest);

        public Task<PracticeDay> GetDayAsync(DateOnly date, IReadOnlyCollection<Guid> contractInstrumentIds, CancellationToken cancellationToken)
        {
            DayReads++;
            return Task.FromResult(Day(date, Quote(140m, 5, price: 139m, date: date)));

            static PracticeDayQuote Quote(decimal ask, long depth, decimal price, DateOnly date) =>
                OptionPractice174Data.Quote(ask, depth, price, date);
        }

        public Task<IReadOnlyDictionary<Guid, PracticeBook>> GetBooksAsync(
            IReadOnlyCollection<Guid> contractInstrumentIds, DateOnly date, CancellationToken cancellationToken)
        {
            BookReads++;
            return Task.FromResult<IReadOnlyDictionary<Guid, PracticeBook>>(
                Books.Where(book => contractInstrumentIds.Contains(book.ContractInstrumentId)).ToDictionary(book => book.ContractInstrumentId));
        }

        public Task<PracticeUnderlyings> ListUnderlyingsAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException("The runs never read the chain.");

        public Task<PracticeChainMarket?> GetChainAsync(string underlyingSymbol, DateOnly? expiry, CancellationToken cancellationToken) =>
            throw new NotSupportedException("The runs never read the chain.");

        public Task<IReadOnlyDictionary<string, PracticeContractFigures>?> GetChainFiguresAsync(
            string underlyingSymbol, DateOnly expiry, CancellationToken cancellationToken) =>
            throw new NotSupportedException("The runs never read the chain.");

        public Task<IReadOnlyDictionary<Guid, PracticeLatestPrice>> ListLatestPricesAsync(
            IReadOnlyCollection<Guid> contractInstrumentIds, CancellationToken cancellationToken) =>
            throw new NotSupportedException("The runs never read the latest prices.");
    }

    private sealed class FakeAccounts(PracticeAccount[] accounts) : IPracticeAccountRepository
    {
        public Guid? FailFor { get; set; }
        public int Conflicts { get; set; }
        public int Saves { get; private set; }
        public Func<PracticeAccount>? Reload { get; set; }

        public Task<PracticeAccount?> FindAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken) =>
            Task.FromResult(accounts.FirstOrDefault(account => account.TenantId == tenantId && account.ActorId == actorId));

        public Task<PracticeAccount?> FindAsync(Guid accountId, CancellationToken cancellationToken) =>
            accountId == FailFor
                ? throw new InvalidOperationException("a message that must not reach the log")
                : Task.FromResult(Reload?.Invoke() ?? accounts.FirstOrDefault(account => account.Id == accountId));

        public Task SaveAsync(PracticeAccount account, CancellationToken cancellationToken)
        {
            Saves++;
            return Conflicts-- > 0 ? throw new PracticeConcurrencyException("test conflict") : Task.CompletedTask;
        }

        public Task<bool> EraseAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<PracticeOrder?> FindOrderAsync(Guid accountId, string idempotencyKey, CancellationToken cancellationToken) =>
            Task.FromResult(Of(accountId).SelectMany(account => account.Orders)
                .FirstOrDefault(order => order.Terms.IdempotencyKey == idempotencyKey));

        public Task<PracticeOrder?> FindOrderAsync(Guid accountId, Guid orderId, CancellationToken cancellationToken) =>
            Task.FromResult(Of(accountId).SelectMany(account => account.Orders).FirstOrDefault(order => order.Id == orderId));

        public Task<IReadOnlyList<PracticeOrder>> ListDecidedOrdersAsync(
            Guid accountId, PracticeCursor? after, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PracticeOrder>>([]);

        public Task<IReadOnlyList<PracticeOrder>> ListFilledOrdersAsync(
            Guid accountId, PracticeCursor? after, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PracticeOrder>>([]);

        public Task<IReadOnlyList<PracticeEventItem>> ListEventsAsync(
            Guid accountId, PracticeCursor? after, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PracticeEventItem>>([]);

        public Task<IReadOnlyList<PracticeLedgerEntry>> ListLedgerAsync(
            Guid accountId, int? before, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PracticeLedgerEntry>>([]);

        public Task<IReadOnlyList<PracticeDailyRecord>> ListDailyRecordsAsync(
            Guid accountId, DateOnly? before, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PracticeDailyRecord>>([]);

        public Task<IReadOnlyList<Guid>> ListToProcessAsync(DateOnly date, Guid? after, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>(accounts
                .Where(account => account.EarliestDateToProcess <= date && (after is null || account.Id.CompareTo(after.Value) > 0))
                .OrderBy(account => account.Id)
                .Select(account => account.Id)
                .Take(take)
                .ToArray());

        public Task<IReadOnlyList<Guid>> ListContractsToCheckAsync(PracticeMoment syncStart, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>(ToCheck(syncStart).Select(item => item.Order.Contract.InstrumentId).Distinct().ToArray());

        public Task<IReadOnlyList<Guid>> ListAccountsToCheckAsync(
            PracticeMoment syncStart, IReadOnlyCollection<Guid> contractInstrumentIds, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>(ToCheck(syncStart)
                .Where(item => contractInstrumentIds.Contains(item.Order.Contract.InstrumentId))
                .OrderBy(item => item.Order.Terms.CreatedAt)
                .Take(take)
                .Select(item => item.Account)
                .Distinct()
                .ToArray());

        public Task<IReadOnlyList<Guid>> ListContractsInUseAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>([Call]);

        private IEnumerable<PracticeAccount> Of(Guid accountId) => accounts.Where(account => account.Id == accountId);

        private IEnumerable<(Guid Account, PracticeOrder Order)> ToCheck(PracticeMoment syncStart) =>
            accounts.SelectMany(account => account.PendingOrders
                .Where(order => order.State.SessionCheckedAt is null && order.TradingDate <= syncStart.Date && order.Terms.CreatedAt < syncStart.Instant)
                .Select(order => (account.Id, order)));
    }
}
