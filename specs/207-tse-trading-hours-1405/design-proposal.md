# Design proposal: TSE trading hours from 1405/10/08

Status: Approved — Gate A and Gate B approved together by Kamran on 2026-12-14 (decision card «تأیید طرح و برنامه (A+B)»)

## Feature Folder   `207-tse-trading-hours-1405`
## Layers / Area    backend · frontend · ops / cross-cutting (FinancialData, Scanner, Notifications)
## Priority         P0 (deadline: Tuesday 1405/10/08 = 2026-12-29)
## Complexity       M
## Depends On       None
## References       TSE notice 181/1405150068 dated 1405/09/23 (owner upload); `TehranTradingSession.cs`,
                    `TsetmcPollingWorker.cs`, `FinalSessionRead.cs`, `TsetmcMarketWatchWorker.cs`, `PracticeCalendar.cs`

## 1. What changes in the market

From Tuesday 1405/10/08 (2026-12-29) in markets 1 and 2, the professional investment market, the equity/mixed fund
market and the derivatives market:

| Phase | Until 1405/10/07 | From 1405/10/08 |
|---|---|---|
| Continuous trading | 09:00–12:30 | 09:00–13:00 |
| Closing-price trading (markets 1, 2) | 12:45–13:00 | 13:15–13:30 |

Days before 1405/10/08 keep the old hours: replays, “was this row computed after the close?” checks and
backfills of old days must still use 12:30.

## 2. Where Sapio depends on the hours (discovery)

Every place hard-codes 12:30 (or a time derived from it) on its own. None is date-aware.

| # | Place | Today | From 1405/10/08 |
|---|---|---|---|
| 1 | `TsetmcPollingWorker` intraday window (trades, indices, option contracts/book, trading states) | 09:00–12:30 | 09:00–13:00 |
| 2 | `FinalSessionRead` + `TsetmcPolling:FinalReadTehran` (read after the close, BUG-079) | 12:35, bounds 12:31–12:59, until 13:00 | 13:05, until 13:30 |
| 3 | `TsetmcMarketWatchWorker` web-service close + `SessionEndTehran` | 12:30 / 12:45 | 13:00 / 13:15 |
| 4 | CyclicalWaves V2 intraday sync (`IntradayWindowEndTehran`, appsettings + docker-compose default) | 12:30 | 13:00 |
| 5 | `MarketPulseCalculator` (open / post-close / final states of the market pulse) | 12:30 | 13:00 |
| 6 | `ConditionalTrackerEvaluationProcessor` “in session” and “closing” (last 10 min) | 09:00–12:30, 12:20–12:30 | 09:00–13:00, 12:50–13:00 |
| 7 | `MarketMicrostructureInsightDetector` intraday snapshot counts as session | 08:45–12:45 | 08:45–13:15 |
| 8 | `MarketAsOfResolver` (Data Tools / MCP session state) | 12:30 | 13:00 |
| 9 | `PracticeCalendar` (option practice): close, order cut-off, computed-in-window check | close 12:30, cut-off 12:00 | close 13:00, cut-off 12:30 |
| 10 | Frontend `option-practice/market-hours.ts` (copy of #9: chain refresh until close+5) | 12:30 | 13:00 |
| 11 | `TehranTradingSession.Close` (shareholders: latest closed session) | 12:30 | 13:00 |
| 12 | `OrderBookReplay.SessionCloseOn` (F199 book probe, replays per day) | 123000 | 130000 by date |
| 13 | F199 technical backfill quiet window `08:30-13:30` | covers the final read to 13:00 | widen to `08:30-14:00` |

Not affected: IME backfill quiet window 08:30–14:00 (IME's own session), shareholders 19:00/22:00 schedule,
end-of-day 17:00/20:00 runs, Codal jobs. No user-facing Persian text or LLM prompt states the hours (checked
frontend, guides, prompts); only code comments and `docs/` mention 12:30.

## 3. Proposed design

One owner of the fact, in the Domain: `TehranMarketHours` (pure, no clock).

```csharp
public sealed record TradingHours(TimeOnly Open, TimeOnly Close, TimeOnly ClosingPriceStart, TimeOnly ClosingPriceEnd);
public static class TehranMarketHours
{
    public static readonly DateOnly ExtendedFrom = new(2026, 12, 29); // 1405/10/08
    public static TradingHours On(DateOnly tehranDate);              // old hours before, new hours from that day
    public static bool IsTradingDay(DateOnly date);                  // Sat–Wed, as today
}
```

Every place in §2 asks `TehranMarketHours.On(day)` instead of its own constant. Times that were set beside the
close become offsets from it, so they move with it:

- Final read (#2): the setting becomes `FinalReadMinutesAfterClose` (default 5, allowed 1–29); window until the
  closing-price end. The old `FinalReadTehran` key is removed from appsettings.
- Market watch end (#3): `SessionEndMinutesAfterClose` (default 15) replaces `SessionEndTehran`.
- CyclicalWaves (#4): the window end follows the day's close; `IntradayWindowEndTehran` is kept only as an
  optional override (empty = market close) so the admin page keeps working.
- Practice cut-off (#9): close − 30 minutes. Frontend copy (#10) gets the same date switch (one constant
  `EXTENDED_FROM = "2026-12-29"`), with a comment pointing to the backend owner.
- F199 quiet window (#13): config default changed to `08:30-14:00`.

A future change of hours is then one new row in `TehranMarketHours` (a dated list, not an if).

## 4. Implementation plan (Gate B)

1. Domain `TehranMarketHours` + unit tests (day before, the day, a Thursday, boundary minutes).
2. Switch #1–#3 (workers) and options/validation; update appsettings + docker-compose; worker tests.
3. Switch #4–#8, #11, #12; tests at 12:45 on 1405/10/07 vs 1405/10/08.
4. Option practice #9 + frontend #10 with tests.
5. #13 config default; update comments and `docs/` mentions of 12:30.
6. Build + full backend and frontend tests; CHANGELOG `[Unreleased]` line in Persian:
   «ساعت‌های جدید معاملات بورس از ۸ دی ۱۴۰۵ (معاملات تا ساعت ۱۳) در دریافت داده‌ها و وضعیت بازار اعمال شد.»
7. PR to develop. No migration. Release any day before 1405/10/08; the change is inert until that day.

## 5. Risks and rollout

- Deploy restarts the worker; a running F199/IME backfill resumes from its stored state (both are restartable).
  Release outside 08:30–14:00 Tehran.
- If prod `.env` overrides `FinalReadTehran` or `SessionEndTehran`, the override stops applying (key removed);
  the check is part of the release notes. `CYCLICALWAVES_V2_INTRADAY_WINDOW_END_TEHRAN` default becomes empty.
- If TSE postpones the change, only `ExtendedFrom` moves.

## 6. Open questions for the owner

- OQ-537 (answered: one schedule for all): The notice is from TSE. Does Farabourse (IFB markets, its options) also move to 13:00 on the same day?
  Sapio polls one schedule for both exchanges; proposal: one schedule (13:00) for all. Extra 30 minutes of
  polling for an instrument that already closed costs nothing.
- OQ-538 (answered: same): The debt market is not in the notice. Same answer: no separate schedule.
