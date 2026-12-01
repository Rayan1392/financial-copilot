# Option Practice (Feature 174, slice 1)

Audience: developers and the operator. A signed-in user practises buying and selling listed option contracts with
virtual rial. Educational only: no real money, order, ranking, reward, credit, provider call or model call.
Spec: `specs/174-option-paper-portfolio/`. Terms: `docs/domain-glossary.md`.

## Where things are

| Layer | Location |
|---|---|
| Domain | `FinancialCopilot.Domain/OptionPractice` — `PracticeAccount` (root), orders, positions, fill policy, settlement, calendar |
| Application | `FinancialCopilot.Application/OptionPractice` — user use cases, `RunPracticeSessionCheck`, `RunPracticeEndOfDay`, ports, options |
| Infrastructure | `FinancialCopilot.Infrastructure/OptionPractice` — `OptionPracticeDbContext` (seven tables of its own), repository, market reader (anti-corruption layer over the option tables), run log |
| API | `OptionPracticeController` (`/api/v1/option-practice/me`), `AdminOptionPracticeController` (`/api/v1/admin/option-practice`) |
| Worker | two hooks in `TsetmcPollingWorker` |
| Frontend | `components/app/option-practice`, `lib/option-practice`, routes `/option-practice` and `/m/option-practice` |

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
