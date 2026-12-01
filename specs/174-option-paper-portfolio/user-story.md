# User Story: Option Practice — Paper Portfolio (slice 1)

## Feature Folder

`174-option-paper-portfolio`

## Layers / Area

Layers: backend | database | frontend | ops
Area: FinancialData | Authentication | Administration

## Priority

P2

## Complexity

XL

## Depends On

170-option-contract-analytics, 171-option-scenarios, 172-option-screening-and-iv-history, 173-options-learning-guide

## References

- `specs/174-option-paper-portfolio/design-proposal.md` (Gate A approved 2026-12-01, D3 amended the same day)
- `docs/domain-glossary.md`: Option Market, Features 167–172
- `docs/architecture.md`; `docs/ui-copy-glossary-fa.md`; `.claude/docs/ddd/context-integration.md`
- Data model read (never written): `OptionDailyAnalytics`, `OptionContracts`, `OptionContractTermChanges`,
  `OptionOrderBookLevels`, `InstrumentTradingStates`, instrument and trade rows of `FinancialIngestionDbContext`
- OQ-237, OQ-238, OQ-241 to OQ-252; BUG-073

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a signed-in user who is learning options,
I want to practise buying and selling listed option contracts with virtual money,
so that I understand prices, time, liquidity and expiry before I risk anything real.

## Business Context

The guide (173) explains options and the cards (168–172) measure them; nothing lets a user live through a position.
Slice 1 is the portfolio, usable alone. Slice 2 (questions, review, daily breakdown, missions) and slice 3 (covered
call) have their own approvals.

## Scope

- One practice account per user with a virtual balance; reset; erasing one's own practice data.
- Limit orders to buy a call or put and to sell what is held, with a written reason; cancelling.
- The two fill checks of design D3; the end-of-day run (term changes, fills, expiries, valuation).
- Expiry with the exercise request; history and ledger.
- Page on desktop and phone; two entry points (account menu, end of `/options-guide`).
- Admin run and counts; three switches, off by default.

## Out Of Scope

Slices 2 and 3, and everything in section 4 of the design.

## Functional Requirements

**Account**

1. The first visit offers to start; starting creates cycle 1 with 1,000,000,000 rial (OQ-247). Starting twice returns the
   same account.
2. A reset closes the cycle, cancels pending orders, closes positions without a value and starts a new cycle with the
   full balance; allowed once per 30 days. Closed cycles stay readable until their retention ends.
3. Erasing removes every row of the account, after a typed confirmation, at any time.

**Orders**

4. A buy names a listed, unexpired contract, 1 to 1,000 contracts, a whole-rial limit price ≥ 1 and an optional reason
   of at most 500 characters. It reserves limit × size × contracts plus the trade fee, rounded up to whole rial; it is
   refused when the free cash is smaller.
5. A sell names an open position, at most its sellable contracts, and a limit price. Contracts bought on a trading date
   are sellable from the next trading date. A sell reserves the contracts.
6. A buy is refused when the contract expires on the order's trading date, or the underlying has no quote in the last
   five sessions. At most 20 pending orders and 20 open positions; one pending order per contract and side.
7. The order's trading date is today when created before 12:00 Tehran of a Saturday to Wednesday, otherwise the next such
   day. The page says which date it is and that the order may stay unfilled.
8. A pending order can be cancelled, except between 12:00 of a date it will be judged on and that date's end-of-day
   processing (no withdrawal after seeing the close). Cancelling releases its reserve. A reset is refused in the same
   window while orders are pending; erasing never is.
9. Every write carries an idempotency key; the same key returns the first result, the same key with another content is
   refused.

**Fill checks** (design D3)

10. Session check: after each successful order-book sync between 09:00 and 12:30, every pending order created before the
    sync **started**, with a trading date of today or earlier and not yet session-checked, is judged once against the stored
    level 1. It is left for a later sync when the underlying has no quote dated today, the level did not change today
    (`ObservedAt`), or its provider time is outside 08:45 to the sync start.
11. End-of-day check: orders of the date, or waiting since an earlier date, are judged against the date's usable row. A
    buy that would be judged on or after the contract's expiry ends as expired.
12. A fill pays or receives price × size × contracts; the trade fee is added to a buy and taken from a sell, rounded up
    to whole rial. A buy releases the rest of its reserve. A fill is immutable.
13. An unfilled order keeps one reason: no seller, no buyer, beyond the limit, depth too small, halted, no data, contract
    changed, expired. A session check that did not fill keeps its own reason beside the final one.

**End-of-day run**

14. Runs after a snapshot that returned a trading date, or by the admin endpoint. Per account and date, in one
    transaction: term changes, fills, expiries, valuation, daily record. The unique (account, date) record makes a rerun
    change nothing.
15. An account processes its missing dates oldest first, at most 30 per run; pages of 200 accounts; total time limit 10
    minutes; one failed account is rolled back, counted and left for the next run.
16. An account without a position and without a pending order gets no daily record.
17. Only dates with at least one end-of-day row are processed. A date older than the account's last processed date is
    never processed again.

**Valuation** (design D4)

18. Value = price basis × the date's contract size × contracts. Without a market price the last known price is kept with
    its date, and the total says how many positions are not current. The theoretical value is never part of a total.
19. Profit and loss of a position = value − remaining cost, where cost includes the buy fee. Selling part of a position
    takes the cost proportionally; the last contract takes the rest, so no rial is lost to rounding.

**Expiry** (design D5)

20. An exercise request can be filed or withdrawn until 12:00 of the expiry date; out of the money it needs a second
    confirmation that shows the loss.
21. Processing the expiry date, or the first later date with an underlying price (at most ten dates with data): with a
    request, settled to Feature 171's payoff after the exercise fee and, for a put on a share, the transfer tax. The free
    cash must cover strike × size × contracts + fee for a call, or the underlying's price × size × contracts for a put;
    otherwise the position lapses with that reason. Without a request it lapses at zero.
22. No underlying price within ten dates: closed at its cost as «بسته‌شده به دلیل نبود داده», outside every statistic.

**Term changes** (design D6)

23. Cost stays in total rial; the value uses the date's strike and size; the history shows both terms. A pending order of
    the contract is cancelled. An expiry change moves the position's expiry.

## Data / Schema

New `OptionPracticeDbContext` (`Infrastructure/OptionPractice/Persistence/`), migration `Feature174OptionPractice`,
additive, seven tables; no foreign key to another context; amounts `numeric(20,0)`, prices `numeric(18,4)`.

| Table | Columns | Keys and checks |
|---|---|---|
| `PracticeAccounts` | Id, TenantId, ActorId, Cycle, Cash, Reserved, StartedAt, LastResetAt, LastProcessedDate, Version | unique (TenantId, ActorId); 0 ≤ Reserved ≤ Cash |
| `PracticeOrders` | Id, AccountId, Cycle, ContractInstrumentId, ContractSymbol, UnderlyingSymbol, OptionSide, Strike, ContractSize, Expiry, Action, Quantity, LimitPrice, Reserve, Reason, IdempotencyKey, ContentHash, CreatedAt, TradingDate, SessionCheckedAt, SessionOutcome, Status, Outcome, DecidedAt, DecidedOn, FillPrice, Fee | unique (AccountId, IdempotencyKey); filtered index on pending (TradingDate, CreatedAt); unique pending (AccountId, ContractInstrumentId, Action) |
| `PracticePositions` | Id, AccountId, Cycle, contract columns, Quantity, ReservedQuantity, LastBuyDate, BoughtOnLastBuyDate, Cost, OpenedOn, ClosedOn, ClosingKind, ExerciseRequestedAt, LastPrice, LastPriceDate | unique open (AccountId, ContractInstrumentId); 0 ≤ ReservedQuantity ≤ Quantity |
| `PracticeLedgerEntries` | Id, AccountId, Cycle, Sequence, Date, Kind, Amount, BalanceAfter, ReferenceId, CreatedAt | unique (AccountId, Sequence); append-only |
| `PracticePositionEvents` | Id, PositionId, Date, Kind, Details (bounded) | index (PositionId, Date) |
| `PracticeDailyRecords` | Id, AccountId, Cycle, Date, Cash, PositionsValue, PositionsNotCurrent | unique (AccountId, Date) |
| `PracticeRuns` | Id, Kind, Date, StartedAt, CompletedAt, counts | bounded retention; the admin counts and the freshness warning |

Retention: daily records 400 days; closed cycles 2 years; runs 400 days; bounded deletes per run.

## API

All under `OptionPractice:Enabled` (503 when off), `private, no-store`, web users only (API clients refused),
`AuthenticatedActor` rate limit plus a write limit of 30 per minute.

| Method | Route | Notes |
|---|---|---|
| GET | `/api/v1/option-practice/me` | account, open positions, pending orders, newest processed date, switch states |
| POST | `/api/v1/option-practice/me/account` | start |
| GET | `/api/v1/option-practice/me/quote?contract=` | terms, last book with its time, figures of Feature 170, order trading date |
| POST | `/api/v1/option-practice/me/orders` | 201; 422 with a reason code |
| DELETE | `/api/v1/option-practice/me/orders/{id}` | cancel; 409 when already decided or closed for cancelling |
| PUT / DELETE | `/api/v1/option-practice/me/positions/{id}/exercise-request` | file, withdraw |
| GET | `/api/v1/option-practice/me/history` | keyset pages of 50 at most: orders, events, ledger, daily records |
| POST | `/api/v1/option-practice/me/reset` | once per 30 days |
| DELETE | `/api/v1/option-practice/me` | erase; typed confirmation in the body |
| POST | `/api/v1/admin/option-practice/end-of-day` | DataAdmin; optional `date`; returns the run counts |
| GET | `/api/v1/admin/option-practice/summary` | DataAdmin; counts only |

Permissions `option-practice.read.self` and `option-practice.write.self`, added to `WebUserDefaults`. The identity
baseline adds them to the existing user role at the first sign-in or registration after the deploy, not at startup (no
Auth migration). An open session has them at once all the same: the defaults are added to every web user's principal when
the token is validated (found by the test of task 6.1; the approved text said 403 until then).

## UI

`/option-practice` (`_app.option-practice.tsx`) and `/m/option-practice`. Title «تمرین اختیار معامله»; the fixed label
«شبیه‌سازی آموزشی؛ پول و سفارش واقعی نیست» at the top of every view. Sections: balance and change since the last
processed day; open positions (cards); pending orders with their trading date and session result; order form; history;
settings (reset, erase). The order form shows the largest possible loss, the break-even at expiry, the last book with its
time, and «سفارش یک بار در ساعت بازار و یک بار پس از پایان روز بررسی می‌شود؛ ممکن است انجام نشود». Jalali dates,
Persian digits, both themes. Banned words of Features 168–173 stay banned; nothing celebrates a profit.

## Non-Functional Requirements

- Domain is pure: no clock, I/O, EF or framework type; time and market figures are inputs.
- The session check runs inside the polling loop: at most 500 orders and 20 seconds per run, oldest first; a failure is
  logged and never delays the next sync beyond that limit.
- Optimistic concurrency on the account version with at most three attempts; a user write and a run never lose an update.
- Reads of market data: one bounded query per date for the contracts in use; no per-position query.
- The reason text is never logged, never sent to a model, and not part of any admin response.
- Logs: run kind, date, accounts done, skipped and failed, orders filled and unfilled by reason, expiries, duration;
  a warning when the newest processed date is older than the newest snapshot date.
- No provider call, model call, credit or entitlement on any path.

## Acceptance Criteria

- [x] AC-01: the session check uses only a book fetched by a sync that started after the order; with a stale book, a
  holiday or an underlying without a quote today, nothing is filled. An order cannot be withdrawn after the close of a
  date it will be judged on.
- [x] AC-02: the end-of-day check never uses a row of an earlier date, a backfilled row, or a row computed outside its
  window (BUG-073 case included).
- [x] AC-03: in a randomized sequence of orders, fills, cancels, expiries and resets, cash equals the sum of the ledger,
  reserves equal the pending orders, and neither is ever negative.
- [x] AC-04: rerunning a date changes no row; a run stopped halfway completes on the next run with the same result; a
  failed account does not stop the others.
- [x] AC-05: contracts bought today cannot be sold today, in the session or at the end of day.
- [x] AC-06: without a request an expired position lapses at zero; with one it settles to Feature 171's figure to the
  rial; without cash, out of the money and without an underlying price it behaves as requirements 20 to 22.
- [x] AC-07: a position without a market price shows its last price with the date; no model value enters a total.
- [x] AC-08: a term change keeps the total cost, cancels the pending order and is shown in the history.
- [x] AC-09: another user's object answers 404; an API client is refused; admin responses carry no reason text and no
  single portfolio.
- [x] AC-10: with the switches off nothing is reachable, shown or processed, and the polling loop is unchanged; with only
  the session check off, orders are judged after the close.
- [x] AC-11: two parallel writes, a duplicate key and a write during a run lose nothing (PostgreSQL test).
- [~] AC-12: the page works at 320–1920px, both themes, with keyboard and screen reader; the label is on every view and
  the banned words are absent. (Checked by tests, axe and a browser; a real phone and a real screen reader are open.)
- [x] AC-13: an end-of-day run over 2,000 accounts with 5 positions each finishes within 2 minutes on the test database.
- [ ] AC-14 (owner, production): ten trading days with a test account before the page is opened to users; OQ-242
  confirmed. Accepted by the owner on 2026-12-01 («همین را می پذیرم»): the page switch has no account list, so during the
  ten days the page and its entry points are visible to every signed-in user. OQ-242 was
  settled by the owner the same day, with the release of 1.45.0 open to all users.

## Assumptions

- Holidays are not stored; a session day is Saturday to Wednesday (OQ-217). On a holiday the stale-book guard fills
  nothing and the order waits for the next date with data.
- `OptionContracts` and the order book are synced in production; with them off, every order ends as «داده نبود».
- A change of a contract's identity (a new instrument code after an adjustment) was not seen in the data and is treated
  as an expiry without data.
