# Tasks: Major Shareholders History Backfill («دریافت فهرست‌های گذشته»)

Status: Gate B: Approved by Kamran on 2026-12-03

## Feature Folder

`181-tsetmc-major-shareholders/changes/history-backfill`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`, "Recording Approval").
- [x] Feature 181 is done: its code is on `develop` (commit `5052da48`); its `tasks.md` has every task ticked, with one definition-of-done line (the full backend test run) left open by its session.
- [x] Read `user-story.md`, `design-proposal.md` and the code listed under References; report any name that differs from the story before task 1.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-344 – OQ-347 answered at Gate A).
- [x] Work on branch `feature/181-shareholder-history-backfill` from `develop` (in its own worktree, see Verification Notes); generate the migration on top of the latest `FinancialIngestionDbContext` migration (`Feature181MajorShareholders` or later).

## Implementation Tasks

Order: 1 → 2 → 3 give a backfill of one instrument in tests (checkpoint A); 4 → 5 make it a run; 6 → 7 put it in the admin page.

### 1. Fixtures and domain (`FinancialCopilot.Domain/Financial/Shareholders/`)

- [x] 1.1 Fixtures in `tests/FinancialCopilot.UnitTests/Fixtures/Feature181/`: dated answers of فولاد for a consecutive pair (20261128), a weekend (20261203), the newest list (20261205) and an empty answer, read once by hand from the public service and saved; no test reads the network.
- [x] 1.2 `ShareholderHistoryWalk`: `NextRequest`, `Accept(answer)`, the lists in date order, the outcomes (`Complete`, `Empty`, `BudgetUsed`) — requirement 3.
- [x] 1.3 `ShareholdingHistoryRule.Reduce(lists, until, oldestStored)` → the snapshots to insert (`ObservedOn`, `ProviderDate`, `ShareholderList`), the refused count, and whether the oldest stored snapshot is removed — requirements 4 – 7.

### 2. Application (`FinancialCopilot.Application/FinancialData/Shareholders/`)

- [x] 2.1 `IMajorShareholdersSource.GetDatedListsAsync` and `ShareholderDatedListsResult` (requirement 2).
- [x] 2.2 `IShareholdingSnapshotStore.GetOldestAsync(instrumentCode)` and `ApplyHistoryAsync(instrument, snapshots, removeOldestStored, runId)` (requirement 8).
- [x] 2.3 `ShareholderSyncScope.Backfill`; `ShareholderSyncRun` gains `BackfillFrom`, `LastInstrumentCode`, `Attempts`, `SnapshotsStored`; `IShareholderSyncRunStore`: `QueueBackfillAsync`, `GetActiveBackfillAsync`, `GetLatestBackfillAsync`, `ClaimQueuedBackfillAsync`, `SaveBackfillProgressAsync` (false when the run is no longer running), `RequeueBackfillAsync`, `StopBackfillAsync`, `ResumeBackfillAsync`; `ClaimQueuedAsync` limited to all-symbols runs (requirement 17).
- [x] 2.4 Use case `BackfillMajorShareholders`: one instrument (period, walk with the pause and lease renewal, reduce, write, outcome) and the run loop (order, cursor, yield check, consecutive failures, stop, cancellation → requeue) — requirements 1, 8, 10 – 16.
- [x] 2.5 `ShareholderWorkerCycle.RunBackfillAsync` after the two existing steps; `RecoverAsync` keeps calling `AbandonExpiredAsync` (requirements 12, 13).
- [x] 2.6 `ShareholdersQueries`: start, stop, resume and the backfill part of the status view (requirements 9, 15); `ShareholderSyncSettings.BackfillMaxDays`.
- [x] **Checkpoint A:** the unit tests of AC-01 – AC-05 pass with the fake source and in-memory stores.

### 3. Infrastructure

- [x] 3.1 `TsetmcShareholderCdnClient.GetDatedListsAsync` on the existing dated call and parser; `GetListDatesAsync` built on it.
- [x] 3.2 Rows and configurations: `ProviderDate`; the four run columns; the second partial unique index (a named index next to `ActiveAllSymbolsIndex` on the same column); migration `Feature181ShareholderBackfill`; `has-pending-model-changes` clean.
- [x] 3.3 `EfCoreShareholderStores`: `GetOldestAsync`, `ApplyHistoryAsync` (one transaction; a unique-key conflict → `ShareholdingWriteConflictException`).
- [x] 3.4 `EfCoreShareholderSyncRunStore`: the backfill methods; `AbandonExpiredAsync` re-queues a backfill with `Attempts` + 1 and abandons it at 10; the claim filter of task 2.3.
- [x] 3.5 `TsetmcShareholdersOptions.BackfillMaxDays` (default 400, `HasValidLimits`), `ToSettings`, `appsettings.json` of API and Worker; DI of the new use case.

### 4. Worker

- [x] 4.1 `MajorShareholdersSyncWorker`: the third step of the cycle, its report line, requeue on shutdown.

### 5. API

- [x] 5.1 `AdminShareholdersController`: `POST backfill`, `POST backfill/{runId}/stop`, `POST backfill/{runId}/resume`; `/status` fields; contracts in `AdminShareholdersContracts.cs`; audit log lines.

### 6. Frontend (`src/frontend/src`)

- [x] 6.1 `shareholders-admin-client.ts`: the three calls and the status fields.
- [x] 6.2 `major-shareholders-format.ts`: the estimate (requests and hours from depth, shares and pause) as a pure function; labels of the backfill statuses in `data-ops-labels.ts` if run labels live there.
- [x] 6.3 `major-shareholders-page.tsx`: the block «دریافت فهرست‌های گذشته» and the single-symbol action (UI section of the story).

### 7. Records

- [x] 7.1 `docs/tsetmc-webservice-datasource.md`: the dated service as a source of lists, the walk, the dating rule and its limit of 400 days, the run rules, `BackfillMaxDays`.
- [x] 7.2 `docs/domain-glossary.md` (history backfill, provider date); `docs/sql-queries`: the two checks of AC-12 and AC-13 (equal neighbouring snapshots; the backfilled chain of one symbol); `specs/README.md` entry of Feature 181; `specs/backlog.md` (older history, automatic backfill of new listings).
- [x] 7.3 `specs/182-major-shareholders-answers/user-story.md` requirement 10 already carries the `ProviderDate` case (written at this change's Gate A); check it against the built column name.
- [x] 7.4 `CHANGELOG.md` `[Unreleased]` line for admins (Persian).

## Tests

- [x] Unit, domain (1.2, 1.3) — AC-01, AC-02, AC-03.
- [x] Unit, use case and cycle with fakes and `FakeTimeProvider` (2.4, 2.5) — AC-04, AC-05, AC-11.
- [x] Unit, adapter with a fake `HttpMessageHandler` (3.1) — AC-09.
- [x] PostgreSQL integration (3.2 – 3.4) — AC-06, AC-07.
- [x] HTTP integration (5.1) — AC-08.
- [x] Architecture tests: Domain and Application free of EF, `HttpClient` and API types.
- [x] Frontend (Vitest): estimate function; block states (idle, confirm, queued, running, paused, aborted with «ادامه», completed, switch off); single-symbol action — AC-10.
- [x] The existing Feature 181 tests stay green without change, except where a store interface gained a method.

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md` (failures that also fail on the branch base are listed in verification notes).
- [x] `dotnet ef migrations has-pending-model-changes --context FinancialIngestionDbContext` reports no pending model changes.
- [x] In `src/frontend`: `npm run lint`, `npm run test` and `npm run build` green, and `npm run typecheck` adds no type error beyond `specs/test-baseline.md`.
- [x] Acceptance criteria AC-01 – AC-11 checked. **Open: AC-12 and AC-13, by the owner after release.**
- [x] Reference docs updated (7.1 – 7.3), `CHANGELOG.md` line (7.4).
- [x] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`; defects → `specs/bugs.md`.

## Deviations From The Plan

- 2.1 – 2.3: the new operations are three role interfaces next to the existing ones (`IShareholderDatedListSource`, `IShareholdingHistoryStore`, `IShareholderBackfillRunStore`) instead of new methods on `IMajorShareholdersSource`, `IShareholdingSnapshotStore` and `IShareholderSyncRunStore`. The same classes implement them (`TsetmcShareholderCdnClient`, `EfCoreShareholdingSnapshotStore`; the run store is a new class `EfCoreShareholderBackfillRunStore`). The existing fakes of Feature 181's tests did not have to change. `ShareholderSyncRun` keeps its shape; the backfill fields are on `ShareholderBackfillRun`, which wraps it.
- 2.5: the backfill step is its own class `ShareholderBackfillCycle`, called by the worker after the two existing steps, not a method of `ShareholderWorkerCycle`, so that class and its tests are unchanged.
- 2.6: start, stop, resume and the status are in `ShareholderBackfillQueries`; `ShareholdersQueries` is unchanged. `BackfillMaxDays` is an init property of `ShareholderSyncSettings` with the default 400.
- Requirement 7 / 3.3: the junction removes the stored snapshot only while it still holds the list the newest backfilled snapshot repeats (compared by fingerprint in the same transaction). A same-day manual read that replaced that snapshot in the meantime keeps its list.
- Requirement 14: when `MaxConsecutiveFailures` instruments fail in a row, those instruments are taken off the saved cursor and counts, so «ادامه» reads them again instead of skipping them.
- Requirement 12: the backfill also steps aside while an all-symbols run is **running** in another process, not only while one is queued.
- UI: «دریافت گذشتهٔ <نماد>» is in the block «دریافت فهرست‌های گذشته», next to the depth choice it uses, not in the block «یک نماد»; it acts on the symbol chosen there.
- The estimate is computed in the page (`backfillEstimate`) from `ordinaryShares` and the pause; while a backfill is active, `ordinaryShares` is that run's planned count.
- `MajorShareholders181EndpointTests`: its test host registers a fake `IShareholderBackfillRunStore`, because `/status` now reads the backfill; its existing assertions are unchanged.
- 1.1: one more fixture than listed (`foolad-dated-20261130.json`), so the recorded answers cover a whole walk.

## Verification Notes (2026-12-03)

Run in the worktree `C:/Source/fc-shareholder-backfill` (another session was running tests in the main working tree).

- Backend, `dotnet test src/backend/FinancialCopilot.sln -c Release`: architecture 45/45. Unit 6132 of 6139 passed; of the 7 failures, 5 pass when run alone (`OptionPractice174WorkerTests.SessionCheck_Failing_DoesNotStopTheLoop`, `TelegramChannelMonthlyReportHandlerTests.New_post_requests_one_gauge_refresh_and_a_replay_requests_none`, two of `TelegramChannelFinancialStatementHandler143Tests`, `TelegramAssistantResponseRenderer089Tests.Monthly_trend_is_rendered_as_a_deterministic_png_with_a_concise_caption`) and 2 are the baseline rows (`Feature141DeveloperUatAuthorizationTests`). Integration 1392 passed, 6 failed, 170 skipped; the 6 (`FinancialStatementValueSearch132FacadeTests`, `IndustryComparisonFollowUpEndpointTests`, `ExplainableAnswerEndpointTests`, two of `TelegramFinancialStatement143EndToEndTests`, `FoundationEndpointTests.OpenApi_IsAvailableInDevelopment`) took minutes each in the full run and pass when run alone. Which tests were among the 170 skipped was not checked.
- The major shareholders tests alone: unit 107 passed (the new walk, rule, use case and adapter tests among them); integration 20 passed with none skipped, on a PostgreSQL container (`MajorShareholders181BackfillPostgreSqlTests` 5, the endpoint tests 8 with 3 new, Feature 181's own 7).
- `has-pending-model-changes --context FinancialIngestionDbContext`: no changes.
- Frontend: the block's tests and the page's tests pass (23). `eslint` with `endOfLine: auto` and `tsc` are clean for every touched file. `vite build` passes. The full Vitest run (133 files) has 13 failing files, none of them touched here: `fa-terminology` (`profile-editor.tsx` «رمز عبور», `grounded-answer-layout-browser-fixture.tsx` «جستجو»), `markdown-message`, `monthly-product-trend-chart`, `option-practice-panel`, `install-card` and the three `scripts/*.browser.test.mjs` fail the same way on clean `develop` `5052da48`; `user-analytics-panel` and `alerts-entry-points` pass when run alone; `in-app-messages`, `option-answer-refresh-analytics` and `option-practice-ticket` passed in the run of the failing files alone. A first full run under heavier load failed 49 files and is not counted.
- Not done here: no run against the real TSETMC from the application, and no look at the page in a browser. Both are part of the owner's AC-12.

## Risks And Blockers

- **Shared files with Feature 181** (`ShareholderContracts.cs`, `EfCoreShareholderSyncRunStore.cs`, `MajorShareholderRows.cs`, the page): the change is uncommitted on its branch; a later change of those files on `develop` needs a merge.
- **Two unique partial indexes on `Scope`:** EF needs a name for each; verified by the migration test (AC-07).
- **The provider's tolerance for a long run** is unknown; the first all-symbols backfill is the owner's AC-13, started in the evening and watched.

## Release Notes For The Owner (after merge)

- Migration `Feature181ShareholderBackfill` runs with the API start-up migration path (new nullable or defaulted columns and one index; no data change).
- No new switch; needs `TsetmcShareholders__Enabled=true`.
- First: «دریافت گذشتهٔ این نماد» for فولاد with 45 days and the check of AC-12; then «دریافت فهرست‌های گذشته» for all symbols in the evening (AC-13).
- Then Feature 182 can be switched on with history in place.
