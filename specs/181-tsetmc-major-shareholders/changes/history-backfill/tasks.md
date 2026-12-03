# Tasks: Major Shareholders History Backfill («دریافت فهرست‌های گذشته»)

Status: Gate B: Approved by Kamran on 2026-12-03

## Feature Folder

`181-tsetmc-major-shareholders/changes/history-backfill`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`, "Recording Approval").
- [ ] Feature 181 is done: its `tasks.md` definition of done is ticked and its code is on `develop` (on 2026-12-03 it is uncommitted in another session's working tree).
- [ ] Read `user-story.md`, `design-proposal.md` and the code listed under References; report any name that differs from the story before task 1.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-344 – OQ-347 answered at Gate A).
- [ ] Work on branch `feature/181-shareholder-history-backfill` from `develop`; generate the migration on top of the latest `FinancialIngestionDbContext` migration (`Feature181MajorShareholders` or later).

## Implementation Tasks

Order: 1 → 2 → 3 give a backfill of one instrument in tests (checkpoint A); 4 → 5 make it a run; 6 → 7 put it in the admin page.

### 1. Fixtures and domain (`FinancialCopilot.Domain/Financial/Shareholders/`)

- [ ] 1.1 Fixtures in `tests/FinancialCopilot.UnitTests/Fixtures/Feature181/`: dated answers of فولاد for a consecutive pair (20261128), a weekend (20261203), the newest list (20261205) and an empty answer, read once by hand from the public service and saved; no test reads the network.
- [ ] 1.2 `ShareholderHistoryWalk`: `NextRequest`, `Accept(answer)`, the lists in date order, the outcomes (`Complete`, `Empty`, `BudgetUsed`) — requirement 3.
- [ ] 1.3 `ShareholdingHistoryRule.Reduce(lists, until, oldestStored)` → the snapshots to insert (`ObservedOn`, `ProviderDate`, `ShareholderList`), the refused count, and whether the oldest stored snapshot is removed — requirements 4 – 7.

### 2. Application (`FinancialCopilot.Application/FinancialData/Shareholders/`)

- [ ] 2.1 `IMajorShareholdersSource.GetDatedListsAsync` and `ShareholderDatedListsResult` (requirement 2).
- [ ] 2.2 `IShareholdingSnapshotStore.GetOldestAsync(instrumentCode)` and `ApplyHistoryAsync(instrument, snapshots, removeOldestStored, runId)` (requirement 8).
- [ ] 2.3 `ShareholderSyncScope.Backfill`; `ShareholderSyncRun` gains `BackfillFrom`, `LastInstrumentCode`, `Attempts`, `SnapshotsStored`; `IShareholderSyncRunStore`: `QueueBackfillAsync`, `GetActiveBackfillAsync`, `GetLatestBackfillAsync`, `ClaimQueuedBackfillAsync`, `SaveBackfillProgressAsync` (false when the run is no longer running), `RequeueBackfillAsync`, `StopBackfillAsync`, `ResumeBackfillAsync`; `ClaimQueuedAsync` limited to all-symbols runs (requirement 17).
- [ ] 2.4 Use case `BackfillMajorShareholders`: one instrument (period, walk with the pause and lease renewal, reduce, write, outcome) and the run loop (order, cursor, yield check, consecutive failures, stop, cancellation → requeue) — requirements 1, 8, 10 – 16.
- [ ] 2.5 `ShareholderWorkerCycle.RunBackfillAsync` after the two existing steps; `RecoverAsync` keeps calling `AbandonExpiredAsync` (requirements 12, 13).
- [ ] 2.6 `ShareholdersQueries`: start, stop, resume and the backfill part of the status view (requirements 9, 15); `ShareholderSyncSettings.BackfillMaxDays`.
- [ ] **Checkpoint A:** the unit tests of AC-01 – AC-05 pass with the fake source and in-memory stores.

### 3. Infrastructure

- [ ] 3.1 `TsetmcShareholderCdnClient.GetDatedListsAsync` on the existing dated call and parser; `GetListDatesAsync` built on it.
- [ ] 3.2 Rows and configurations: `ProviderDate`; the four run columns; the second partial unique index (a named index next to `ActiveAllSymbolsIndex` on the same column); migration `Feature181ShareholderBackfill`; `has-pending-model-changes` clean.
- [ ] 3.3 `EfCoreShareholderStores`: `GetOldestAsync`, `ApplyHistoryAsync` (one transaction; a unique-key conflict → `ShareholdingWriteConflictException`).
- [ ] 3.4 `EfCoreShareholderSyncRunStore`: the backfill methods; `AbandonExpiredAsync` re-queues a backfill with `Attempts` + 1 and abandons it at 10; the claim filter of task 2.3.
- [ ] 3.5 `TsetmcShareholdersOptions.BackfillMaxDays` (default 400, `HasValidLimits`), `ToSettings`, `appsettings.json` of API and Worker; DI of the new use case.

### 4. Worker

- [ ] 4.1 `MajorShareholdersSyncWorker`: the third step of the cycle, its report line, requeue on shutdown.

### 5. API

- [ ] 5.1 `AdminShareholdersController`: `POST backfill`, `POST backfill/{runId}/stop`, `POST backfill/{runId}/resume`; `/status` fields; contracts in `AdminShareholdersContracts.cs`; audit log lines.

### 6. Frontend (`src/frontend/src`)

- [ ] 6.1 `shareholders-admin-client.ts`: the three calls and the status fields.
- [ ] 6.2 `major-shareholders-format.ts`: the estimate (requests and hours from depth, shares and pause) as a pure function; labels of the backfill statuses in `data-ops-labels.ts` if run labels live there.
- [ ] 6.3 `major-shareholders-page.tsx`: the block «دریافت فهرست‌های گذشته» and the single-symbol action (UI section of the story).

### 7. Records

- [ ] 7.1 `docs/tsetmc-webservice-datasource.md`: the dated service as a source of lists, the walk, the dating rule and its limit of 400 days, the run rules, `BackfillMaxDays`.
- [ ] 7.2 `docs/domain-glossary.md` (history backfill, provider date); `docs/sql-queries`: the two checks of AC-12 and AC-13 (equal neighbouring snapshots; the backfilled chain of one symbol); `specs/README.md` entry of Feature 181; `specs/backlog.md` (older history, automatic backfill of new listings).
- [ ] 7.3 `specs/182-major-shareholders-answers/user-story.md` requirement 10 already carries the `ProviderDate` case (written at this change's Gate A); check it against the built column name.
- [ ] 7.4 `CHANGELOG.md` `[Unreleased]` line for admins (Persian).

## Tests

- [ ] Unit, domain (1.2, 1.3) — AC-01, AC-02, AC-03.
- [ ] Unit, use case and cycle with fakes and `FakeTimeProvider` (2.4, 2.5) — AC-04, AC-05, AC-11.
- [ ] Unit, adapter with a fake `HttpMessageHandler` (3.1) — AC-09.
- [ ] PostgreSQL integration (3.2 – 3.4) — AC-06, AC-07.
- [ ] HTTP integration (5.1) — AC-08.
- [ ] Architecture tests: Domain and Application free of EF, `HttpClient` and API types.
- [ ] Frontend (Vitest): estimate function; block states (idle, confirm, queued, running, paused, aborted with «ادامه», completed, switch off); single-symbol action — AC-10.
- [ ] The existing Feature 181 tests stay green without change, except where a store interface gained a method.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md` (failures that also fail on the branch base are listed in verification notes).
- [ ] `dotnet ef migrations has-pending-model-changes --context FinancialIngestionDbContext` reports no pending model changes.
- [ ] In `src/frontend`: `npm run lint`, `npm run test` and `npm run build` green, and `npm run typecheck` adds no type error beyond `specs/test-baseline.md`.
- [ ] Acceptance criteria AC-01 – AC-11 checked; AC-12 and AC-13 by the owner after release.
- [ ] Reference docs updated (7.1 – 7.3), `CHANGELOG.md` line (7.4).
- [ ] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`; defects → `specs/bugs.md`.

## Risks And Blockers

- **Blocked on Feature 181 on `develop`.**
- **Shared files with Feature 181's session** (`ShareholderContracts.cs`, `EfCoreShareholderSyncRunStore.cs`, `MajorShareholderRows.cs`, the page): start only after that work is committed.
- **Two unique partial indexes on `Scope`:** EF needs a name for each; verified by the migration test (AC-07).
- **The provider's tolerance for a long run** is unknown; the first all-symbols backfill is the owner's AC-13, started in the evening and watched.

## Release Notes For The Owner (after merge)

- Migration `Feature181ShareholderBackfill` runs with the API start-up migration path (new nullable or defaulted columns and one index; no data change).
- No new switch; needs `TsetmcShareholders__Enabled=true`.
- First: «دریافت گذشتهٔ این نماد» for فولاد with 45 days and the check of AC-12; then «دریافت فهرست‌های گذشته» for all symbols in the evening (AC-13).
- Then Feature 182 can be switched on with history in place.
