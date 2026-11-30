# Tasks: Option Screening and IV History (options analytics P3)

Status: Gate A: Approved by the owner on 2026-11-29 — Gate B: Approved by the owner on 2026-11-29 («Gate B تأیید، با پیشنهادهای OQ-220 تا 222 موافقم، پیاده‌سازی کن»)

## Feature Folder

`172-option-screening-and-iv-history`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`,
  "Recording Approval").
- [~] The features in `Depends On` are done. Open today: Feature 169 task 2.5 and AC-04 (reference fixtures), Feature
  170 AC-12 not recorded. The plan presented for Gate B named both and asked whether to start with them open; the
  owner answered «پیاده‌سازی کن». Read by the agent as accepting the start (as for Features 170 and 171); neither item
  changes this feature's code.
- [x] Read `user-story.md`, `ux-requirements.md`, the references they list and the relevant `docs/` files.
- [x] OQ-220, OQ-221 and OQ-222 are answered (owner, 2026-11-29, with Gate B: agent's proposals).

## Implementation Tasks

### 1. Domain (pure, `Domain/Financial/Options/Analytics/`)

- [x] 1.1 `ImpliedVolatilityHistory`: pick the day's series contract (requirement 10), rank, percentile, window and
  minimum (11–12), backfilled count.
- [x] 1.2 `OptionScreen`: filter and sort value objects validated at construction, universe rule, deterministic
  ordering with missing-last and symbol tie-breaker, total count.
- [x] 1.3 `OptionPriceBasisKind.Close` for backfilled rows (never produced by `PriceBasisPolicy`).

### 2. Snapshot, backfill and storage

- [x] 2.1 `OptionDailyAnalyticsRow`, configuration and the additive migration.
- [x] 2.2 Port `IOptionDailyAnalyticsStore` (upsert rules of requirement 3, latest-date read, per-underlying history,
  bounded retention) and its EF Core adapter.
- [x] 2.3 `OptionDailyAnalyticsSnapshotUseCase`: one underlying per batch through `OptionAnalyticsCalculator`; counts,
  IV failures, duration, correlation id.
- [x] 2.4 Worker: run after the end-of-day datasets and instrument states in `TsetmcPollingWorker`, switch
  `TsetmcPolling:OptionAnalyticsSnapshotEnabled` (env `TSETMC_OPTION_ANALYTICS_SNAPSHOT_ENABLED`, default off);
  `docker-compose.yml`, `.env.example`.
- [x] 2.5 Historical reader (stored contracts and daily trades of a date, underlying raw close, adjustment events) and
  `OptionDailyAnalyticsBackfillUseCase` with dry run, per-call bound and cursor (requirements 6–9).
- [x] 2.6 `AdminOptionAnalyticsController`: `snapshot` and `backfill` routes (DataAdmin).
- [ ] 2.7 **Checkpoint (owner, needs a release):** run the backfill dry run on production; send the report. The real
  backfill runs only after the owner has seen the coverage. Later tasks do not wait for it.

### 3. IV history in the volatility answer

- [x] 3.1 `UnderlyingVolatilityUseCase` adds the history per side; payload version 4 with optional members; mapper
  rounding; versions 1–3 still read.
- [x] 3.2 Volatility API response and text composer (history, observation count, backfill note, "not enough history").

### 4. Screener

- [x] 4.1 `OptionScreenerUseCase`: latest snapshot joined with current books, quotes, open interest and trading states;
  no IV solving; `OptionScreenAnalysis` payload (rows, filters, sort, total, both data times, flags).
- [x] 4.2 `GET /api/v1/market/options/screener` with a versioned contract, 422 and 503.
- [x] 4.3 PostgreSQL performance test over a full-market data set (AC-06):
  `OptionScreen172PostgreSqlTests.Screener_OverTheWholeMarket_HasP95Under500Ms`, 2,000 contracts. Run on 2026-11-30
  with Docker. The first run failed (p95 775 ms): the fixture turns connection pooling off, and the screener's seven
  queries each opened a new connection (about 70 ms through Docker Desktop). The test now uses Npgsql's default pool,
  as production does; the 500 ms limit is unchanged. Measured with the pool: p95 105-238 ms, including with 960,000
  history rows added (one-off measurement, not part of the test). One local machine, sequential requests.

### 5. Chat (V2 path)

- [x] 5.1 `OptionAnalyticsOptions.ScreenEnabled` (default false), `appsettings.json`, `docker-compose.yml`
  (`OPTION_ANALYTICS_SCREEN_ENABLED`), `.env.example`, availability.
- [x] 5.2 `OptionScreenIntentRules`: filter, threshold and sort wordings with Persian and Latin digits; negative cases
  for the 168, 170 and 171 wordings; advice wording excluded.
- [~] 5.3 Capability registry, gate routing, executor, validated slots; model-proposed filters through
  `HybridCapabilityInterpreter`, checked against the filter catalogue (tests with fakes only). Done: registry, gate
  routing, executor, validated slots. Not done: model-proposed filters (`ScreenModelFiltersEnabled` stays off and
  unused); deferred to `specs/backlog.md`.
- [x] 5.4 Persistence and HTTP mapping of the `Screen` body; history replay.
- [x] 5.5 Text composer (filters, data times, ten rows) and Telegram wiring.
- [x] 5.6 Billing status `OptionScreenAnswered` (1 credit, only with rows).

### 6. Frontend: design first

- [x] 6.1 Review the existing option cards, tokens, `chart.tsx`, popover, tooltip and compact density; record the
  component plan in `frontend-delivery-report.md` before writing components.
- [x] 6.2 Realistic fixtures: 50 rows, long symbols, large values, missing figures, stale book, backfilled history,
  insufficient history, empty result.

### 7. Frontend: build

- [x] 7.1 Types and mapping (`chat.functions.ts`, `assistant-block-mapper.ts`), availability field, Persian wording and
  formatting in `src/frontend/src/lib/chat/option-screen.ts`.
- [x] 7.2 Shared pieces only where two cards use them: term-help popover, data-time line, flag list (moved from
  `option-analytics-card.tsx` without changing what it renders).
- [x] 7.3 `OptionScreenCard`: header with counts and data times, filter chips, sortable two-line table with row
  expansion, phone cards, show more, empty, stale and partial states; wired in `option-analytics-card.tsx` and
  `message-list.tsx`.
- [x] 7.4 IV history section of the volatility card: rank range bar, percentile bar, window, count, basis, backfill and
  insufficient-history states; payload versions 1–3 render as today.

### 8. Frontend: quality

- [x] 8.1 `scripts/option-screen-card.browser.mjs` (and the volatility fixtures): ten widths × light and dark, `/m`
  compact at phone widths; asserts no sideways scroll, contrast, 44px targets, keyboard sorting and expansion, axe-core.
- [x] 8.2 Save screenshots in `evidence/browser/`, review each critically (hierarchy, alignment, bidi, density, both
  themes), list the findings, fix them and capture again. At least one such round.
- [x] 8.3 Rerun the 170 and 171 browser checks (no regression).
- [~] 8.4 `frontend-delivery-report.md` with every item of UX section 11, including what was not verified (real devices,
  live app). Report written; real devices, the live app and a screen reader are still to check.

### 9. Documentation

- [x] 9.1 `docs/option-contract-analytics.md` (snapshot, backfill, IV history, screener, switches, rollout),
  `docs/domain-glossary.md` (snapshot, IV rank, IV percentile, screen), `docs/tsetmc-webservice-datasource.md`
  (job order).
- [x] 9.2 `specs/README.md` index entry; `specs/backlog.md` entries.
- [ ] 9.3 `CHANGELOG.md` line under `[Unreleased]` only when users can see it.

## Tests

- [x] Unit (Domain): series contract choice, rank and percentile with hand figures, 59 against 60 values, max = min,
  240-day window; each filter, sort, direction, missing-last, tie-breaker; determinism.
- [x] Unit (Application): snapshot and backfill with fakes (failed underlying, rerun, past date, adjustment skip,
  first-rate fallback, no look-ahead); screener universe; no volatility solving.
- [~] Unit (chat): intent rules positive and negative, slot round trip, validation of model proposals, composer,
  banned words, billing. Validation of model proposals not written (5.3 part deferred).
- [~] Integration (PostgreSQL): migration, unique key, upsert rules, retention, APIs, performance; E2E question →
  payload → replay → billing; switch off. Store, retention, screen and IV-window reads, history reader and
  performance in `OptionScreen172PostgreSqlTests.cs`: 6/6 in three runs on 2026-11-30, on a fully migrated database.
  Migration `Down` and the APIs against PostgreSQL not tested. E2E chat test not written.
- [x] Architecture: new Domain types have no dependencies; screener and snapshot reference no AI packages.
  Existing layer rules, 33/33 pass.
- [x] Frontend (Vitest): cards, every state, sorting, show more, expansion, versions 1–3 payloads.
- [x] No live provider call and no live model call in any test.

## Definition Of Done

- [~] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside
  `specs/test-baseline.md`. Unit: 28 failures of 5,108, all baseline or BUG-050; architecture 33/33; integration:
  the 22 non-live PostgreSQL classes ran on 2026-11-30, 107 of 113 pass; the 6 failures also fail on `d1b1c1a0`, the
  commit before this feature. The other integration tests were not run.
- [x] `dotnet ef migrations has-pending-model-changes --context FinancialIngestionDbContext` reports none.
- [~] In `src/frontend`: `npm run lint`, `npm run test` and `npm run build` green, and `npm run typecheck` adds no type
  error beyond `specs/test-baseline.md`. Build green; typecheck 37 errors, same as the baseline; lint clean in changed
  files; Vitest 858 passed, 3 failed tests plus 3 failed suites, all known (BUG-024, BUG-040, BUG-051), none in a
  changed file.
- [ ] Acceptance criteria in `user-story.md` all checked (AC-13 by the owner on production).
- [x] Reference docs updated.
- [x] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`; defects found → `specs/bugs.md`. No new question or defect; deferred work in the backlog.

## Implementation Order

1 → 2 → 3 → 4 → 5 → 6 → 7 → 8 → 9; each group with its tests before the next. Task 6.2's fixtures follow the payload of
3.1 and 4.1.

## Risks

- **Partial history (OQ-220).** Older days use only contracts that survived to the first sync; rank and percentile may
  lean on longer-dated contracts. The dry run measures it before anything is written.
- **No switch for IV history.** It appears in the live volatility answer as soon as 60 values exist, so running the
  backfill is what makes it visible.
- **Snapshot inputs.** A partial daily sync (as BUG-058 was) gives partial rows; rerunning the latest date repairs them.
- **Table density** in an 800px column; mitigated by two-line cells and row expansion, judged on screenshots.
- **Intent overlap** with «اختیار خرید اخابر» (168): screen rules need a filter or sort word; negative tests.
- **Screening read as signals:** neutral wording, no colour verdicts, disclaimer, wording tests.

## Rollout (owner, after release)

1. Deploy (a migration runs; no database backup is taken). Switches stay off.
2. Turn on `TSETMC_OPTION_ANALYTICS_SNAPSHOT_ENABLED`; check one end-of-day run.
3. Backfill dry run, review, then the real backfill.
4. Turn on `OPTION_ANALYTICS_SCREEN_ENABLED`; AC-13; CHANGELOG line and release.
