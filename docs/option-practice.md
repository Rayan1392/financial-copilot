# Option Practice (Feature 174)

Audience: developers and the operator. A signed-in user practises buying and selling listed option contracts with
virtual rial. Educational only: no real money, order, ranking, reward, credit, provider call or model call.
Spec: `specs/174-option-paper-portfolio/` (slice 1) and its change `changes/broker-style-terminal/` (the page as a
broker-style terminal). Terms: `docs/domain-glossary.md`.

## Where things are

| Layer | Location |
|---|---|
| Domain | `FinancialCopilot.Domain/OptionPractice` — `PracticeAccount` (root), orders, positions, fill policy, settlement, calendar |
| Application | `FinancialCopilot.Application/OptionPractice` — user use cases, `RunPracticeSessionCheck`, `RunPracticeEndOfDay`, ports, options |
| Infrastructure | `FinancialCopilot.Infrastructure/OptionPractice` — `OptionPracticeDbContext` (seven tables of its own), repository, market reader (anti-corruption layer over the option tables), run log |
| API | `OptionPracticeController` (`/api/v1/option-practice/me`, with `underlyings` and `chain`), `AdminOptionPracticeController` (`/api/v1/admin/option-practice`) |
| Worker | two hooks in `TsetmcPollingWorker` |
| Frontend | `components/app/option-practice`, `lib/option-practice`, routes `/option-practice` (terminal layout) and `/m/option-practice` (phone layout) |

## Switches

| Setting (`.env`) | Default | Effect |
|---|---|---|
| `OPTION_PRACTICE_ENABLED` | false | the API (503 when off) and the entry points |
| `OPTION_PRACTICE_END_OF_DAY_ENABLED` | false | the run after the daily option snapshot |
| `OPTION_PRACTICE_SESSION_FILL_ENABLED` | false | the check after each order-book sync; has no effect while the end-of-day run is off, because nothing would value or expire what it opens |

All three act after a restart of api and worker. Turning the page off keeps the data and lets the runs go on; turning the
end-of-day run off leaves orders and positions as they are, and the page says so. `OptionPractice:StartingBalance` is the
balance of a new account (1,000,000,000 rial).

Order of turning on: end-of-day run, then the page, then the session check. The page switch opens the page to every
signed-in user, also during the ten-day check with a test account (accepted by the owner on 2026-12-01): there is no
account list. The owner settled OQ-242 on 2026-12-01 with the release of 1.45.0.

## The page

The desktop route `/option-practice` is a terminal: the shell hides its market column for it (`staticData.layout =
"terminal"`, `use-app-columns.ts`). From top to bottom: the label, a balance strip (free cash as «قدرت خرید», reserved
cash as «قفل‌شده در سفارش‌ها», positions' value, the last processed day's total and its change, the judging date, and «تنظیمات و محدودیت‌ها», a dialog with reset,
erase and the limits), then the chain above a lower panel, split by a divider the user can move, and the order ticket in
its own column on the left.

- **Chain** — calls and puts of one underlying and expiry on the two sides of the strike, the strike nearest the price
  marked and scrolled to, a line at the underlying's price, contracts in the money shaded and named in words, the user's
  positions as badges. When both sides do not fit, one side is shown. One «نماد پایه» box shows the chosen underlying;
  from two typed letters it lists up to eight listed underlyings whose symbol or company name holds the text (symbols
  first, Arabic and Persian letter forms equal), filtered in the browser from the list already read; Enter or
  «جست‌وجو» on a full contract symbol opens its chain and ticket (change `underlying-search-plain-balance-words`). The device keeps the underlying, the side shown and the
  optional columns in `localStorage` (`option-practice:underlying`, `:display`, `:columns`); a broken stored value is
  ignored.
- **Ticket** — opened by a chain button or «بستن موقعیت»; the same contract and action keep the draft, a closed draft is
  kept only when it has a reason. A price of the book becomes the limit. The rules and refusal codes are those of slice 1
  (`lib/option-practice/order.ts`); nothing is sent but by its button.
- **Lower panel** — tabs positions, orders («فعال» and «نتیجه‌ها»), ledger, trades, days and events. A tab is read when
  first opened and kept. Positions show the average price with fees, the end-of-day value, profit or loss, and
  «برآورد با آخرین معامله» (the newest stored trade less a sale's fee), which enters no balance, total or record; sums
  add known values only and say how many they leave out.
- **Colours** — profit, loss and price changes carry their sign and `.gain-text` or `.loss-text` (`styles.css`, contrast
  of 5.17:1 or more in both themes), the same size and weight, nothing for zero (OQ-266, amends D10 of 174).
- **Narrow widths** — measured on the content, not the window (`practice-width.ts`). Below 1024px, and always on
  `/m/option-practice`: the balance strip, four tabs زنجیره / موقعیت‌ها / سفارش‌ها / بیشتر (ledger, trades, days and events
  under «بیشتر»), and the ticket in a bottom sheet. Below 640px the chain, the positions and the history are cards. A
  hidden tab keeps the width it had. Nothing scrolls sideways from 320px up.
- **Refresh** — the chain and an open ticket read again every 60 seconds while the tab is visible, Saturday to
  Wednesday 09:00–12:35 Tehran (`lib/option-practice/market-hours.ts`, the one frontend copy of `PracticeCalendar`'s
  hours). A failed read keeps the last data and says that it is old; the page shows the time of the book, never "live".

### Chain endpoints

| Endpoint | Answer |
|---|---|
| `GET …/me/underlyings` | underlyings with an unexpired listed option, and the suggested one: the largest option trade value in the newest end-of-day snapshot (OQ-270). The page prefers the device's last choice, then an open position's underlying. `names`: the company's name of each symbol (else the instrument's), keyed by the symbol; a symbol without a name is left out. |
| `GET …/me/chain?underlying=&expiry=` | the chain of one underlying and expiry (`yyyy-MM-dd`, the nearest when absent): the underlying's price and session, the expiries, each strike with both sides (terms, last and closing with their changes, level 1, open interest, theoretical value, IV), the time of the book and of the figures. 400 `bad_chain_request`, 404 `unknown_underlying` or `unknown_expiry`, 503 `chain_unavailable` after the wait limit. |
| `GET …/me` | each position also has `latestPrice` and `latestTradingDate`; the account has `tradeFeeRate`. |
| `GET …/me/history?kind=trades` | filled orders only, with the cursor of `kind=orders`. |

All are `OptionPracticeReadSelf`, `private, no-store`, 503 while the page switch is off. Market data comes only through
`IPracticeMarketReader`.

A chain is the same for every user, so one (underlying, expiry) is computed at most once per process and shared
(`PracticeChain.cs`). The settings are in `OptionPractice` (`appsettings`), validated at startup:

| Setting | Default | Meaning |
|---|---|---|
| `ChainCacheSeconds` | 15 | how long one computed chain is shared |
| `ChainCacheEntries` | 100 | chains kept at once; expired ones go first, then the oldest; when all are still computing, a new one is computed without being kept |
| `ChainWaitSeconds` | 10 | the longest a caller waits and a computation runs (then 503) |
| `ChainFiguresSeconds` | 5 | the model figures are left out of a chain when they take longer, or fail (logged) |

A failed or empty computation is not kept; a caller who leaves does not cancel the shared computation.

## How an order is judged

An order has a **trading date**: today when placed before 12:00 Tehran on a Saturday to Wednesday, otherwise the next
such day. It is judged at most twice, all or nothing, against level 1 only.

1. **Session check** — on the first order book fetched by a sync that *started after* the order. Left for a later sync
   while the underlying has no quote dated today, the level did not change today, or its provider time is not between
   08:45 and the sync start. At most 500 orders and 20 seconds per sync.
2. **End-of-day check** — on the trading date's end-of-day row of `OptionDailyAnalytics`. Backfilled rows and rows
   computed outside their window are never used (this excludes the BUG-073 case). An order without a usable row waits for
   the next date with data. Its book is that of the final read of the session (12:35, BUG-079), or of the last session read
   when the final read failed. The session check never runs on a final read.

A buy fills at the ask when ask ≤ limit and the ask depth covers the order; a sell fills at the bid in the same way. An
order that is not filled keeps one reason. Nothing can be cancelled, and no reset is accepted, between 12:00 of a date it
is judged on and that date's processing.

## The end-of-day run

Starts after a snapshot that returned a trading date, or by the admin endpoint. Per account and date, in one transaction:
term changes, end-of-day fills, expiries, valuation, daily record. The unique (account, date) record makes a rerun change
nothing. Missing dates are processed oldest first (at most 30 per run); pages of 200 accounts; 10 minutes in total; a
failed account is rolled back, counted and done by the next run. Old rows are deleted in bounded batches (daily records
and runs 400 days, closed cycles 2 years).

- **Value** = price basis × size × contracts. Without a market price the last price stays with its date. The theoretical
  value is never part of a total.
- **Expiry** — with an exercise request (until 12:00 of the expiry date): physical settlement as in Feature 171, the share
  counted as sold or bought at that day's price. Without a request, or without the cash it needs: ends at zero. Ten dates
  without an underlying price: closed at its cost.
- **Term change** — total cost stays; strike, size and expiry follow the contract; pending orders of it are cancelled.

## Operating

- `POST /api/v1/admin/option-practice/end-of-day` (DataAdmin, optional `date`) — runs it by hand; safe to repeat.
- `GET /api/v1/admin/option-practice/summary` — counts and the newest runs. Never a single portfolio or a reason text.
- A warning is logged when the newest processed date is older than the newest snapshot date. Check first that the daily
  option snapshot ran, then run the endpoint.
- The migration is additive and runs at api startup. Rollback: switches off; the tables may stay.
- Users: `option-practice.read.self` and `option-practice.write.self` are part of `WebUserDefaults`. Open sessions get
  them at once, without a new sign-in, because the defaults are added when the token is validated.

## Limits to know

- Holidays are not stored. On a holiday the stale-book guard fills nothing and the order waits.
- A row written by a manual snapshot during the session that does not change later keeps its old time and counts as no
  data.
- The link at the end of `/options-guide` is shown only when this browser tab already has a session. A guest does not see
  it, and no request is sent for a guest.
- The page shows what the simulation leaves out (queue, depth, delay, other orders, margin, counterparty default).
- vaul keeps a closed bottom sheet in the DOM in jsdom (no transition end), so the page behind it stays `aria-hidden`;
  page tests do not reopen a sheet after closing it. In a browser the sheet closes normally.
