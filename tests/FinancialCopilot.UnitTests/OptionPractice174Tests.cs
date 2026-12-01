using FinancialCopilot.Application.OptionPractice;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;
using FinancialCopilot.Domain.OptionPractice;
using static FinancialCopilot.UnitTests.OptionPractice174Data;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 174: the rules of the practice account, without any store or clock.</summary>
public sealed class OptionPractice174Tests
{
    // ── Calendar ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("2026-12-01", "00:00", "2026-12-01")]
    [InlineData("2026-12-01", "11:59:59", "2026-12-01")]
    [InlineData("2026-12-01", "12:00", "2026-12-02")]
    [InlineData("2026-12-02", "11:59", "2026-12-02")]
    [InlineData("2026-12-02", "12:00", "2026-12-05")]
    [InlineData("2026-12-03", "10:00", "2026-12-05")]
    [InlineData("2026-12-04", "23:59", "2026-12-05")]
    [InlineData("2026-12-05", "08:00", "2026-12-05")]
    public void TradingDate_IsTheDayBeforeTheCutOff_AndTheNextSessionDayAfterIt(string date, string time, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), PracticeCalendar.TradingDateOf(DateOnly.Parse(date), TimeOnly.Parse(time)));

    [Theory]
    [InlineData("2026-12-01", "2026-12-01", "12:29:59", false)]
    [InlineData("2026-12-01", "2026-12-01", "12:30", true)]
    [InlineData("2026-12-01", "2026-12-02", "08:59:59", true)]
    [InlineData("2026-12-01", "2026-12-02", "09:00", false)]
    [InlineData("2026-12-02", "2026-12-05", "08:59", true)]
    [InlineData("2026-12-02", "2026-12-05", "09:00", false)]
    public void Row_IsUsableOnlyBetweenItsCloseAndTheNextOpen(string tradingDate, string computedDate, string computedTime, bool usable) =>
        Assert.Equal(usable, PracticeCalendar.IsComputedInItsWindow(
            DateOnly.Parse(tradingDate), DateOnly.Parse(computedDate), TimeOnly.Parse(computedTime)));

    [Theory]
    [InlineData("2026-12-01", "08:59:59", false)]
    [InlineData("2026-12-01", "09:00", true)]
    [InlineData("2026-12-01", "12:30", true)]
    [InlineData("2026-12-01", "12:30:01", false)]
    [InlineData("2026-12-03", "10:00", false)]
    public void Session_IsFromNineToHalfPastTwelveOnSessionDays(string date, string time, bool expected) =>
        Assert.Equal(expected, PracticeCalendar.IsInSession(At(DateOnly.Parse(date), time)));

    [Theory]
    // Tuesday; five session days back, the date itself included, end on Wednesday 25 November.
    [InlineData("2026-12-01", true)]
    [InlineData("2026-11-24", true)]
    [InlineData("2026-11-23", false)]
    [InlineData(null, false)]
    public void RecentQuote_IsAtMostFiveSessionDaysOld(string? quotedOn, bool expected) =>
        Assert.Equal(expected, PracticeCalendar.IsRecentlyQuoted(quotedOn is null ? null : DateOnly.Parse(quotedOn), Tuesday));

    [Theory]
    // First unprocessed date Tuesday. Before its cut-off nothing is known; then until the next session opens it may be.
    [InlineData("2026-12-01", "11:59:59", false)]
    [InlineData("2026-12-01", "12:00", true)]
    [InlineData("2026-12-02", "08:59:59", true)]
    [InlineData("2026-12-02", "09:00", false)]
    [InlineData("2026-12-02", "12:00", true)]
    public void AwaitingJudgement_WithoutStoredData(string date, string time, bool expected) =>
        Assert.Equal(expected, PracticeCalendar.IsAwaitingJudgement(Tuesday, At(DateOnly.Parse(date), time), []));

    [Fact]
    public void AwaitingJudgement_LastsWhileAStoredDateIsNotProcessed()
    {
        Assert.True(PracticeCalendar.IsAwaitingJudgement(Tuesday, At(Wednesday, "10:00"), [Tuesday]));
        Assert.False(PracticeCalendar.IsAwaitingJudgement(Wednesday, At(Wednesday, "10:00"), [Tuesday]));
    }

    // ── Orders ───────────────────────────────────────────────────────────────

    [Fact]
    public void Buy_ReservesLimitAndFee_RoundedUp()
    {
        var account = Started();
        var result = Buy(account, quantity: 3, limit: 151m);

        Assert.Equal(PracticeRejection.None, result.Rejection);
        // 151 × 1,000 × 3 = 453,000; fee 453.
        Assert.Equal(453_453m, account.Reserved.Amount);
        Assert.Equal(1_000_000_000m, account.Cash.Amount);
        Assert.Equal(1_000_000_000m - 453_453m, account.FreeCash.Amount);
        Assert.Equal(Tuesday, result.Order!.TradingDate);
    }

    [Theory]
    [InlineData(0, 100, PracticeRejection.QuantityOutOfRange)]
    [InlineData(1001, 100, PracticeRejection.QuantityOutOfRange)]
    [InlineData(1, 0, PracticeRejection.PriceOutOfRange)]
    [InlineData(1, 100.5, PracticeRejection.PriceOutOfRange)]
    [InlineData(1, 10_000_001, PracticeRejection.PriceOutOfRange)]
    [InlineData(1000, 1000, PracticeRejection.InsufficientCash)]
    public void Buy_RefusesWhatIsOutOfBounds(int quantity, double limit, PracticeRejection expected)
    {
        var account = Started();
        Assert.Equal(expected, Buy(account, quantity, (decimal)limit).Rejection);
        Assert.Empty(account.Orders);
    }

    [Fact]
    public void Buy_AcceptsTheBoundsThemselves()
    {
        Assert.Equal(PracticeRejection.None, Buy(Started(), quantity: 1, limit: 1m).Rejection);
        Assert.Equal(PracticeRejection.None, Buy(Started(), quantity: 1_000, limit: 1m).Rejection);
        Assert.Equal(PracticeRejection.ReasonTooLong, Started().PlaceBuy(
            Contract(), 1, 1m, new string('x', 501), "key-00001", Tuesday, Fees, At(Tuesday, "10:00")).Rejection);
    }

    [Fact]
    public void Buy_RefusesAContractThatExpiresOnOrBeforeTheTradingDate()
    {
        Assert.Equal(PracticeRejection.ExpiresOnTradingDate, Buy(Started(), contract: Contract(expiry: Tuesday)).Rejection);
        Assert.Equal(PracticeRejection.ContractExpired, Buy(Started(), contract: Contract(expiry: Tuesday.AddDays(-1))).Rejection);
        // After the cut-off the trading date is Wednesday, the expiry date.
        Assert.Equal(PracticeRejection.ExpiresOnTradingDate, Buy(Started(), contract: Contract(expiry: Wednesday), at: "12:00").Rejection);
    }

    [Fact]
    public void Buy_RefusesAnUnderlyingWithoutARecentQuote()
    {
        Assert.Equal(PracticeRejection.UnderlyingNotQuoted, Buy(Started(), quotedOn: new DateOnly(2026, 11, 23)).Rejection);
        Assert.Equal(PracticeRejection.None, Buy(Started(), quotedOn: new DateOnly(2026, 11, 24)).Rejection);
    }

    [Fact]
    public void Buy_AllowsOnePendingOrderPerContract_AndTwentyInAll()
    {
        var account = Started();
        Assert.Equal(PracticeRejection.None, Buy(account).Rejection);
        Assert.Equal(PracticeRejection.OrderAlreadyPending, Buy(account).Rejection);
        for (var i = 1; i < PracticeAccount.MaximumPendingOrders; i++)
            Assert.Equal(PracticeRejection.None, Buy(account, contract: Contract(Guid.NewGuid())).Rejection);
        Assert.Equal(PracticeRejection.TooManyOrders, Buy(account, contract: Contract(Guid.NewGuid())).Rejection);
    }

    [Fact]
    public void Buy_CountsPendingBuysTowardsTheTwentyPositions()
    {
        var account = Started();
        var contracts = Enumerable.Range(0, 19).Select(_ => Contract(Guid.NewGuid())).ToArray();
        foreach (var contract in contracts) Buy(account, contract: contract);
        account.ProcessEndOfDay(Day(Tuesday, [.. contracts.Select(contract => Quote(100m, 5, contract: contract))]), Fees, Evening(Tuesday));
        Assert.Equal(19, account.OpenPositions.Count());

        Assert.Equal(PracticeRejection.None, Buy(account, contract: Contract(Guid.NewGuid()), on: Wednesday).Rejection);
        Assert.Equal(PracticeRejection.TooManyOrders, Buy(account, contract: Contract(Guid.NewGuid()), on: Wednesday).Rejection);
        // Adding to a position opens no other one.
        Assert.Equal(PracticeRejection.None, Buy(account, contract: contracts[0], on: Wednesday).Rejection);
    }

    [Fact]
    public void Sell_NeedsAnOpenPosition_WithContractsOfAnEarlierTradingDate()
    {
        var account = Started();
        Assert.Equal(PracticeRejection.NoOpenPosition, Sell(account, 1, 100m, Tuesday).Rejection);
        Buy(account, quantity: 3);
        account.ProcessEndOfDay(Day(Tuesday, Quote(140m, 5)), Fees, Evening(Tuesday));

        var position = account.OpenPositions.Single();
        Assert.Equal((0, 3), (account.SellableQuantity(position, Tuesday), account.SellableQuantity(position, Wednesday)));
        Assert.Equal(PracticeRejection.NotSellable, Sell(account, 1, 100m, Tuesday).Rejection);
        Assert.Equal(PracticeRejection.NotSellable, Sell(account, 4, 100m, Wednesday).Rejection);
        Assert.Equal(PracticeRejection.None, Sell(account, 2, 100m, Wednesday).Rejection);
        Assert.Equal((2, 1), (account.ReservedQuantity(position), account.SellableQuantity(position, Wednesday)));
        Assert.Equal(PracticeRejection.OrderAlreadyPending, Sell(account, 1, 100m, Wednesday).Rejection);
    }

    [Fact]
    public void Sell_BoughtTodayInTheSession_IsNotPossibleToday_NorAtTheEndOfTheDay()
    {
        var account = Started();
        Buy(account, quantity: 2);
        account.ProcessSession(Books(Book(ask: 140m, depth: 5)), At(Tuesday, "10:05"), At(Tuesday, "10:06"), Fees);
        Assert.Single(account.OpenPositions);
        Assert.Equal(PracticeRejection.NotSellable, Sell(account, 1, 1m, Tuesday, "11:59").Rejection);

        // After the cut-off the order belongs to Wednesday, so Tuesday's close cannot fill it.
        Assert.Equal(Wednesday, Sell(account, 2, 1m, Tuesday, "12:00").Order!.TradingDate);
        account.ProcessEndOfDay(Day(Tuesday, Quote(140m, 5, bid: 139m, bidDepth: 9)), Fees, Evening(Tuesday));
        Assert.Single(account.PendingOrders);
        Assert.Equal(2, account.OpenPositions.Single().Quantity);
    }

    [Fact]
    public void Sell_OnTheExpiryDateIsPossible_AfterItNot()
    {
        var account = Holding(quantity: 2, expiry: Wednesday);
        Assert.Equal(PracticeRejection.ContractExpired, Sell(account, 1, 1m, Wednesday, "12:00").Rejection);
        Assert.Equal(PracticeRejection.None, Sell(account, 2, 100m, Wednesday).Rejection);
        account.ProcessEndOfDay(
            Day(Wednesday, Quote(null, null, bid: 120m, bidDepth: 2, date: Wednesday, contract: Contract(expiry: Wednesday))), Fees, Evening(Wednesday));
        Assert.Equal(PracticeClosing.Sold, account.Positions.Single().State.Closing);
    }

    [Fact]
    public void Sell_PaysTheBidAfterTheFee_AndTakesTheCostProportionallyWithoutLosingARial()
    {
        var account = Holding(quantity: 3, ask: 101m, contract: Contract(size: 1));
        // 303 + fee 1 = 304 rial of cost.
        Assert.Equal(304m, account.OpenPositions.Single().Cost.Amount);
        var cash = account.Cash.Amount;

        Sell(account, 1, 100m, Wednesday);
        account.ProcessEndOfDay(Day(Wednesday, Quote(null, null, bid: 110m, bidDepth: 1, date: Wednesday, contract: Contract(size: 1))), Fees, Evening(Wednesday));
        Assert.Equal((2, 203m), (account.OpenPositions.Single().Quantity, account.OpenPositions.Single().Cost.Amount));
        Assert.Equal(cash + 110m - 1m, account.Cash.Amount);

        Sell(account, 2, 100m, Saturday);
        account.ProcessEndOfDay(Day(Saturday, Quote(null, null, bid: 100m, bidDepth: 2, date: Saturday, contract: Contract(size: 1))), Fees, Evening(Saturday));
        Assert.Empty(account.OpenPositions);
        Assert.Equal([101m, 203m], account.NewEvents.Where(item => item.Kind == PracticeEventKind.Sold).Select(item => item.Details.Cost!.Value.Amount));
        Assert.Equal(cash + 109m + 199m, account.Cash.Amount);
    }

    [Theory]
    [InlineData(null, 5L, false, PracticeOrderOutcome.NoBuyer)]
    [InlineData(120d, 0L, false, PracticeOrderOutcome.NoBuyer)]
    [InlineData(119.99d, 5L, false, PracticeOrderOutcome.BeyondLimit)]
    [InlineData(120d, 1L, false, PracticeOrderOutcome.DepthTooSmall)]
    [InlineData(120d, 2L, true, PracticeOrderOutcome.Halted)]
    [InlineData(120d, 2L, false, PracticeOrderOutcome.Filled)]
    public void Sell_EndsWithItsReason_AndReleasesItsContracts(double? bid, long? depth, bool halted, PracticeOrderOutcome expected)
    {
        var account = Holding(quantity: 2);
        Sell(account, 2, 120m, Wednesday);
        account.ProcessEndOfDay(
            Day(Wednesday, Quote(null, null, bid: (decimal?)bid, bidDepth: depth, date: Wednesday, halted: halted)), Fees, Evening(Wednesday));

        Assert.Equal(expected, account.Orders.Last().Outcome);
        if (expected == PracticeOrderOutcome.Filled) Assert.Empty(account.OpenPositions);
        else Assert.Equal(2, account.SellableQuantity(account.OpenPositions.Single(), Saturday));
    }

    [Fact]
    public void Cancel_ReleasesTheReserve_AndIsRefusedOnceTheCloseMayBeKnown()
    {
        var account = Started();
        var order = Buy(account, quantity: 2).Order!;
        Assert.Equal(PracticeRejection.AwaitingJudgement, account.Cancel(order.Id, At(Tuesday, "12:00"), []).Rejection);
        Assert.Equal(PracticeRejection.OrderNotFound, account.Cancel(Guid.NewGuid(), At(Tuesday, "11:00"), []).Rejection);
        Assert.Equal(PracticeRejection.None, account.Cancel(order.Id, At(Tuesday, "11:59"), []).Rejection);
        Assert.Equal((0m, PracticeOrderStatus.Cancelled), (account.Reserved.Amount, order.Status));
        Assert.Equal(PracticeRejection.None, account.Cancel(order.Id, At(Tuesday, "13:00"), []).Rejection);
    }

    [Fact]
    public void Cancel_OfAnOrderThatWaits_IsOpenAgainAfterItsDateWasProcessed()
    {
        var account = Started();
        var order = Buy(account).Order!;
        Assert.Equal(PracticeRejection.AwaitingJudgement, account.Cancel(order.Id, At(Tuesday, "23:00"), [Tuesday]).Rejection);
        account.ProcessEndOfDay(Day(Tuesday), Fees, Evening(Tuesday));
        Assert.True(order.IsPending);
        Assert.Equal(PracticeRejection.None, account.Cancel(order.Id, At(Tuesday, "23:00"), [Tuesday]).Rejection);
    }

    // ── Fill checks ──────────────────────────────────────────────────────────

    [Fact]
    public void EndOfDay_FillsAtTheAsk_ReleasesTheReserve_AndValuesAtTheMarketPrice()
    {
        var account = Started();
        Buy(account, quantity: 2, limit: 150m);

        Assert.True(account.ProcessEndOfDay(Day(Tuesday, Quote(ask: 140m, depth: 2, price: 138m)), Fees, Evening(Tuesday)));

        var order = Assert.Single(account.Orders);
        Assert.Equal((PracticeOrderStatus.Filled, 140m, 280m), (order.Status, order.State.FillPrice!.Value, order.State.Fee!.Value.Amount));
        Assert.Equal((1_000_000_000m - 280_280m, 0m), (account.Cash.Amount, account.Reserved.Amount));
        var position = Assert.Single(account.Positions);
        Assert.Equal((2, 280_280m, 276_000m), (position.Quantity, position.Cost.Amount, position.Value!.Value.Amount));
        var record = Assert.Single(account.NewDailyRecords);
        Assert.Equal((Tuesday, account.Cash, new Rial(276_000m), 0), (record.Date, record.Cash, record.PositionsValue, record.PositionsNotCurrent));
        Assert.Equal(account.Cash, account.NewLedgerEntries.Aggregate(Rial.Zero, (sum, entry) => sum + entry.Amount));
    }

    [Theory]
    [InlineData(null, 5L, false, PracticeOrderOutcome.NoSeller)]
    [InlineData(140d, 0L, false, PracticeOrderOutcome.NoSeller)]
    [InlineData(140d, null, false, PracticeOrderOutcome.NoSeller)]
    [InlineData(150.01d, 5L, false, PracticeOrderOutcome.BeyondLimit)]
    [InlineData(150d, 1L, false, PracticeOrderOutcome.DepthTooSmall)]
    [InlineData(140d, 5L, true, PracticeOrderOutcome.Halted)]
    [InlineData(150d, 2L, false, PracticeOrderOutcome.Filled)]
    public void EndOfDay_EndsEveryBuyWithItsReason(double? ask, long? depth, bool halted, PracticeOrderOutcome expected)
    {
        var account = Started();
        Buy(account, quantity: 2, limit: 150m);
        account.ProcessEndOfDay(Day(Tuesday, Quote((decimal?)ask, depth, halted: halted)), Fees, Evening(Tuesday));

        Assert.Equal(expected, Assert.Single(account.Orders).Outcome);
        Assert.Equal(0m, account.Reserved.Amount);
        if (expected != PracticeOrderOutcome.Filled) Assert.Equal(1_000_000_000m, account.Cash.Amount);
    }

    [Fact]
    public void EndOfDay_NeverUsesAnEarlierDateOrAnUnusableRow()
    {
        var account = Started();
        Buy(account, at: "12:00");

        // The order belongs to Wednesday: Tuesday's row, already known to the user, is not for it.
        Assert.False(account.ProcessEndOfDay(Day(Tuesday, Quote(ask: 1m, depth: 100)), Fees, Evening(Tuesday)));
        // A row computed outside its window (BUG-073) or of another date is not used either.
        Assert.True(account.ProcessEndOfDay(Day(Wednesday, Quote(ask: 1m, depth: 100, date: Wednesday, usable: false)), Fees, Evening(Wednesday)));
        Assert.True(account.ProcessEndOfDay(Day(Saturday, Quote(ask: 1m, depth: 100, date: Wednesday)), Fees, Evening(Saturday)));
        Assert.Equal(2, Assert.Single(account.PendingOrders).State.DatesWithoutRow);
    }

    [Fact]
    public void EndOfDay_WaitsFiveDatesWithoutARow_ThenEndsWithoutData()
    {
        var account = Started();
        Buy(account);
        var date = Tuesday;
        for (var i = 1; i <= PracticeOrder.MaximumDatesWithoutRow; i++, date = PracticeCalendar.NextSessionDay(date))
        {
            Assert.Single(account.PendingOrders);
            Assert.True(account.ProcessEndOfDay(Day(date), Fees, Evening(date)));
        }

        Assert.Equal(PracticeOrderOutcome.NoData, Assert.Single(account.Orders).Outcome);
    }

    [Fact]
    public void EndOfDay_EndsAnOrderWhoseContractChangedOrReachedItsExpiry()
    {
        var changed = Started();
        Buy(changed);
        changed.ProcessEndOfDay(Day(Tuesday, Quote(ask: 100m, depth: 5) with { Strike = 1_300m }), Fees, Evening(Tuesday));
        Assert.Equal(PracticeOrderOutcome.ContractChanged, Assert.Single(changed.Orders).Outcome);
        Assert.Equal(0m, changed.Reserved.Amount);

        var late = Started();
        Buy(late, contract: Contract(expiry: Wednesday));
        late.ProcessEndOfDay(Day(Tuesday), Fees, Evening(Tuesday));
        late.ProcessEndOfDay(Day(Wednesday, Quote(ask: 100m, depth: 5, date: Wednesday)), Fees, Evening(Wednesday));
        Assert.Equal(PracticeOrderOutcome.Expired, Assert.Single(late.Orders).Outcome);
    }

    [Fact]
    public void EndOfDay_KeepsTheLastPriceWithItsDate_WhenADateHasNoMarketPrice()
    {
        var account = Started();
        Buy(account);
        account.ProcessEndOfDay(Day(Tuesday, Quote(ask: 140m, depth: 5, price: 138m)), Fees, Evening(Tuesday));
        account.ProcessEndOfDay(Day(Wednesday, Quote(ask: null, depth: null, price: null, date: Wednesday)), Fees, Evening(Wednesday));

        Assert.Equal(Tuesday, Assert.Single(account.Positions).LastPriceDate);
        Assert.Equal((138_000m, 1), (account.NewDailyRecords[1].PositionsValue.Amount, account.NewDailyRecords[1].PositionsNotCurrent));
    }

    [Fact]
    public void EndOfDay_ProcessesADateOnce_AndAnOlderDateNever()
    {
        var account = Started();
        Buy(account);
        Assert.True(account.ProcessEndOfDay(Day(Wednesday, Quote(ask: 140m, depth: 5, date: Wednesday)), Fees, Evening(Wednesday)));
        Assert.False(account.ProcessEndOfDay(Day(Wednesday, Quote(ask: 140m, depth: 5, date: Wednesday)), Fees, Evening(Wednesday)));
        Assert.False(account.ProcessEndOfDay(Day(Tuesday, Quote(ask: 140m, depth: 5)), Fees, Evening(Wednesday)));
        Assert.Single(account.NewDailyRecords);
    }

    [Fact]
    public void Session_FillsOnceAtTheBookOfASyncThatStartedAfterTheOrder()
    {
        var account = Started();
        var order = Buy(account, quantity: 2, at: "10:00").Order!;

        // Started before, or exactly when, the order was made: that book may be what the user was looking at.
        Assert.Empty(account.ProcessSession(Books(Book(140m, 5)), At(Tuesday, "09:59:59"), At(Tuesday, "10:01"), Fees));
        Assert.Empty(account.ProcessSession(Books(Book(140m, 5)), At(Tuesday, "10:00"), At(Tuesday, "10:01"), Fees));
        Assert.Single(account.ProcessSession(Books(Book(140m, 5)), At(Tuesday, "10:00:01"), At(Tuesday, "10:01"), Fees));

        Assert.Equal((PracticeOrderOutcome.Filled, Tuesday), (order.Outcome, order.State.DecidedOn!.Value));
        Assert.Equal(1_000_000_000m - 280_280m, account.Cash.Amount);
        Assert.Equal((2, Tuesday), (account.OpenPositions.Single().Quantity, account.OpenPositions.Single().OpenedOn));
    }

    [Theory]
    [InlineData(null, 5L, PracticeOrderOutcome.NoSeller)]
    [InlineData(151d, 5L, PracticeOrderOutcome.BeyondLimit)]
    [InlineData(140d, 1L, PracticeOrderOutcome.DepthTooSmall)]
    public void Session_KeepsItsOwnReason_JudgesOnce_AndLeavesTheOrderForTheClose(double? ask, long depth, PracticeOrderOutcome expected)
    {
        var account = Started();
        var order = Buy(account, quantity: 2).Order!;
        Assert.Single(account.ProcessSession(Books(Book((decimal?)ask, depth)), At(Tuesday, "10:05"), At(Tuesday, "10:06"), Fees));
        Assert.True(order.IsPending);
        Assert.Equal(expected, order.State.SessionOutcome);
        Assert.Empty(account.ProcessSession(Books(Book(1m, 100)), At(Tuesday, "10:10"), At(Tuesday, "10:11"), Fees));

        account.ProcessEndOfDay(Day(Tuesday, Quote(140m, 5)), Fees, Evening(Tuesday));
        Assert.Equal((PracticeOrderOutcome.Filled, expected), (order.Outcome, order.State.SessionOutcome));
    }

    [Theory]
    [InlineData("2026-11-30", "2026-12-01", "10:01")] // the underlying has no quote today: a holiday
    [InlineData(null, "2026-12-01", "10:01")]
    [InlineData("2026-12-01", "2026-11-30", "10:01")] // the level did not change today
    [InlineData("2026-12-01", "2026-12-01", "08:44:59")] // before the pre-opening: left over from an earlier day
    [InlineData("2026-12-01", "2026-12-01", "10:05:01")] // after the sync started: yesterday's late change
    public void Session_LeavesAStaleBookForALaterSync(string? quotedOn, string observedOn, string providerTime)
    {
        var account = Started();
        var order = Buy(account).Order!;
        var book = Book(1m, 100) with
        {
            UnderlyingQuotedOn = quotedOn is null ? null : DateOnly.Parse(quotedOn),
            ObservedAt = At(DateOnly.Parse(observedOn), "10:02"),
            ProviderTime = TimeOnly.Parse(providerTime)
        };
        Assert.Empty(account.ProcessSession(Books(book), At(Tuesday, "10:05"), At(Tuesday, "10:06"), Fees));
        Assert.Null(order.State.SessionCheckedAt);
    }

    [Theory]
    [InlineData("08:45", true)]
    [InlineData("10:05", true)]
    public void Session_AcceptsTheBoundsOfTheProviderTime(string providerTime, bool judged)
    {
        var account = Started();
        Buy(account);
        var book = Book(140m, 5) with { ProviderTime = TimeOnly.Parse(providerTime) };
        Assert.Equal(judged, account.ProcessSession(Books(book), At(Tuesday, "10:05"), At(Tuesday, "10:06"), Fees).Count == 1);
    }

    [Fact]
    public void Session_IgnoresFutureOrders_OtherTermsAndProcessedDates()
    {
        var future = Started();
        Buy(future, at: "12:05");
        Assert.Empty(future.ProcessSession(Books(Book(1m, 100)), At(Tuesday, "12:20"), At(Tuesday, "12:21"), Fees));

        var changed = Started();
        Buy(changed);
        changed.ProcessSession(Books(Book(1m, 100) with { Strike = 1_300m }), At(Tuesday, "10:05"), At(Tuesday, "10:06"), Fees);
        Assert.Equal(PracticeOrderOutcome.ContractChanged, changed.PendingOrders.Single().State.SessionOutcome);

        var processed = Started();
        Buy(processed);
        processed.ProcessEndOfDay(Day(Tuesday), Fees, Evening(Tuesday));
        Assert.Empty(processed.ProcessSession(Books(Book(1m, 100)), At(Tuesday, "12:29"), At(Tuesday, "12:30"), Fees));
    }

    [Fact]
    public void Session_DoesNotAddToAPositionThatIsStillOnOldTerms()
    {
        var account = Holding(quantity: 1);
        var contract = Contract().WithTerms(1_300m, 1_100, Expiry);
        Assert.Equal(PracticeRejection.None, Buy(account, contract: contract, on: Wednesday).Rejection);
        var book = Book(140m, 5, on: Wednesday) with { Strike = 1_300m, Size = 1_100 };
        Assert.Empty(account.ProcessSession(Books(book), At(Wednesday, "10:05"), At(Wednesday, "10:06"), Fees));

        // The end-of-day step changes the position first and then fills.
        account.ProcessEndOfDay(
            Day(Wednesday, Quote(140m, 5, date: Wednesday) with { Strike = 1_300m, Size = 1_100 }), Fees, Evening(Wednesday));
        var position = account.OpenPositions.Single();
        Assert.Equal((2, 1_100), (position.Quantity, position.Contract.Size));
    }

    // ── Term changes ─────────────────────────────────────────────────────────

    [Fact]
    public void TermChange_KeepsTheCost_UsesTheNewSize_AndIsInTheHistory()
    {
        var account = Holding(quantity: 2, price: 138m);
        var cost = account.OpenPositions.Single().Cost;
        Sell(account, 1, 100m, Wednesday);
        var newExpiry = Expiry.AddDays(10);
        account.ProcessEndOfDay(
            Day(Wednesday, Quote(null, null, price: 120m, bid: 110m, bidDepth: 9, date: Wednesday) with
            {
                Strike = 1_200m, Size = 1_150, Expiry = newExpiry
            }), Fees, Evening(Wednesday));

        var position = account.OpenPositions.Single();
        Assert.Equal((cost, 1_150, newExpiry), (position.Cost, position.Contract.Size, position.Contract.Expiry));
        Assert.Equal(120m * 1_150 * 2, position.Value!.Value.Amount);
        Assert.Equal(PracticeOrderOutcome.ContractChanged, account.Orders.Last().Outcome);
        var change = account.NewEvents.Single(item => item.Kind == PracticeEventKind.TermsChanged).Details;
        Assert.Equal((new PracticeTerms(1_400m, 1_000, Expiry), new PracticeTerms(1_200m, 1_150, newExpiry)), (change.Before, change.After));
    }

    [Fact]
    public void TermChange_WithoutANewPrice_ScalesTheLastOneToTheNewSize()
    {
        var account = Holding(quantity: 1, price: 138m);
        account.ProcessEndOfDay(Day(Wednesday, Quote(null, null, price: null, date: Wednesday) with { Size = 2_000 }), Fees, Evening(Wednesday));
        var position = account.OpenPositions.Single();
        Assert.Equal((69m, 138_000m, Tuesday), (position.LastPrice!.Value, position.Value!.Value.Amount, position.LastPriceDate!.Value));
    }

    // ── Expiry ───────────────────────────────────────────────────────────────

    [Fact]
    public void Expiry_WithoutARequest_LapsesAtZero_AndEndsThePendingSell()
    {
        var account = Holding(quantity: 2, expiry: Wednesday);
        var cash = account.Cash;
        Sell(account, 1, 500m, Wednesday);
        // No row of the contract: the sell waits, but there is nothing left to sell.
        account.ProcessEndOfDay(DayWithUnderlying(Wednesday, 2_000m), Fees, Evening(Wednesday));

        Assert.Equal(PracticeClosing.Lapsed, account.Positions.Single().State.Closing);
        Assert.Equal((cash, PracticeOrderOutcome.Expired), (account.Cash, account.Orders.Last().Outcome));
        Assert.Null(account.EarliestDateToProcess);
        Assert.Equal(0m, account.NewDailyRecords[^1].PositionsValue.Amount);
    }

    [Theory]
    [InlineData(PracticeOptionSide.Call, false, 1_500)]
    [InlineData(PracticeOptionSide.Call, false, 1_733)]
    [InlineData(PracticeOptionSide.Call, true, 1_500)]
    [InlineData(PracticeOptionSide.Put, false, 1_200)]
    [InlineData(PracticeOptionSide.Put, false, 1_111)]
    [InlineData(PracticeOptionSide.Put, true, 1_200)]
    public void Expiry_WithARequest_SettlesToTheFigureOfFeature171(PracticeOptionSide side, bool fund, int underlyingPrice)
    {
        var contract = Contract(side: side, fund: fund, expiry: Wednesday);
        var account = Holding(quantity: 3, contract: contract, ask: 140m);
        var position = account.OpenPositions.Single();
        Assert.Equal(PracticeRejection.None,
            account.RequestExercise(position.Id, underlyingPrice, false, Fees, At(Wednesday, "11:59")).Rejection);
        var start = account.Cash.Amount - -position.Cost.Amount;
        account.ProcessEndOfDay(DayWithUnderlying(Wednesday, underlyingPrice), Fees, Evening(Wednesday));

        Assert.Equal(PracticeClosing.Exercised, account.Positions.Single().State.Closing);
        Assert.True(ScenarioAxes.TryCreate(0, [], [], [], out var axes) == ScenarioAxesRejection.None);
        var right = side == PracticeOptionSide.Call ? OptionRight.Call : OptionRight.Put;
        var scenario = OptionScenarioCalculator.Calculate(new OptionScenarioInputs(
            new ListedOptionTerms(right, 1_400m, 1_000, Wednesday), underlyingPrice, Wednesday, null, 0.5,
            OptionPosition.Create(OptionStance.Long, right, 3, 140),
            new OptionTradingCosts(Fees.Trade, Fees.Exercise, fund ? 0m : Fees.TransferTax), axes!, null));
        var expected = scenario.Nodes.First(node => node.Move == 0 && node.DayOffset == 0);
        Assert.True(expected.Exercised);
        Assert.Equal(Math.Round((decimal)expected.ProfitLoss), account.Cash.Amount - start);
    }

    [Fact]
    public void Expiry_WithARequestButWithoutTheCash_LapsesWithThatReason()
    {
        // 1,000 × 1,400 = 1,400,000 and the fee of 700 are needed; 1,400,699 are free.
        var account = Holding(quantity: 1, expiry: Wednesday, balance: 1_400_699m + 140_140m);
        account.RequestExercise(account.OpenPositions.Single().Id, 2_000m, false, Fees, At(Wednesday, "09:30"));
        account.ProcessEndOfDay(DayWithUnderlying(Wednesday, 2_000m), Fees, Evening(Wednesday));
        Assert.Equal(PracticeClosing.LapsedInsufficientCash, account.Positions.Single().State.Closing);
        Assert.Equal(1_400_699m, account.Cash.Amount);

        var enough = Holding(quantity: 1, expiry: Wednesday, balance: 1_400_700m + 140_140m);
        enough.RequestExercise(enough.OpenPositions.Single().Id, 2_000m, false, Fees, At(Wednesday, "09:30"));
        enough.ProcessEndOfDay(DayWithUnderlying(Wednesday, 2_000m), Fees, Evening(Wednesday));
        Assert.Equal((PracticeClosing.Exercised, 2_000_000m), (enough.Positions.Single().State.Closing!.Value, enough.Cash.Amount));
    }

    [Fact]
    public void Expiry_LeavesTheReserveOfPendingBuysAlone()
    {
        var account = Holding(quantity: 1, expiry: Wednesday, balance: 1_400_700m + 140_140m);
        Buy(account, contract: Contract(Guid.NewGuid()), quantity: 1, limit: 1m, on: Wednesday);
        account.RequestExercise(account.OpenPositions.Single().Id, 2_000m, false, Fees, At(Wednesday, "09:30"));
        account.ProcessEndOfDay(DayWithUnderlying(Wednesday, 2_000m), Fees, Evening(Wednesday));
        Assert.Equal(PracticeClosing.LapsedInsufficientCash, account.Positions.Single().State.Closing);
        Assert.Single(account.PendingOrders);
    }

    [Fact]
    public void Expiry_WithoutAPriceOfTheUnderlying_WaitsForTheFirstLaterDate()
    {
        var account = Holding(quantity: 1, expiry: Wednesday);
        account.RequestExercise(account.OpenPositions.Single().Id, 2_000m, false, Fees, At(Wednesday, "09:30"));
        account.ProcessEndOfDay(Day(Wednesday), Fees, Evening(Wednesday));
        Assert.True(account.OpenPositions.Single().ExerciseRequested);
        account.ProcessEndOfDay(DayWithUnderlying(Saturday, 1_600m), Fees, Evening(Saturday));
        Assert.Equal((PracticeClosing.Exercised, Saturday),
            (account.Positions.Single().State.Closing!.Value, account.Positions.Single().State.ClosedOn!.Value));
        Assert.Equal(1_600m, account.NewEvents[^1].Details.UnderlyingPrice);
    }

    [Fact]
    public void Expiry_WithoutAPriceForTenDates_ClosesAtItsCost()
    {
        var account = Holding(quantity: 1, expiry: Wednesday);
        var date = Wednesday;
        for (var i = 1; i <= PracticePosition.MaximumDatesAwaitingPrice; i++, date = PracticeCalendar.NextSessionDay(date))
        {
            Assert.Single(account.OpenPositions);
            account.ProcessEndOfDay(Day(date), Fees, Evening(date));
        }

        Assert.Equal(PracticeClosing.ClosedWithoutData, account.Positions.Single().State.Closing);
        Assert.Equal(1_000_000_000m, account.Cash.Amount);
    }

    [Fact]
    public void ExerciseRequest_OutOfTheMoneyOrWithoutAPrice_NeedsTheAcceptedLoss()
    {
        var account = Holding(quantity: 1, expiry: Wednesday);
        var id = account.OpenPositions.Single().Id;
        var now = At(Wednesday, "10:00");
        var refused = account.RequestExercise(id, 1_300m, false, Fees, now);
        // 1,300,000 − 1,400,000 − 700.
        Assert.Equal((PracticeRejection.LossNotAccepted, -100_700m), (refused.Rejection, refused.Estimate!.Value.Amount));
        Assert.Equal(PracticeRejection.LossNotAccepted, account.RequestExercise(id, 1_400m, false, Fees, now).Rejection);
        Assert.Equal(PracticeRejection.LossNotAccepted, account.RequestExercise(id, null, false, Fees, now).Rejection);
        Assert.False(account.OpenPositions.Single().ExerciseRequested);
        Assert.Equal(PracticeRejection.None, account.RequestExercise(id, 1_300m, true, Fees, now).Rejection);
        Assert.True(account.OpenPositions.Single().ExerciseRequested);

        account.ProcessEndOfDay(DayWithUnderlying(Wednesday, 1_300m), Fees, Evening(Wednesday));
        Assert.Equal(1_000_000_000m - 140_140m - 100_700m, account.Cash.Amount);
    }

    [Fact]
    public void ExerciseRequest_IsOpenUntilTheCutOffOfTheExpiryDate_AndCanBeRepeated()
    {
        var account = Holding(quantity: 1, expiry: Wednesday);
        var id = account.OpenPositions.Single().Id;
        Assert.Equal(PracticeRejection.ExerciseClosed, account.RequestExercise(id, 2_000m, false, Fees, At(Wednesday, "12:00")).Rejection);
        Assert.Equal(PracticeRejection.None, account.RequestExercise(id, 2_000m, false, Fees, At(Wednesday, "11:59")).Rejection);
        Assert.Equal(PracticeRejection.None, account.RequestExercise(id, 2_000m, false, Fees, At(Wednesday, "12:30")).Rejection);
        Assert.Equal(PracticeRejection.ExerciseClosed, account.WithdrawExercise(id, At(Wednesday, "12:00")).Rejection);
        Assert.Equal(PracticeRejection.None, account.WithdrawExercise(id, At(Wednesday, "11:59")).Rejection);
        Assert.Equal(PracticeRejection.None, account.WithdrawExercise(id, At(Wednesday, "12:30")).Rejection);
        Assert.False(account.OpenPositions.Single().ExerciseRequested);
        Assert.Equal(PracticeRejection.NoOpenPosition, account.RequestExercise(Guid.NewGuid(), 1m, true, Fees, At(Wednesday, "10:00")).Rejection);
        Assert.Equal([PracticeEventKind.ExerciseRequested, PracticeEventKind.ExerciseWithdrawn],
            account.NewEvents.Skip(1).Select(item => item.Kind));
    }

    [Theory]
    [InlineData(PracticeOptionSide.Call, false)]
    [InlineData(PracticeOptionSide.Put, false)]
    [InlineData(PracticeOptionSide.Put, true)]
    public void BreakEvenLine_GivesTheFigureOfFeature170(PracticeOptionSide side, bool fund)
    {
        var (atZero, perRial) = PracticeSettlement.BreakEvenLine(Contract(side: side, fund: fund), Fees);
        var expected = ContractAnalyticsCalculator.BreakEven(
            side == PracticeOptionSide.Call ? OptionRight.Call : OptionRight.Put, 1_400, 137,
            new OptionTradingCosts(Fees.Trade, Fees.Exercise, fund ? 0m : Fees.TransferTax));
        Assert.Equal((decimal)expected, atZero + perRial * 137m, 4);
    }

    // ── Reset ────────────────────────────────────────────────────────────────

    [Fact]
    public void Reset_ClosesTheCycle_AndStartsTheNextOneWithTheFullBalance()
    {
        var account = Holding(quantity: 2);
        var order = Buy(account, contract: Contract(Guid.NewGuid()), on: Wednesday).Order!;
        Sell(account, 1, 100m, Wednesday);
        Assert.Equal(PracticeRejection.None, account.Reset(1, new Rial(1_000_000_000m), At(Wednesday, "11:00"), []));

        Assert.Equal((2, 1_000_000_000m, 0m), (account.Cycle, account.Cash.Amount, account.Reserved.Amount));
        Assert.Equal((PracticeOrderStatus.Cancelled, PracticeOrderOutcome.Reset), (order.Status, order.Outcome));
        Assert.Equal(PracticeClosing.Reset, account.Positions.Single().State.Closing);
        Assert.Empty(account.OpenPositions);
        Assert.Equal(account.Cash, account.NewLedgerEntries.Aggregate(Rial.Zero, (sum, entry) => sum + entry.Amount));
        Assert.Equal(0m, account.NewLedgerEntries.Where(entry => entry.Cycle == 1).Sum(entry => entry.Amount.Amount));
    }

    [Fact]
    public void Reset_IsAllowedOncePerThirtyDays_AndRepeatingItChangesNothing()
    {
        var account = Started();
        var first = At(Tuesday, "11:00");
        Assert.Equal(PracticeRejection.None, account.Reset(1, new Rial(1_000_000m), first, []));
        Assert.Equal(PracticeRejection.None, account.Reset(1, new Rial(1_000_000m), first, []));
        Assert.Equal(2, account.Cycle);
        Assert.Equal(PracticeRejection.ResetTooSoon, account.Reset(2, new Rial(1_000_000m), At(Tuesday.AddDays(30), "10:59:59"), []));
        Assert.Equal(PracticeRejection.None, account.Reset(2, new Rial(1_000_000m), At(Tuesday.AddDays(30), "11:00"), []));
        Assert.Equal(3, account.Cycle);
    }

    [Fact]
    public void Reset_IsRefusedWhileAnOrderAwaitsItsJudgement()
    {
        var account = Started();
        Buy(account);
        Assert.Equal(PracticeRejection.AwaitingJudgement, account.Reset(1, new Rial(1_000_000m), At(Tuesday, "12:00"), []));
        Assert.Equal(1, account.Cycle);
        // An order of the next date can still be withdrawn, so it does not block.
        var next = Started();
        Buy(next, at: "12:00");
        Assert.Equal(PracticeRejection.None, next.Reset(1, new Rial(1_000_000m), At(Tuesday, "12:10"), []));
    }

    [Fact]
    public void Reset_OnAProcessedDate_DoesNotProcessItTwice()
    {
        var account = Holding(quantity: 1);
        account.Reset(1, new Rial(1_000_000m), Evening(Tuesday), []);
        Buy(account, on: Wednesday);
        Assert.False(account.ProcessEndOfDay(Day(Tuesday, Quote(1m, 100)), Fees, Evening(Tuesday)));
    }

    // ── AC-03 ────────────────────────────────────────────────────────────────

    [Fact]
    public void CashEqualsTheLedger_AndReservesAreNeverMoreThanWhatIsThere_InARandomSequence()
    {
        var kinds = new HashSet<PracticeEventKind>();
        var outcomes = new HashSet<PracticeOrderOutcome>();
        for (var seed = 0; seed < 400; seed++)
        {
            var random = new Random(seed);
            var contracts = Enumerable.Range(0, 6).Select(index => Contract(
                Guid.NewGuid(), size: random.Next(1, 3) * 500, expiry: Tuesday.AddDays(3 + random.Next(30)),
                side: index % 2 == 0 ? PracticeOptionSide.Call : PracticeOptionSide.Put, fund: index == 5)).ToArray();
            var account = Started(balance: random.Next(2_000_000, 20_000_000));
            var date = Tuesday;
            for (var day = 0; day < 40; day++, date = PracticeCalendar.NextSessionDay(date))
            {
                var morning = At(date, $"{9 + random.Next(3):00}:{random.Next(60):00}");
                for (var i = random.Next(0, 4); i > 0; i--)
                {
                    var contract = contracts[random.Next(contracts.Length)];
                    if (random.Next(2) == 0)
                        account.PlaceBuy(contract, random.Next(1, 6), random.Next(1, 400), null, Guid.NewGuid().ToString("N"), date, Fees, morning);
                    else
                        account.PlaceSell(contract.InstrumentId, random.Next(1, 4), random.Next(1, 300), null, Guid.NewGuid().ToString("N"), morning);
                    Check(account, seed);
                }

                if (random.Next(5) == 0 && account.PendingOrders.FirstOrDefault() is { } order)
                    account.Cancel(order.Id, At(date, "11:59"), []);
                foreach (var position in account.OpenPositions.ToArray())
                    if (random.Next(3) == 0)
                        account.RequestExercise(position.Id, random.Next(1_000, 1_800), true, Fees, At(date, "11:00"));
                    else if (random.Next(6) == 0)
                        account.WithdrawExercise(position.Id, At(date, "11:30"));
                Check(account, seed);

                if (random.Next(3) == 0)
                    account.ProcessSession(
                        contracts.ToDictionary(contract => contract.InstrumentId, contract =>
                            Book(random.Next(3) == 0 ? null : random.Next(1, 40_000) / 100m, random.Next(0, 6), date, contract) with
                            {
                                ProviderTime = new TimeOnly(10, 0)
                            }),
                        At(date, "12:25"), At(date, "12:26"), Fees);
                Check(account, seed);

                if (random.Next(10) == 0)
                    for (var i = 0; i < contracts.Length; i++)
                        if (random.Next(6) == 0)
                            contracts[i] = contracts[i].WithTerms(contracts[i].Strike + random.Next(1, 50), contracts[i].Size + random.Next(1, 90), contracts[i].Expiry);
                var quotes = contracts.Where(_ => random.Next(4) > 0).Select(contract => Quote(
                    random.Next(3) == 0 ? null : random.Next(1, 40_000) / 100m, random.Next(0, 6),
                    price: random.Next(3) == 0 ? null : random.Next(1, 400), bid: random.Next(3) == 0 ? null : random.Next(1, 40_000) / 100m,
                    bidDepth: random.Next(0, 6), date: date, halted: random.Next(8) == 0, usable: random.Next(8) != 0, contract: contract)).ToArray();
                var prices = random.Next(3) == 0 ? [] : new Dictionary<Guid, decimal> { [Underlying] = random.Next(100_000, 180_000) / 100m };
                account.ProcessEndOfDay(new PracticeDay(date, quotes.ToDictionary(quote => quote.ContractInstrumentId), prices), Fees, Evening(date));
                Check(account, seed);

                if (random.Next(25) == 0) account.Reset(account.Cycle, new Rial(random.Next(2_000_000, 20_000_000)), Evening(date), []);
                Check(account, seed);
            }

            kinds.UnionWith(account.NewEvents.Select(item => item.Kind));
            outcomes.UnionWith(account.Orders.Select(order => order.Outcome));
        }

        // The sequences really visit every path, or the invariants above would prove little.
        Assert.Superset(Enum.GetValues<PracticeEventKind>().Except([PracticeEventKind.ClosedWithoutData]).ToHashSet(), kinds);
        Assert.Superset(Enum.GetValues<PracticeOrderOutcome>().Except([PracticeOrderOutcome.NoData, PracticeOrderOutcome.None]).ToHashSet(), outcomes);
    }

    private static void Check(PracticeAccount account, int seed)
    {
        var message = $"seed {seed}";
        Assert.True(account.Cash == account.NewLedgerEntries.Aggregate(Rial.Zero, (sum, entry) => sum + entry.Amount), message);
        Assert.True(account.Cash == account.NewLedgerEntries[^1].BalanceAfter, message);
        Assert.False(account.FreeCash < Rial.Zero, message);
        Assert.Equal(account.PendingOrders.Sum(order => order.Reserve.Amount), account.Reserved.Amount);
        foreach (var position in account.OpenPositions)
        {
            Assert.True(position.Quantity > 0 && position.Cost > Rial.Zero, message);
            Assert.True(account.ReservedQuantity(position) <= position.Quantity, message);
        }

        Assert.All(account.PendingOrders.Where(order => order.Action == PracticeOrderAction.Sell), order =>
            Assert.Contains(account.OpenPositions, position => position.Contract.InstrumentId == order.Contract.InstrumentId));
        Assert.Equal(account.OpenPositions.Count(), account.OpenPositions.Select(position => position.Contract.InstrumentId).Distinct().Count());
    }

    [Theory]
    [InlineData(999_999, false)]
    [InlineData(1_000_000, true)]
    [InlineData(1_000_000.5, false)]
    public void Options_ValidateTheStartingBalance(double balance, bool valid) =>
        Assert.Equal(valid, new OptionPracticeOptions { StartingBalance = (decimal)balance }.IsValid());

    [Fact]
    public void Options_CheckTheSessionOnlyWithTheEndOfDayRun()
    {
        Assert.False(new OptionPracticeOptions { SessionFillEnabled = true }.ChecksSession);
        Assert.True(new OptionPracticeOptions { SessionFillEnabled = true, EndOfDayEnabled = true }.ChecksSession);
        Assert.False(new OptionPracticeOptions().Enabled);
    }
}

/// <summary>Shared inputs of the Feature 174 unit tests.</summary>
internal static class OptionPractice174Data
{
    public static readonly PracticeFees Fees = new(0.001m, 0.0005m, 0.005m);

    // 2026-12-01 is a Tuesday.
    public static readonly DateOnly Tuesday = new(2026, 12, 1);
    public static readonly DateOnly Wednesday = new(2026, 12, 2);
    public static readonly DateOnly Saturday = new(2026, 12, 5);
    public static readonly DateOnly Expiry = new(2027, 3, 1);
    public static readonly Guid Call = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid Underlying = Guid.Parse("22222222-2222-2222-2222-222222222222");

    public static PracticeMoment At(DateOnly date, string time)
    {
        var clock = TimeOnly.Parse(time);
        return new PracticeMoment(new DateTimeOffset(date.ToDateTime(clock), PracticeClock.TehranOffset), date, clock);
    }

    public static PracticeMoment Evening(DateOnly date) => At(date, "17:05");

    public static PracticeAccount Started(decimal balance = 1_000_000_000m) =>
        PracticeAccount.Start(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new Rial(balance), At(Tuesday, "08:00"));

    public static PracticeContract Contract(
        Guid? id = null, DateOnly? expiry = null, int size = 1_000, PracticeOptionSide side = PracticeOptionSide.Call, bool fund = false) =>
        new(id ?? Call, "ضخود0001", Underlying, "خودرو", fund, side, 1_400m, size, expiry ?? Expiry);

    public static PracticeOrderResult Buy(
        PracticeAccount account, int quantity = 1, decimal limit = 150m, PracticeContract? contract = null, string at = "10:00",
        DateOnly? on = null, DateOnly? quotedOn = null) =>
        account.PlaceBuy(contract ?? Contract(), quantity, limit, null, Guid.NewGuid().ToString("N"), quotedOn ?? on ?? Tuesday, Fees,
            At(on ?? Tuesday, at));

    public static PracticeOrderResult Sell(PracticeAccount account, int quantity, decimal limit, DateOnly on, string at = "10:00") =>
        account.PlaceSell(Call, quantity, limit, null, Guid.NewGuid().ToString("N"), At(on, at));

    /// <summary>An account that bought on Tuesday, after that day's end-of-day step.</summary>
    public static PracticeAccount Holding(
        int quantity, DateOnly? expiry = null, PracticeContract? contract = null, decimal ask = 140m, decimal? price = 138m,
        decimal balance = 1_000_000_000m)
    {
        contract ??= Contract(expiry: expiry);
        var account = Started(balance);
        Assert.Equal(PracticeRejection.None, Buy(account, quantity, limit: ask, contract: contract).Rejection);
        Assert.True(account.ProcessEndOfDay(Day(Tuesday, Quote(ask, quantity, price, contract: contract)), Fees, Evening(Tuesday)));
        Assert.Single(account.OpenPositions);
        return account;
    }

    public static PracticeDayQuote Quote(
        decimal? ask, long? depth, decimal? price = 100m, DateOnly? date = null, bool halted = false, bool usable = true,
        decimal? bid = null, long? bidDepth = null, PracticeContract? contract = null)
    {
        contract ??= Contract();
        return new PracticeDayQuote(
            contract.InstrumentId, date ?? Tuesday, contract.Strike, contract.Size, contract.Expiry, price,
            new PracticeLevel(bid, bidDepth, ask, depth), halted, usable);
    }

    public static PracticeDay Day(DateOnly date, params PracticeDayQuote[] quotes) =>
        new(date, quotes.ToDictionary(quote => quote.ContractInstrumentId), new Dictionary<Guid, decimal>());

    public static PracticeDay DayWithUnderlying(DateOnly date, decimal price) =>
        new(date, new Dictionary<Guid, PracticeDayQuote>(), new Dictionary<Guid, decimal> { [Underlying] = price });

    /// <summary>Today's book: it changed at 10:00:30 and the underlying traded.</summary>
    public static PracticeBook Book(decimal? ask, long? depth, DateOnly? on = null, PracticeContract? contract = null)
    {
        contract ??= Contract();
        var date = on ?? Tuesday;
        return new PracticeBook(
            contract.InstrumentId, contract.Strike, contract.Size, contract.Expiry, new PracticeLevel(null, null, ask, depth),
            At(date, "10:00:30"), new TimeOnly(9, 30), date, false);
    }

    public static Dictionary<Guid, PracticeBook> Books(params PracticeBook[] books) =>
        books.ToDictionary(book => book.ContractInstrumentId);
}
