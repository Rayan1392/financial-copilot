# Tasks: Final read of the session

Status: Gate A: Approved by the owner on 2026-12-01 («با همه پیشنهادات موافقم») — plan proposed, Gate B not approved

## Feature Folder

`167-option-chain-data-and-exercise-ranking/changes/final-session-read`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [ ] No open question blocks this spec (OQ-271 to OQ-273 answered).
- [ ] Other sessions' files are in the tree: stage own hunks only, build and test in a clean worktree.

## Implementation Tasks

- [ ] 1. Failing worker tests for AC-01 to AC-03 and AC-05 with a fake clock that can be moved between ticks.
- [ ] 2. `TsetmcPollingOptions`: `FinalReadEnabled`, `FinalReadTehran`, validation; Worker `appsettings.json`.
- [ ] 3. `FinalSessionRead` (new, internal to the Worker): pure state per dataset — due, attempt, done, missed. The worker asks it and reports back.
- [ ] 4. Worker: the final read between the session block and the end-of-day block; `RunDatasetAsync` reports success.
- [ ] 5. `IOptionMarketSyncService.SynchronizeFinalOrderBookAsync` with the guard; the session method shares the code.
- [ ] 6. `docs/option-practice.md` (closing book), data source docs of TSETMC, `specs/README.md`, BUG-079, `CHANGELOG.md` `Fixed`.

## Tests

- [ ] Unit: `FinalSessionRead` (times, attempts, day change), worker (practice not called, failure isolation, warning), options validation.
- [ ] PostgreSQL: guard (empty half, exactly half, no stored levels), watermark untouched, quote precedence (AC-06).
- [ ] All existing worker, 167, 168, 172 and 174 tests unchanged.
- [ ] No live provider or model call.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release`: no failure outside `specs/test-baseline.md`; PostgreSQL tests with Docker on.
- [ ] No migration; no frontend change.
- [ ] Acceptance criteria checked; AC-07 by the owner.
- [ ] Docs and CHANGELOG updated; questions, deferred work and defects recorded.

## Expected Files

New: `FinalSessionRead.cs` and its tests. Changed: `TsetmcPollingWorker.cs` with its options, Worker `appsettings.json`, `OptionMarketSyncContracts.cs`,
`TsetmcOptionFeedSyncService.cs` and its null implementation if there is one.

## Risks

- **Practice outcomes move** (design section 5). Released before the ten-day check ends (OQ-273); the check counts from the release.
- **A provider that clears its book** is held off by the guard; then the day keeps its last session read, as today.
- **Rollback:** `TsetmcPolling__FinalReadEnabled=false`, or the previous image.

## Rollout (owner)

With the next version after the owner's word. No `.env` change is needed. AC-07 on the first three trading days.
