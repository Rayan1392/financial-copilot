# Tasks: Final read of the session

Status: Gate A: Approved by the owner on 2026-12-01 («با همه پیشنهادات موافقم») — Gate B: Approved by the owner on 2026-12-01 («Gate B طرح ۱ تأیید»)

## Feature Folder

`167-option-chain-data-and-exercise-ranking/changes/final-session-read`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] No open question blocks this spec (OQ-271 to OQ-273 answered).
- [x] Other sessions' files are in the tree: stage own hunks only, build and test in a clean worktree.

## Implementation Tasks

- [x] 1. Failing worker tests for AC-01 to AC-03 and AC-05 with a fake clock that can be moved between ticks.
- [x] 2. `TsetmcPollingOptions`: `FinalReadEnabled`, `FinalReadTehran`, validation; Worker `appsettings.json`.
- [x] 3. `FinalSessionRead` (new, internal to the Worker): pure state per dataset — due, attempt, done, missed. The worker asks it and reports back.
- [x] 4. Worker: the final read between the session block and the end-of-day block; `RunDatasetAsync` reports success.
- [x] 5. `IOptionMarketSyncService.SynchronizeFinalOrderBookAsync` with the guard; the session method shares the code.
- [x] 6. `docs/option-practice.md` (closing book), data source docs of TSETMC, `specs/README.md`, BUG-079, `CHANGELOG.md` `Fixed`.

## Tests

- [x] Unit: `FinalSessionRead` (times, attempts, day change), worker (practice not called, failure isolation, warning), options validation.
- [x] PostgreSQL: guard (empty half, exactly half, no stored levels), watermark untouched, quote precedence (AC-06).
- [x] All existing worker, 167, 168, 172 and 174 tests unchanged.
- [x] No live provider or model call.

## Definition Of Done

- [~] `dotnet test src/backend/FinancialCopilot.sln --configuration Release`, PostgreSQL tests with Docker on: no failure is new
  compared with the earlier run of the same day. `specs/test-baseline.md` has no integration list, so the literal check
  against it cannot pass (see Result).
- [x] No migration; no frontend change.
- [~] Acceptance criteria checked (AC-01 to AC-06); AC-07 by the owner is open.
- [x] Docs and CHANGELOG updated; questions, deferred work and defects recorded.

## Expected Files

New: `FinalSessionRead.cs` and its tests. Changed: `TsetmcPollingWorker.cs` with its options, Worker `appsettings.json`, `OptionMarketSyncContracts.cs`,
`TsetmcOptionFeedSyncService.cs` and its null implementation if there is one.

## Risks

- **Practice outcomes move** (design section 5). Released before the ten-day check ends (OQ-273); the check counts from the release.
- **A provider that clears its book** is held off by the guard; then the day keeps its last session read, as today.
- **Rollback:** `TSETMC_FINAL_READ_ENABLED=false` in the server `.env`, or the previous image.

## Rollout (owner)

With the next version after the owner's word. No server `.env` change is needed: the final read is on by default, and
`TSETMC_FINAL_READ_ENABLED=false` stops it. AC-07 on the first three trading days.

## Result (2026-12-01)

Implemented, not released. Checked in a clean worktree (`HEAD` `a6c7a5c7` plus the files of this change).

| Suite | Result |
|---|---|
| Architecture | 41 of 41 |
| Unit | 5,483 total, 30 failed: 28 in the list of the same day's earlier run, 2 re-run alone and green |
| Integration (PostgreSQL, Docker on) | 1,463 total, 1,054 passed, 250 failed, 159 skipped; no failing test outside the earlier run |
| New | `FinalSessionRead167Tests`, `FinalSessionRead167PostgreSqlTests` (5 of 5) |

The two unit tests re-run alone: `OptionPractice174WorkerTests.EndOfDay_FollowsASnapshotWhenSwitchedOn` (also failed
under load before this change) and `TelegramMonthlyReportRecognizer133Tests.Corrected_channel_caption_...` (a regex
timeout under load, in code this change does not touch). No live provider or model call.

Differences from the plan:

- An answer without rows for trades or indices after the close counts as a failed attempt.
- The loop body of the worker is now `RunTickAsync`, so that the tests can move the clock between ticks.
- `docker-compose.yml` and `.env.example` pass `TSETMC_FINAL_READ_ENABLED` to the worker. Without it the planned rollback
  from the server `.env` would not have reached the container.
- The fake sync of `OptionPractice174WorkerTests` got the new interface method; its tests are unchanged.
- Task 1: the worker tests were written after the code, so they were not seen failing first.
