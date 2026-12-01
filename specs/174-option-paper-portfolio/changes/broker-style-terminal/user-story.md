# User Story: Broker-style terminal for the option practice

## Feature Folder

`174-option-paper-portfolio/changes/broker-style-terminal`

## Layers / Area

Layers: backend, frontend
Area: FinancialData, cross-cutting

## Priority

P2

## Complexity

L

## Depends On

174-option-paper-portfolio (slice 1, released in 1.45.0)

## References

- `design-proposal.md` in this folder (approved at Gate A, OQ-266 to OQ-270)
- `docs/option-practice.md`; `docs/domain-glossary.md`: practice account, practice order, trading date, reserve, position, not current
- 174 `design-proposal.md` D1 (one port to market data), D3 (fill rule), D4 (valuation), D8 (bounds), D10 (wording)
- Code: `IPracticeMarketReader`, `IOptionMarketSnapshotReader`, `IOptionChainAnalyticsUseCase`, `OptionPracticeController`,
  `components/app/option-practice`, `lib/option-practice`, `_app.tsx`, `components/mobile/bottom-sheet.tsx`
- Related: 168 `changes/option-card-no-sideways-scroll`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a signed-in user who practises option trading,
I want the practice page to work like a broker's option panel,
so that I find contracts in a chain, trade from it, and recognise the panel when I use a real one.

## Business Context

The page released in 1.45.0 is one narrow column and needs the exact contract symbol typed. The owner asked for a page
like a broker's panel (2026-12-01). The practice stays a simulation: the look must not suggest immediate, real trading.

## Scope

- Two-sided option chain with underlying, expiry and display selectors, on stored data.
- Order ticket beside the chain; buying and selling from the chain; the lower panel with six tabs.
- Phone layout: one side at a time, cards, bottom sheet.
- Two read endpoints, one history kind and two fields of the account answer.

## Out Of Scope

The list of design section 4; any change to the fill rule, valuation, expiry, balance, limits, worker, schema or
entry points; a new switch.

## Functional Requirements

Chain (API)

1. `GET me/underlyings` lists the symbols with an unexpired listed option, and `Suggested`: the one with the largest
   option trade value in the newest end-of-day snapshot; null without one. (OQ-270: the device's last choice and an open
   position's underlying are decided by the page, from what it already has.)
2. `GET me/chain` answers for one underlying and one expiry (nearest by default): underlying price, its change and session;
   listed expiries; one row per strike. Two contracts of one side with the same strike (after an adjustment) give two rows.
3. Each contract: symbol, size, last price, closing price, change of both in percent, level 1 with depth, open interest,
   session of its last trade, theoretical value, implied volatility. Both changes are (price − yesterday's price) ÷
   yesterday's price of one stored session; null without a yesterday's price. A missing figure is null, never zero.
4. The model figures are those of the quote (`IOptionChainAnalyticsUseCase`, no new formula). When they fail or take more
   than 5 seconds the chain is returned without them and `FiguresAvailable` is false.
5. One chain is computed at most once per 15 seconds and process for an (underlying, expiry); at most 100 entries; callers of one key wait
   for one computation, at most 10 seconds. A cancelled or failed computation is not stored and does not fail the others.
6. Failures: 503 switched off; 404 `unknown_underlying` or `unknown_expiry`; 400 for text over 64 characters or a bad date.
7. `GET me`: every position also carries `LatestPrice` and `LatestTradingDate` (one query; null without a quote).
   `GET me/history?kind=trades`: filled orders only, newest first, same cursor and page limits.

Chain (page)

8. Calls on the right, puts on the left, strike in the middle, mirrored columns; opened at the strike nearest the
   underlying price. The user's scroll position, selection and half-written ticket survive a refresh.
9. Columns: symbol, actions, last, its change, buyer, seller, theoretical; optional: closing price and its change, level-1
   depth, open interest, implied volatility, remembered on the device.
10. In the money is shaded and named in a legend. A held contract shows its number of contracts, one with a pending order
    says so; both also in the accessible text.
11. A strike or price that cannot be shown is «—». The time of the book and of the figures' basis is shown. Nothing is called live.
12. Refresh every 60 seconds only while the tab is visible, Saturday to Wednesday 09:00–12:35 Tehran. A failed refresh
    keeps the last data and says that it is old, with a retry.
13. A search field finds an underlying by its symbol; typing a contract's full symbol opens its chain and ticket.

Ticket

14. Buy is available on every contract. Sell only for a held contract with a sellable quantity; otherwise disabled with
    the reason in text reachable by keyboard and screen reader (OQ-269).
15. A click on a buyer or seller price opens the buy ticket with it as the limit. The order is sent only by «ثبت سفارش مجازی».
16. The ticket shows what today's form shows, and total, fee, largest loss or least received, break-even, judging date and
    the standing sentence. 25/50/100% fill the quantity from the free balance (buy) or the sellable quantity (sell).
17. Rules, problem codes, Persian-digit input and the idempotency key are those of slice 1.
18. Escape and «بستن» close the ticket and return the focus. Closing a ticket with a written reason keeps it until
    the page is left or another contract is chosen.

Lower panel

19. Tabs: موقعیت‌های باز، سفارش‌ها، گردش موجودی، معاملات، روزها، رویدادها. A tab's data loads when it is first opened.
20. Positions: average price = cost ÷ (contracts × size), named as including the fee; end-of-day value and profit or loss;
    «برآورد با آخرین معامله» = contracts × size × latest price − trade fee − cost, with the date of that price (OQ-267).
    Sums only over known values, with the number left out. Neither the estimate nor its sum enters any balance or record.
21. Profit, loss and price changes: sign and colour, same size and weight, no animation (OQ-266; amends D10 of 174).
22. Expiry reminder, missing current price, exercise request and its warning, and an order's reasons stay visible in the row.
23. «بستن موقعیت» opens the sell ticket filled with the sellable quantity.
24. Orders: filters فعال and نتیجه‌ها. Settings (reset, erase) and the limits of the simulation are one click away; the fixed label
    and the judging date stay on every view.

Layout

25. On this page the market column is hidden and the history column is a rail; the saved preferences are neither read into
    a change nor written (OQ-268). Opening the history column here lasts until the page is left.
26. Two-sided from 1024px of content width, otherwise one side. Below 640px a strike is a card. From 320px no sideways page
    scroll and no sideways scroll of the chain or of the lower panel.
27. The divider between chain and lower panel works with mouse, touch and keyboard.
28. Phone (`/m/option-practice`): tabs زنجیره / موقعیت‌ها / سفارش‌ها / بیشتر; the ticket is a bottom sheet.

## Data / Schema

None. Reads `OptionContracts`, `OptionOrderBookLevels`, `LatestMarketQuotes`, `IntradayTradeSnapshots`, `DailyInstrumentTrades` (or their current readers),
`OptionDailyAnalytics` and the practice tables. No migration.

## API (if any)

| Method | Route (`/api/v1/option-practice/me…`) | Response | Notes |
|---|---|---|---|
| GET | `/underlyings` | symbols, suggested | `OptionPracticeReadSelf`, `private, no-store` |
| GET | `/chain?underlying=&expiry=` | chain of requirement 2–4 | the same; cached per process, not per user |
| GET | `/history?kind=trades` | as `orders` | additive |
| GET | `` | two more fields per position | additive |

## AI Query Path (if any)

None.

## UI (if any)

`/option-practice`, `/m/option-practice`. Labels: those of the prototype shown at Gate A. The four banned words stay banned.

## Non-Functional Requirements

- Reads only, no provider or model call. Every read takes the request's cancellation.
- A chain of the largest underlying answers in under 1 second uncached on the test database (measured, recorded in `tasks.md`).
- Log: chain computed (underlying, expiry, contracts, milliseconds, figures available), never a user.
- The whole page stays under the 60 requests a minute of `AuthenticatedActor`: at most 4 in its first load and 2 a minute after.
- Contrast 4.5:1 in both themes; 44px targets on touch; reduced motion respected; a real table with row and column headers.

## Acceptance Criteria

- [ ] AC-01: an underlying and an expiry show every listed contract once, on its side, opened at the strike nearest the price.
- [ ] AC-02: every figure equals the stored or calculated one or is «—»; the book's time is shown.
- [ ] AC-03: buying and selling from the chain creates the same order as slice 1; a lost answer sent again creates no second one.
- [ ] AC-04: sell is enabled only when something can be sold; the reason is available without a mouse.
- [ ] AC-05: the sum row equals its rows and says what it leaves out; the estimate is in no balance, total or record.
- [ ] AC-06: 320 to 1920px, both themes, no sideways scroll of page, chain or panel; one side below 1024px.
- [ ] AC-07: with the keyboard only, an order is found, placed and cancelled; axe reports no violation.
- [ ] AC-08: with the figures failing or slow the chain answers without them; with the switch off everything answers 503 and nothing links to the page.
- [ ] AC-09: the fixed label and the judging date are on every view; the banned words are absent.
- [ ] AC-10: no migration, no provider or model call; the saved sidebar preferences are unchanged after a visit.
- [ ] AC-11: 50 parallel requests for one chain cause one computation; one cancelled caller fails no other.
- [ ] AC-12: a refresh loses no selection, scroll position or half-written ticket; a failed one says that the data is old.
- [ ] AC-13: every behaviour covered by the slice 1 page tests still holds.
- [ ] AC-14 (owner): the page on a real phone and on a 1366px laptop, in the session.

## Assumptions

- One stored session row of a contract carries last, closing and yesterday's price (`IntradayTradeSnapshots` and `DailyInstrumentTrades`: checked in the entities,
  verified against data in task 1.1). If closing and last come from different sessions, the changes are null.
- Level 1 is enough for a chain; the owner accepted slice 1 with it.
