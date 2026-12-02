# Tasks: Broker-style terminal for the option practice

Status: Gate A: Approved by the owner on 2026-12-01 («Gate A تأیید، با پیشنهادها موافقم»); Gate B: Approved by the owner on 2026-12-02 («گیت B ... مورد تایید هست»)

## Feature Folder

`174-option-paper-portfolio/changes/broker-style-terminal`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The owner accepts starting while 174 AC-12 (real phone, screen reader) and AC-14 (ten trading days) are open: the
  order, fill and valuation code they check is not changed here.
- [x] No open question blocks this spec (OQ-266 to OQ-270 answered with Gate A).
- [x] The owner accepts, with Gate B, the correction in design D5: the chain's figures do not read the analytics switch, as in
  the released quote form.
- [ ] The tree carries Feature 176 and 077 work of other sessions, including `ServiceCollectionExtensions.cs`: edit and
  stage own hunks only, build and test in a clean worktree.

## Implementation Tasks

### 1. Tracer bullet: the chain, read-only

- [x] 1.1 Port `IPracticeMarketReader`: `ListUnderlyingsAsync`, `GetChainAsync`, `ListLatestPricesAsync`; implementation over
  the option snapshot reader, the stored session rows and the chain analytics of both sides (sequential, one DbContext).
  *`ListLatestPricesAsync` moves to task 2.1, its only user. The chain figures are a separate port method
  (`GetChainFiguresAsync`) so the use case can bound them. Session prices: the daily row of the latest quote's date, else the
  newest intraday row of that date, one query of scalar subqueries. Checked on test rows only: the local database has no
  option data (see 1.5).*
- [x] 1.2 Application: `GetPracticeUnderlyings`, `GetPracticeChain` (figures bounded by 5 seconds, duplicates of a strike), 15-second
  bounded cache with one computation per key; timeouts and limits in `OptionPracticeOptions`, validated at startup.
  *`PracticeChainBuilder` (scoped) and `CachedPracticeChainUseCase` (singleton); the shared computation runs in its own
  service scope (`ScopedPracticeChainComputer`, Infrastructure), which also logs the cost. A computation past the wait limit
  answers 503 `chain_unavailable`.*
- [x] 1.3 API: `underlyings`, `chain`, contracts, problem codes.
- [x] 1.4 Frontend: server functions with payload validation, query keys, a plain two-sided table on the page.
- [~] 1.5 Measure the largest underlying (contracts, milliseconds, queries) on the test database; record it here.
  *2026-12-02: the local database has no option contracts (newest intraday row 2026-11-18), so the measurement is on
  synthetic rows in the PostgreSQL test container (`Chain_OfALargeUnderlying_IsReadWithinASecond`): one expiry of 401
  contracts, 60 intraday and 20 daily rows each, after ANALYZE, pooled connections. Market part without figures: 10 queries,
  about 330 ms in the database; 289–438 ms warm end to end on a loaded machine (first read 5.9 s with query compilation).
  The Feature 168 snapshot reader is most of it; the session-price query took 61 ms. Not measured: the figures (two chain
  analytics) on real data. Open: one run against a database with current option data (owner).*

### 2. Account answer and history

- [ ] 2.1 `LatestPrice` and `LatestTradingDate` per position; history kind `trades` in contract, use case, repository, cursor.

### 3. Page frame

- [ ] 3.1 Wide layout of this route in `_app.tsx` (route static data, no import of chat code), rail and hidden market column
  without touching the saved preferences.
- [ ] 3.2 Balance strip, label, selectors, search, optional columns, legend, book time; device preferences survive an
  unavailable or broken storage.
- [ ] 3.3 Divider. `ui/resizable.tsx` has no user today and its classes belong to an older version of the package than the installed 4.x; check it
  first, else use the package's parts directly.

### 4. Chain and ticket

- [ ] 4.1 Chain table: sides, mirroring, sticky header and strike, price line, shading, badges, held and pending marks,
  opening position, row and column headers.
- [ ] 4.2 Ticket: the slice 1 form's logic moved, not rewritten; prices as limit, steppers, shares of the balance, focus.
- [ ] 4.3 Refresh, stale and failed states; market hours helper from `PracticeCalendar`'s hours (one constant file in the frontend).

### 5. Lower panel

- [ ] 5.1 Tabs, positions table with sums and the estimate, orders with filters, ledger, trades, days, events, lazy loading.
- [ ] 5.2 Exercise request, reminders, reasons, closing a position; settings and limits dialog.
- [ ] 5.3 `Signed` with colour tokens of both themes (contrast measured); comment and test of D10 changed with OQ-266.

### 6. Phone and narrow widths

- [ ] 6.1 One side below 1024px of content width, cards below 640px, tables of the panel as cards.
- [ ] 6.2 `/m/option-practice`: tabs and bottom sheet (`mobile/bottom-sheet.tsx`).

### 7. Documentation

- [ ] 7.1 `docs/option-practice.md` (page, endpoints, cache), 174 `design-proposal.md` D10 amendment, `specs/README.md`; `CHANGELOG.md` under
  `## [Unreleased]`: a `Changed` line.

## Tests

- [x] Application with fakes: both sides, duplicate strike, missing price, missing yesterday's price, figures failing and slow, unknown
  underlying and expiry, suggested underlying. *(`OptionPracticeChainTests`; the suggested underlying is a query, tested on
  PostgreSQL.)*
- [x] Cache: one computation for 50 callers, a cancelled first caller, a failed computation, expiry after 15 seconds, the entry limit.
- [ ] PostgreSQL: chain against stored rows with Arabic letter forms, trades page with its cursor, latest prices in one query.
- [ ] API: authorization, API client refused, 503, 404, 400, no-store, no field of another user.
- [ ] Architecture: the practice reaches market data only through its port; no AI package.
- [ ] Vitest: the 802-line slice 1 suite keeps every behaviour (AC-13); chain, ticket, panel, sums, refresh, storage errors, wording.
- [ ] Browser: ten widths in both themes, sideways scroll of page, chain and panel, keyboard-only order, axe, cold server render of the page.
- [ ] No live provider call and no live model call in any test.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release`: no failure outside `specs/test-baseline.md`;
  PostgreSQL tests run with Docker on.
- [ ] `dotnet ef migrations has-pending-model-changes --context OptionPracticeDbContext` reports none; no migration was added.
- [ ] In `src/frontend`: lint, test and build green; typecheck adds nothing beyond the baseline.
- [ ] Acceptance criteria checked; AC-14 by the owner.
- [ ] Reference docs and CHANGELOG updated; new questions, deferred work and defects recorded.

## Implementation Order

1 → 2 → 3 → 4 → 5 → 6 → 7, tests with each group. After 1 the result is shown to the owner in the browser before the
rest is built. Nothing is released before all groups are done.

## Expected Files

Backend: about 6 new (chain query, cache, contracts, tests aside) and about 8 changed (`OptionPracticeContracts.cs`,
`OptionPracticeUseCases.cs`, `EfCorePracticeMarketReader.cs`, `EfCorePracticeAccountRepository.cs`, controller, API contracts, options,
one registration file). Frontend: about 12 new components under `components/app/option-practice`, about 10 changed, `_app.tsx`
included. No migration, package, permission, switch or worker change.

## Risks

- **Real-trading look.** Label, «مجازی» and judging date on every view (AC-09); no broker name, logo or colours.
- **Load.** Cache and measured cost (1.5). If the largest underlying takes over 1 second, the figures come from the stored
  daily rows with their date, after asking the owner.
- **`_app.tsx` is shared by every page.** The change is limited to a route flag; the layout tests of the other pages run.
- **Cold render.** An import of `chat.functions` from this page breaks its first server render (found in slice 1); kept out by test.
- **A page users already have.** No switch separates old and new; rollback is the previous image, the data is untouched.

## Rollout (owner)

1. Release with the next version after the owner's word. No `.env` change, no migration.
2. AC-14 on a phone and a laptop in the session.
