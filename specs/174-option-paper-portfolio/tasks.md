# Tasks: Option Practice — Paper Portfolio (slice 1)

Status: Gate B: Approved by the owner on 2026-12-01 («Gate B فیچر ۱۷۴ مرحلهٔ ۱ تأیید، با کارهای باز شروع کن»); Gate A approved the same day

## Feature Folder

`174-option-paper-portfolio`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The coverage query of design section 12 was run on production and its result accepted by the owner. If few
  contracts can be bought on a normal day, D3 is revisited. The owner sent the result on 2026-12-01, after Gate B (design
  section 12): half of the contracts can be bought, so the condition is not met and D3 stands. Only one date existed and
  depth against the order size was not measured; the query is repeated at the 1.1 checkpoint. Accepted by the owner on
  2026-12-01 («گروه‌های ۲ تا ۸ را شروع کن، با هر دو پیشنهادت موافقم»); the query is run again after the next session.
- [x] The features in `Depends On` are done, or the owner accepts starting with their open items. Open on 2026-12-01:
  169 task 2.5 (reference fixtures), 170 AC-12, 171 AC-11, 172 task 2.7 (backfill dry run), 5.3 (model filters) and
  AC-13, 173 AC-04 `[~]`. Accepted by the owner with Gate B («با کارهای باز شروع کن»).
- [x] BUG-073: it stays open and is not fixed first (owner, 2026-12-01, same message). This feature does not depend on the fix;
  the time rule of D3 excludes such rows (AC-02).

## Implementation Tasks

### 1. Tracer bullet (walking skeleton, switches off)

- [x] 1.1 One path end to end with the simplest rules: start, one buy order, end-of-day fill, valuation, a plain page.
  Real tables, real worker hook, PostgreSQL test. It validates the context, the migration, the port and the hook.
  Built 2026-12-01 (not committed), switches off. See "Checkpoint 1.1" at the end; the owner saw it and said to start groups 2–8 the same day.

### 2. Domain (`Domain/OptionPractice/`, pure)

- [x] 2.1 Value objects: `Rial`, `ContractRef` (identity and terms), `PracticeQuantity`, `LimitPrice`, `TradingDay` rules
  (session days, 12:00 cut-off).
- [x] 2.2 `PracticeAccount` root: start, place, cancel, apply fill, file or withdraw the exercise request, apply term
  change, expire, value, reset; reserves, sellable quantity, bounds of design D8, proportional cost.
- [x] 2.3 `PracticeFillPolicy`: session and end-of-day judgement with one reason; row window; stale-book guard.
- [x] 2.4 Settlement through the Feature 171 position figures (`OptionPosition`, `OptionTradingCosts`); no new formula.

### 3. Application (`Application/OptionPractice/`)

- [x] 3.1 Ports: `IPracticeAccountRepository`, `IPracticeMarketReader` (book of a sync, end-of-day rows of a date, term
  changes, quotes), `IPracticeRunLog`.
- [x] 3.2 User use cases: start, get, quote, place, cancel, exercise request, history, reset, erase.
- [x] 3.3 `RunPracticeSessionCheck(syncStartedAt)` and `RunPracticeEndOfDay(date)` with bounds, per-account transaction,
  catch-up, retries and counts.
- [x] 3.4 `OptionPracticeOptions` (switches, balance, bounds, cut-off, reset days) validated at startup.

### 4. Infrastructure

- [x] 4.1 `OptionPracticeDbContext`, configurations, design-time factory, migration `Feature174OptionPractice`; added to
  `DatabaseMigrationExtensions`.
- [x] 4.2 Repository (version concurrency, idempotency key, keyset pages) and bounded retention.
- [x] 4.3 Market reader over `FinancialIngestionDbContext`: anti-corruption mapping, one query per date.

### 5. Worker and configuration

- [x] 5.1 `TsetmcPollingWorker`: the order-book step reports success and its start time, then the session check; the
  snapshot step returns its date, then the end-of-day run. Both behind their switches and inside their own try/catch.
- [x] 5.2 `OPTION_PRACTICE_ENABLED`, `OPTION_PRACTICE_END_OF_DAY_ENABLED`, `OPTION_PRACTICE_SESSION_FILL_ENABLED` (default
  false) in `appsettings.json`, `docker-compose.yml` and `.env.example`.

### 6. API and permissions

- [x] 6.1 Two permissions, policies limited to web users, `WebUserDefaults`; test that a user who existed before the
  deploy receives them, and whether an open session needs a new sign-in.
- [x] 6.2 `OptionPracticeController` and `AdminOptionPracticeController`, contracts, problem codes, write rate limit.

### 7. Frontend

- [x] 7.1 Server functions and query keys; payload validation.
- [x] 7.2 Page and phone route: start, balance, positions, orders, order form, history, settings; all empty, loading,
  error, switched-off and stale states.
- [x] 7.3 Entry points: account menu, phone account page, end of `/options-guide`; hidden while the switch is off.
- [x] 7.4 Wording module with the fixed label and the banned-word test; copy checked against the UI glossary.

### 8. Documentation

- [x] 8.1 `docs/option-practice.md`, `docs/domain-glossary.md` (Option Practice), `docs/architecture.md`,
  `specs/README.md`; a CHANGELOG line only when the owner releases it to users.

## Tests

- [x] Domain: every rule, boundary values (08:45, 09:00, 12:00, 12:30, 1 rial, 1,000 contracts), and the property test of AC-03.
- [x] Application with fakes: both checks, stale book, late row, missing underlying, catch-up, failed account, bounds.
- [x] PostgreSQL: migration up and down, uniqueness, concurrency (AC-11), rerun (AC-04), retention, volume (AC-13).
- [x] API: authorization, 404 for others, idempotency, switched off, problem codes, no reason text in admin or logs.
- [x] Worker: hooks only after success; a failing run does not stop polling; switches off = unchanged calls.
- [x] Architecture: the context references no other context's Domain except the option figures it reuses; no AI package.
- [x] Frontend: Vitest for every state; browser check at ten widths in both themes; axe on the form.
- [x] No live provider call and no live model call in any test.

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release`: no failure outside
  `specs/test-baseline.md`; PostgreSQL tests run with Docker on, not skipped.
- [x] `dotnet ef migrations has-pending-model-changes --context OptionPracticeDbContext` reports none, and no other
  context gets a migration.
- [x] In `src/frontend`: lint, test and build green; typecheck adds nothing beyond the baseline.
- [~] Acceptance criteria checked; AC-14 by the owner.
- [x] Reference docs updated; new questions, deferred work and defects recorded.

## Implementation Order

1 → 2 → 3 → 4 → 5 → 6 → 7 → 8, tests with each group. After 1 the result is shown to the owner before the rest is built:
it is the cheapest point to see a wrong assumption.

## Expected Files

About 25 new backend files (`Domain/OptionPractice`, `Application/OptionPractice`, `Infrastructure/OptionPractice`, two
controllers, contracts), about 15 new frontend files, one migration. Changed: `TsetmcPollingWorker.cs`,
`DatabaseMigrationExtensions.cs`, two registration files, `FinancialCopilotPermissions.cs`, `AuthorizationPolicies.cs`,
`appsettings.json`, `docker-compose.yml`, `.env.example`, `account-menu.tsx`, `m.account.index.tsx`,
`options-guide-page.tsx`.

## Risks

- **Polling loop.** The two hooks run inside the loop that feeds live prices. Bounded time, own try/catch, own switches;
  the loop's tests run with the hooks on, off and failing.
- **Thin books.** Most orders may stay unfilled; measured before Gate B.
- **Stale book of the provider.** The guard relies on `ObservedAt` changing only with the level (checked in the sync
  code). A level removed and reported again by the provider gets a new `ObservedAt`; then only its provider time and the
  underlying's quote date protect. Remaining case: such a level from an earlier hour of an earlier day.
- **Migration at api startup.** A failing migration would stop the api. Additive tables only, tested up and down on a
  fully migrated database.
- **Permissions.** Adding to `WebUserDefaults` changes every user's role; the API stays 503 until the switch is on. A
  session that carries permissions from before the baseline ran may need a new sign-in; verified in 6.1.
- **Two tables beyond the design draft.** `PracticePositionEvents` (history of D5 and D6) and `PracticeRuns` (counts for
  OQ-251 and the freshness warning). Part of what Gate B approves.

## Rollout (owner)

1. Deploy (one additive migration, no backup is taken by the deploy). Switches stay off.
2. Turn on the end-of-day run, then the page, for the test account's ten trading days; then the session check. The page
   switch opens the page to every signed-in user; accepted by the owner on 2026-12-01 instead of an account list.
3. OQ-242 confirmed → CHANGELOG line → release to users.

## Checkpoint 1.1 (2026-12-01)

Verified:

| Check | Result |
|---|---|
| Backend build | 0 errors, 0 warnings |
| Feature unit and worker tests | 48/48 |
| Feature integration tests (real PostgreSQL, none skipped; one drives the whole path over HTTP) | 14/14 |
| Architecture suite | 37/37 |
| Unit suite | 31 failures, all in `specs/test-baseline.md`, BUG-050 or BUG-059 |
| Integration suite | 252 failures; the same classes on clean `36f69f61` fail 249 times. Of the three only on this tree, two pass when run alone and one fails on clean HEAD too (BUG-074) |
| Page tests (Vitest) | 22/22 |
| Frontend suite | 3 tests and 3 scripts fail, all known (BUG-024, BUG-025, BUG-027, BUG-051) |
| Typecheck | 37 errors, the baseline; none in the new files |
| Browser, dev server with a fake API, ten widths, both themes, axe, page errors | 32/32 |

Not checked: a real worker run, production data, a real phone.

Found by the browser check and fixed: the page stayed in the loading state when the token was refreshed while it loaded
(BUG-075 is the shared cause). A refresh no longer closes a half-written order, and one person's data is never shown to
the next one signed in on the same browser.

Left out on purpose until groups 2–8: session check, sells, cancel, exercise and expiry, term changes, reset and erase,
history pages, the rule for five sessions without a quote, write rate limit, tables `PracticePositionEvents` and
`PracticeRuns`, entry points, phone route.

Deviations: the migration is unreleased and is regenerated with the remaining columns; `DatesWithoutRow` was added; the
content of a repeated request is compared field by field instead of through a hash. A row written by a manual snapshot
during the session that does not change later keeps its old time and counts as no data (the order waits).

## Groups 2–8 (2026-12-01)

Built, switches off. Verification is in the table "Final verification".

Deviations from the approved text, none of which changes a rule:

- Only placing an order carries an idempotency key (requirement 9). Starting, cancelling, the exercise request and erasing
  are idempotent by nature; a reset carries the cycle the user saw, so a repeated one changes nothing.
- The content of a repeated order is compared field by field; `PracticeOrders` has no `ContentHash`.
- No separate value objects `PracticeQuantity` and `LimitPrice`: the root checks both in one place and they carry no
  behaviour of their own. `Rial` and `PracticeContract` exist.
- Extra columns: `UnderlyingInstrumentId`, `UnderlyingIsFund`, `DatesWithoutRow`, `DatesAwaitingPrice`.
- The session check has no effect while the end-of-day run is off: nothing would value or expire what it opens.
- While the session check is off the form says «سفارش یک بار پس از پایان روز بررسی می‌شود؛ ممکن است انجام نشود» instead of the
  sentence with two checks.
- Task 6.1: a user from before the deploy gets the permissions, and an open session has them at once (the approved text
  expected 403 until a new sign-in). The user story is corrected.
- The account menu gets the switch state from the sidebar (`showPractice`). With the query inside the menu, the dev
  server's first render of `/option-practice` failed on the order of module loading; the production build did not.
- The link at the end of the guide appears only in a tab that already has a session, so a guest causes no request.
- «If sold now» and the theoretical value beside every position are left out (`specs/backlog.md`).

## Final verification (2026-12-01)

| Check | Result |
|---|---|
| Backend build (Release) | 0 errors, 0 warnings |
| Feature unit and worker tests | 143/143 |
| Feature integration tests (real PostgreSQL, none skipped) | 48/48 |
| Architecture suite | 37/37 |
| Unit suite | 28 failures, 25 names, all known before; none new |
| Integration suite | 251 failures. Against clean `36f69f61` two names are new: the known unstable BUG-074 (fails on clean HEAD too), and one test of this feature that placed two orders at the same instant and so depended on random ids. The test was fixed (6 repeated runs green) and the feature tests were run again; the whole suite was not |
| Pending model changes of `OptionPracticeDbContext` | none |
| Page and entry-point tests (Vitest) | 61/61 and 9/9 |
| Frontend suite | 1009 pass; 3 tests and 3 scripts fail, all known (BUG-024, BUG-025, BUG-027, BUG-051) |
| Typecheck | 37 errors, the baseline; none in the new files |
| Lint | new files clean; the errors left in the tree are line endings and formatting from before |
| Production build | green; `/option-practice`, `/m/option-practice` and `/options-guide` render on the local worker runtime |
| Browser, dev server with a fake API: ten widths on desktop and `/m`, both themes, axe, keyboard, entry points | 158/158 |
| Options guide browser script | 54/54 |

Not checked: a real worker run, production data, a real phone, a real screen reader.
