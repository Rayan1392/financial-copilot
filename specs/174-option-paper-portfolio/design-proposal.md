# Design Proposal: Option Practice — Paper Portfolio on End-of-Day Data (Feature 174)

Status: Gate A: Approved by the owner on 2026-12-01 («Gate A فیچر ۱۷۴ تأیید، با پیشنهادهای OQها موافقم»; OQ-241 to OQ-251 = agent's proposals, trading hours of OQ-245 confirmed) — amended on 2026-12-01: D3 hybrid fill, approved by the owner («ب تأیید، ساعت معاملات هم همان ۰۹:۰۰ تا ۱۲:۳۰ است»; OQ-252)

## Feature Folder   `174-option-paper-portfolio`
## Layers / Area    backend, database, frontend, ops · FinancialData, Authentication, Administration
## Priority         P2
## Complexity       XL (delivered in three slices; each slice has its own Gate B)
## Depends On       170-option-contract-analytics, 171-option-scenarios, 172-option-screening-and-iv-history, 173-options-learning-guide (all released)
## References       `specs/173-options-learning-guide/design-proposal.md` section 11 (ideas 1–8), `docs/domain-glossary.md` (Option Market, Features 167–172), OQ-189, OQ-193, OQ-217, OQ-228, OQ-237, OQ-238, `specs/bugs.md` BUG-070, BUG-073

## Request

Owner, 2026-12-01: «طرح گیمیفیکیشن را بنویس با طرح شماره 7 یعنی پرتفوی مجازی با داده پایان روز موافقم.»
Idea 7 of Feature 173: "a virtual balance on end-of-day data to practise positions". The principles recorded there
still bind this design: reward learning, never trading or returns; no real money; no public ranking by profit; no
wording that recommends a contract.

## 1. Findings (read-only discovery)

- **Prices.** `OptionDailyAnalytics` (Feature 172) has one row per contract and trading date with the terms of that
  date, the underlying price, price basis, bid, ask and their level-1 depth, open interest, Greeks and implied
  volatility. It is computed once after the close (17:00; Wednesday 20:00) and kept for three years. The whole history
  a portfolio needs is already stored; no new provider call is needed.
- **What the price is.** The intraday polling stops at 12:30, so the book in an end-of-day row is the last book of the
  session, not a closing auction price.
- **Coverage.** Production, 2026-11-30: 1,938 contracts, 702 with a market price (264 mid, 438 last trade), 1,236 with
  none. Most contracts cannot be bought or sold on a given day. An unfilled order is the normal case and must be
  explained, not hidden. How many rows have an ask or a bid was not read (query in section 12).
- **Rows can change later.** A manual snapshot rerun updates the rows of the latest trading date. Started after the
  next session has opened and before its first daily price is stored, it can write the new session's book into the old
  date (`IsOrderBookCurrent` accepts a book newer than the trading date). Read in the code, not reproduced; recorded as
  BUG-073. A simulator must not fill on such a row (D3).
- **No run-complete marker.** The snapshot is saved per underlying in separate transactions and no row says the run
  finished; a job that polls for new rows could start halfway. It must run after the snapshot call, in the same block.
- **Failed underlyings.** An underlying can be missing for a date (halted, failed). BUG-070 left nine out for a day.
- **Term changes.** The exchange changes strike and contract size after a corporate action; `OptionContractTermChanges`
  logs it by contract identity, and each daily row carries that date's terms.
- **Fees.** `OptionTradingCosts` (trade 0.1%, exercise 0.05%, transfer tax 0.5%) and the payoff and break-even
  arithmetic exist in Domain and are reused, not copied.
- **Settlement.** Exercise is never automatic (OQ-237). Settlement dates, a settlement price and writer default have no
  source and the owner decided not to model them for now (OQ-238). Margin («وجه تضمین») rules have no source at all.
- **Users and data.** `FollowedSymbols` is the precedent for personal data: `ICurrentActorContext`, `*Self` policies,
  `AuthenticatedActor` rate limit, routes under `_app`. The repository has no account-deletion flow.
- **Database.** Seven DbContexts migrate at api startup. BUG-067: the next `FinancialProviderDbContext` migration would
  also create two unrelated tables; this feature must not use that context.
- **Earlier decisions.** The owner declined buttons on option answers twice (OQ-185, OQ-210).

## 2. What it is

A page «تمرین اختیار معامله» where a signed-in user receives a virtual balance and practises buying and selling real
listed option contracts at end-of-day prices. The learning is in the loop around the trade, not in the profit:

1. **Think** — before an order, the user writes a short reason and answers one question («این قرارداد در سررسید از چه
   قیمتی به بالا سود می‌دهد؟»); the answer is shown at once with the explanation and a link to the guide section.
2. **Order** — a buy or sell with a limit price, checked once in the session and once after the close (D3), always with
   the reason.
3. **Follow** — every day the position shows its value and what moved it.
4. **Decide** — sell before expiry, ask for exercise, or let it lapse. Doing nothing means nothing is exercised.
5. **Review** — the closed position is put beside the reason and the answer the user gave at the start.

Every screen carries the fixed label «شبیه‌سازی آموزشی؛ پول و سفارش واقعی نیست».

## 3. Scope by slice

**Slice 1 — portfolio (usable alone).** Account with a virtual balance; long calls and long puts; limit orders filled
by the two checks of D3; daily valuation; expiry with the exercise request; history and ledger; reset; admin run and
switch; page on desktop and phone.

**Slice 2 — learning layer.** The question before the order with feedback (idea 2); review of a closed position; the
daily breakdown into price, time and volatility from the stored Greeks; missions about skills (idea 6) and a level
badge (idea 8), both private and never based on profit.

**Slice 3 — covered call.** A virtual share leg and a written call against it. Needs OQ-243. Designed in its own
change after slice 1 has been used; nothing in slices 1 and 2 depends on it.

## 4. Out of scope

Real orders or any broker link; naked writing, margin and margin calls (no source of the rules); spreads;
continuous intraday fills and live valuation; leaderboards, public profiles, sharing pictures of returns; rewards with money value (credits, discounts);
recommendations, signals or "best trades"; chat commands and Telegram/Bale screens; push notifications; model or LLM
calls; ideas 1, 3, 4 and 5 of Feature 173 (they stay in the backlog).

## 5. Key decisions

### D1. Own bounded context: Option Practice (تمرین اختیار)

Domain terms: practice account, practice order, practice position, fill, ledger entry, journal entry. It references
contracts by instrument identity only. Market figures come through a port owned by this context
(`IPracticeMarketReader`), implemented over the stored daily rows; Feature 172 types do not enter its Domain. The
Feature 170/171 calculators are used for figures shown next to an order, so no formula is repeated.

Aggregate `PracticeAccount` (root): cash, reserved cash, positions and pending orders, bounded (D8). One account is one
transaction. Ledger and history rows are append-only and written by the same transaction.

### D2. Orders are limit orders, decided in the session or after the close (D3)

A buy carries the highest price and a sell the lowest price per share. A buy reserves limit × size × contracts + fee,
rounded up to whole rial, so cash can never go negative. A sell reserves the contracts. An order may be cancelled until
12:00 of its trading date: cancelling between that time and the end-of-day check would let a user withdraw after seeing
the close. No order is filled when it is placed.

### D3. Fill rule — no look-ahead, no invented price (amended, OQ-252)

Owner, 2026-12-01: «ب تأیید، ساعت معاملات هم همان ۰۹:۰۰ تا ۱۲:۳۰ است» (option B of the question whether practice is
possible while the market is open). An order is judged at most twice:

1. **In the session.** Against the first order book fetched **after** the order was created: the first successful
   order-book sync that started after it, between 09:00 and 12:30 of a date on which the underlying has traded. Never
   against the book the user was looking at, which may be a minute old. Checked once per order.
2. **After the close**, when the session check did not fill it or did not run: against the end-of-day row of its trading
   date, if `Source = EndOfDay` and the row was computed after the close and before the next session opens (09:00).

The order's trading date is the day it was created when created before 12:00 of a session day (Saturday to Wednesday),
otherwise the next session day. At both points a buy needs an ask ≤ the limit with depth ≥ the quantity and is filled at
the ask; a sell is the same with the bid; neither the contract nor the underlying may be halted.

After the second check the order ends **unfilled with its reason** (no seller, no buyer, price beyond the limit, depth
too small, halted). Only when the date has no usable row for the contract does it wait, for at most five dates with
data, then ends as «داده نبود». No partial fill, no fill at the mid, the last trade or the theoretical value. Level 1
only; other users' virtual orders do not use up depth. These simplifications are stated on the page.

**No round trip in one day.** Contracts bought on a trading date can be sold from the next trading date. A buy is
refused when the contract expires on the order's trading date. Values and P&L stay end-of-day (D4).

Stale book guard: on a holiday, or before an instrument's first quote, the provider may still return an older book. The
session check requires an underlying quote dated today, and a level that changed today (`ObservedAt`) with a provider
time between 08:45 and the sync's start. The sync updates `ObservedAt` only when something in the level changed, its
provider time included, so a book left over from an earlier day fails this test.

Why not the price shown now: the last stored close is already known, so filling on it would let a user buy yesterday's
price after today's rise; a live price from elsewhere would do the same to a book that is a minute old.

### D4. Valuation

Position value = price basis of the date × contract size of the date × contracts (Feature 170's basis). With no market
price that day, the last known price is kept **with its date shown**, and the total says how many positions are not
current. The theoretical value is shown beside it as a model figure and is never used as the value. An additional
"if sold now" figure uses the bid after fee when there is one. All money is whole rial; P&L is always after fees.

### D5. Expiry: nothing happens by itself

- Reminders on the page from seven days before expiry.
- The holder may file or withdraw an **exercise request** until the cut-off of the expiry date.
- Requested: after the expiry date's close the position is settled on the same assumption as Feature 171 («فرض تسویهٔ
  فیزیکی با درخواست دارنده»). Call: pays strike × size and the exercise fee, the shares are valued at the underlying's
  price of that date and taken as sold. Put: the mirror, with the exercise fee and transfer tax. The free cash must
  cover the strike (call) or the shares (put) on that date; otherwise the request is refused and the position lapses,
  with the reason. A request out of the money is allowed, as in the rules of OQ-237, after a warning with the loss.
- Not requested: the position lapses at zero, with an explanation of why.
- No underlying price on the expiry date: settled on the first later date with one, for at most ten trading dates;
  then closed at cost as «ابطال‌شده به دلیل نبود داده», outside every statistic.

This does not model settlement dates, a settlement price, writer default or the delay of receiving shares (OQ-238
stays as answered); the page says so. OQ-246 asks the owner to accept it.

### D6. Term changes

A position follows its contract identity. When strike or size changes, the contracts stay, the value uses the new
size, the cost stays in total rial, and the history shows «مشخصات قرارداد تعدیل شد» with both values. The daily
breakdown (D9) skips that day. A pending order whose contract changed is cancelled and its cash released. An expiry
change moves the position's expiry.

### D7. End-of-day run

Use case `RunPracticeEndOfDay(date)`, called in the worker's end-of-day block right after a snapshot that returned a
trading date, and by an admin endpoint. Per account, in its own transaction and in this order: term changes, fills,
expiries, valuation, history row. Idempotent on (account, date) through a unique history row; a failed account is
rolled back, counted, logged and retried by the next run; the others continue. Accounts are read in keyset pages of 200
with an overall time limit, and an unfinished run resumes from the accounts without the date's row. An account that
missed dates processes them oldest first, at most 30 per run. Accounts with no position and no pending order get no
daily row. The run never calls a provider and never changes market data. A failure of the run is logged and does not
affect the polling loop.

### D8. Bounds

One account per user; at most 20 open positions, 20 pending orders, 1,000 contracts per order, a 500-character reason;
daily history kept 400 days and a closed cycle 2 years, with bounded deletes per run. A reset (OQ-247) closes the cycle
and starts a new one; the old cycle stays readable until its retention. Writes need an idempotency key and use an
optimistic version with a bounded retry; a duplicate key returns the first result.

### D9. Learning layer (slice 2)

- **Daily breakdown** between consecutive dates of one contract, per share, from the previous day's stored Greeks:
  price ≈ Δ·ΔS + ½Γ·ΔS², time ≈ Θ·days, volatility ≈ ν·ΔIV points, and **the rest, always shown**. Only when both days
  have a market price and an implied volatility and the terms did not change; otherwise «این روز قابل تفکیک نیست».
- **Missions** reward an action that shows understanding: writing a reason before an order, answering the break-even
  question, reading the breakdown of a day that time decay dominated, closing before expiry, deciding about exercise
  knowingly, reviewing a losing trade. None requires a profit, a number of trades or a streak of trading days, so no
  mission pushes the user to trade more.
- **Level badge** («مبتدی»، «متوسط»، «پیشرفته») from missions only, private in the page.

### D10. Wording

Neutral, as Features 168–173: the four banned words stay banned («بهترین»، «مناسب»، «پیشنهاد»، «فرصت»), by test. P&L is
never celebrated (no confetti, no rank, no "you beat the market"), and profit and loss use the same layout. A standing
sentence says what the simulation leaves out: depth, queues, delays, margin, taxes on gains, feelings about real money.

*Amended on 2026-12-01 by OQ-266 (change `broker-style-terminal`, Gate A): profit, loss and price changes are green and
red **with** their sign, as on a broker's panel, never colour alone; both have the same size and weight, zero has no
colour, and nothing moves or celebrates. The colours meet 4.5:1 on every surface of both themes (`.gain-text`,
`.loss-text` in `styles.css`; measured 5.17:1 or more). The rest of D10 stands.*

## 6. Data model (draft; new `OptionPracticeDbContext`, additive, rial as `numeric(20,0)`)

| Table | Content | Key constraints |
|---|---|---|
| `PracticeAccounts` | tenant, actor, cycle number, cash, reserved cash, version, last processed date | unique (tenant, actor); cash and reserve ≥ 0 |
| `PracticeOrders` | account, cycle, contract identity and terms, side, quantity, limit, reason, status, outcome code, dates, idempotency key | unique (account, key); index (status, account) |
| `PracticePositions` | account, cycle, contract identity, quantity, reserved quantity, total cost, opened and closed dates, closing kind, exercise request | unique open position per (account, contract) |
| `PracticeLedgerEntries` | account, cycle, date, kind, amount, balance after, reference | append-only |
| `PracticeDailyRecords` | account, date, cash, value, positions not current | unique (account, date) |
| `PracticeMissionProgress` (slice 2) | account, mission code, completed at | unique (account, code) |

No foreign key to market tables (another context). A separate context avoids BUG-067 and lets the feature be removed
without touching market data. Migration: creates tables only; rollback is the previous image, the tables stay unused.
One more context is added to the api's migration list at startup.

## 7. API (draft, all `private, no-store`, actor-scoped)

`GET /api/v1/option-practice/me` (account, positions, pending orders) · `POST …/me/account` (start) · `POST …/me/orders`
· `DELETE …/me/orders/{id}` · `POST|DELETE …/me/positions/{id}/exercise-request` · `GET …/me/history` (keyset pages) ·
`GET …/me/quote?contract=` (figures before an order) · `POST …/me/reset` · `DELETE …/me` (erase own practice data) ·
`POST /api/v1/admin/option-practice/end-of-day` (DataAdmin) · `GET /api/v1/admin/option-practice/summary` (counts only).

New permissions `option-practice.read.self` and `option-practice.write.self`. Failure codes are explicit and not
retryable unless stated: switched off (503), insufficient cash, not listed, expired, limit out of bounds, too many
orders, version conflict (409, retryable). An id of another user's object answers 404.

## 8. Frontend

Route `/_app/option-practice` and its phone counterpart under `/m`. Sections: balance and today's change; open
positions (cards on phones, no sideways scroll, as Feature 168); pending orders with the judging date; order form with
the figures of Feature 170 and a P&L-at-expiry line; history and journal; missions (slice 2). Dates in Jalali, numbers
Persian, both themes, 320–1920px. The order form always shows «سفارش یک بار در ساعت بازار و یک بار پس از پایان روز
بررسی می‌شود؛ ممکن است انجام نشود» and the largest possible loss.

Entry points (OQ-250): the account menu and one link at the end of `/options-guide`. No button on option answers.

## 9. Security, reliability, observability

- Personal data: reasons are free text by the user; never logged, never sent to a model, not visible to admins; length
  limited and rendered as text. Admin sees counts only (OQ-251).
- Switches: `OptionPractice:Enabled` (page and API), `OptionPractice:EndOfDayEnabled` (daily run) and
  `OptionPractice:SessionFillEnabled` (session check), all off by default, validated at startup. With the session check
  off, orders are judged after the close only. With the page off, data is kept and nothing is processed wrongly: the next run catches up.
- Log per run: accounts done, skipped and failed, orders filled and unfilled by reason, expiries, duration. Warning
  when the newest processed date is older than the newest snapshot date.
- Rate limit `AuthenticatedActor` plus a write limit; no money, credit or entitlement is touched by any path.

## 10. Alternatives considered

- **Fill at the last close at once.** Simple and instant, but gives free look-ahead and prices nobody could get.
- **Continuous intraday fills and live valuation** (option C). More real, but needs constant processing and invites day
  trading. The owner chose option B on 2026-12-01: one session check, end-of-day valuation.
- **Past-data replay** (practise on an old period, quickly). Good for teaching, but only as deep as the stored
  snapshots (since the end of November 2026; backfilled rows have no book). Backlog.
- **Browser-only storage.** No server data, but a daily portfolio needs the server's dates, and it would be lost with
  the browser data.
- **No exercise at all in slice 1** (positions lapse or are sold). Smaller, but an in-the-money position becoming zero
  with no possible action teaches something false.

## 11. Risks

| Risk | Mitigation |
|---|---|
| Read as encouragement to trade, or as a brokerage | Fixed label, D10, no ranking or reward, no buttons on answers; OQ-242 before release |
| Most orders stay unfilled because of thin books, and users give up | Reason for every order, the list of contracts with a book today, coverage measured first (section 12) |
| Wrong expiry rules taught | Same assumptions as Feature 171, stated on the page; owner accepts them (OQ-246) |
| A bad row (late rerun, wrong quote) creates a false profit | D3 time rule; recorded fills are never rewritten; an admin correction is a new ledger entry |
| Users compare virtual returns and take more risk with real money | D10; the practice never shows an annualised return |
| Running cost | No provider or model call; one bounded run per day |

## 12. Check before Gate B

Coverage of the fill rule on production (read-only; run by the owner):

```sql
SELECT "TradingDate", count(*) AS contracts,
       count(*) FILTER (WHERE "Ask" IS NOT NULL AND "AskDepth" > 0) AS can_buy,
       count(*) FILTER (WHERE "Bid" IS NOT NULL AND "BidDepth" > 0) AS can_sell,
       count(*) FILTER (WHERE "Ask" IS NOT NULL AND "Bid" IS NOT NULL) AS two_sided,
       count(DISTINCT "UnderlyingInstrumentId") FILTER (WHERE "Ask" IS NOT NULL) AS underlyings_can_buy
FROM "OptionDailyAnalytics" WHERE "Source" = 'EndOfDay' GROUP BY 1 ORDER BY 1 DESC LIMIT 10;
```

If few contracts can be bought on a normal day, D3 is revisited (for example, a longer waiting time) before planning.
Result sent by the owner on 2026-12-01 (the only end-of-day date so far):

| TradingDate | contracts | can_buy | can_sell | two_sided | underlyings_can_buy |
|---|---|---|---|---|---|
| 2026-11-30 | 1938 | 970 (50%) | 1551 (80%) | 917 (47%) | 30 |

D3 stands. Not measured: whether the level-1 depth covers usual order sizes; other days.

Second query (read-only, for the owner after the next session): the same coverage per day with the level-1 depth against
the order size, in contracts.

```sql
SELECT "TradingDate", count(*) AS contracts,
       count(*) FILTER (WHERE "Ask" IS NOT NULL AND "AskDepth" >= 1)   AS buy_1,
       count(*) FILTER (WHERE "Ask" IS NOT NULL AND "AskDepth" >= 10)  AS buy_10,
       count(*) FILTER (WHERE "Ask" IS NOT NULL AND "AskDepth" >= 100) AS buy_100,
       count(*) FILTER (WHERE "Bid" IS NOT NULL AND "BidDepth" >= 1)   AS sell_1,
       count(*) FILTER (WHERE "Bid" IS NOT NULL AND "BidDepth" >= 10)  AS sell_10,
       count(*) FILTER (WHERE "Bid" IS NOT NULL AND "BidDepth" >= 100) AS sell_100,
       percentile_cont(0.5) WITHIN GROUP (ORDER BY "AskDepth") FILTER (WHERE "AskDepth" > 0) AS median_ask_depth,
       percentile_cont(0.5) WITHIN GROUP (ORDER BY "BidDepth") FILTER (WHERE "BidDepth" > 0) AS median_bid_depth
FROM "OptionDailyAnalytics" WHERE "Source" = 'EndOfDay' GROUP BY 1 ORDER BY 1 DESC LIMIT 10;
```

Result sent by the owner on 2026-12-01 (still the only end-of-day date):

| TradingDate | contracts | buy ≥1 | buy ≥10 | buy ≥100 | sell ≥1 | sell ≥10 | sell ≥100 | median ask depth | median bid depth |
|---|---|---|---|---|---|---|---|---|---|
| 2026-11-30 | 1938 | 970 (50%) | 746 (38%) | 444 (23%) | 1551 (80%) | 1277 (66%) | 792 (41%) | 65 | 100 |

Reading: of the contracts that have the needed side, the depth covers 10 contracts for 77% (buy) and 82% (sell), and 100
contracts for 46% and 51%. The limit for small orders is a missing quote, above all the ask; from about 65 to 100
contracts the depth is the limit for half of them. No change to D3 is proposed from one date; to be repeated after some
more sessions. Not measured: the limit price, the session check, orders above 100 (the form accepts up to 1,000).

BUG-073 is fixed or the time rule of D3 is verified by test before slice 1 is released.

## 13. Acceptance criteria (draft; finalised after Gate A)

- AC-01: an order is judged first on the first book fetched after it, then on its trading date's row, and never on an
  earlier book or row. A row computed outside its window is not used.
- AC-02: every order ends filled at the ask or bid, unfilled with a reason, or cancelled; cash and reserves are never
  negative and equal the sum of the ledger after every step (property test).
- AC-03: rerunning a date changes nothing; a failed account does not stop the others and is completed by the next run.
- AC-04: an expired position without a request lapses at zero; with a request it settles to the figure Feature 171
  gives at expiry, to the rial.
- AC-05: a position without a market price shows its last price with the date; no model value enters a total.
- AC-06: a term change keeps the total cost and is shown in the history.
- AC-07: a user can never read or change another user's data; admins see no reason text and no single portfolio.
- AC-08: with both switches off nothing is reachable, visible or processed.
- AC-09: the fixed label is on every screen; banned words and ranking are absent (tests).
- AC-10: phone and desktop, 320–1920px, both themes, keyboard and screen reader for the order form.
- AC-11: no credit, entitlement, provider or model call on any path.
- AC-12 (owner, production): ten trading days of use with a test account before the page is opened to users.

## 14. Questions for the owner

| ID | Question | Agent's proposal |
|---|---|---|
| OQ-241 | Scope of the gamification | Idea 7 as the core, with ideas 2, 6 and 8 as its learning layer (slice 2); ideas 1, 3, 4, 5 stay in the backlog |
| OQ-242 | Does a public trading simulator need a permission from or notice to the Securities and Exchange Organization, and who confirms it? | The owner confirms before release; development may go on with the switch off |
| OQ-243 | Positions | Slice 1: long calls and puts only. Covered call as slice 3. No uncovered writing until an official margin source exists |
| OQ-244 | Fill rule (D2, D3) | Limit orders, filled after the close at the last book's ask or bid with enough level-1 depth, otherwise unfilled with the reason |
| OQ-245 | Market fact: do options trade in the same hours the system polls (Saturday–Wednesday, 09:00–12:30), and is 12:00 a fair cut-off? | Yes to both, if the owner confirms the hours |
| OQ-246 | Expiry (D5), within OQ-237 and OQ-238 | Exercise only on request, settled on Feature 171's assumption; otherwise the position lapses at zero |
| OQ-247 | Virtual balance and reset | 100 million toman (1,000,000,000 rial) for everyone; one reset every 30 days; erasing one's own data is always possible |
| OQ-248 | Access, price and channels | Signed-in users, free (no credit), web and phone app only; no Telegram or notifications at first |
| OQ-249 | Ranking, sharing and rewards | None: no profit ranking, no sharing of returns, no credit reward |
| OQ-250 | Entry points | Account menu and the end of `/options-guide`; no button on option answers (as OQ-185, OQ-210) |
| OQ-251 | What admins may see | Counts only; no single portfolio and no reason text |

## 15. Delivery after Gate A

1. Slice 1 plan (`user-story.md`, `tasks.md`) after the section 12 query → Gate B → tracer bullet first: start account,
   one order, one end-of-day run, one valuation, shown on a plain page; then expiry, term changes, bounds, the design.
2. Slice 2 plan → its own Gate B, after the owner's ten-day use of slice 1.
3. Slice 3 as a change with its own Gate A.
