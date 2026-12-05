# Tasks: Read the dated major-shareholders list and store it under its trading session

Status: Gate B: Approved by Kamran on 2026-12-05 (Gate A and Gate B together, decision card in the project thread)

## Feature Folder

`181-tsetmc-major-shareholders/changes/dated-daily-read`

## Before Starting

- [x] Gate A and Gate B approved by the owner (see `Status:`).
- [x] Feature 181 and its changes schedule-retry and latest-session-date are released.

## Implementation Tasks

- [x] 1. Domain: `ShareholderReadOutcome.Waiting`.
- [x] 2. Application: `RunAllAsync` reads the dated list for a run with a publication, stores under `AfterSession`, counts
      Waiting; `onlyWaiting` filters by `IShareholdingSnapshotStore.ListHeldThroughAsync`; `ShareholderWorkerCycle` runs
      waiting-only follow-ups from `GetLastCompletedAllSymbolsRunAsync`; `HasCompletedScheduledRunSinceAsync` needs Waiting 0.
- [x] 3. Infrastructure: `Waiting` column (migration `Change181DatedDailyRead`), store methods.
- [x] 4. API, worker log and admin page: `waiting` / «منتظر انتشار».
- [x] 5. Tests: unit (AC-01…AC-04, halted share), frontend `runCounts`, integration fakes.
- [x] 6. Docs: `docs/tsetmc-webservice-datasource.md`; CHANGELOG.

## Definition of Done

- [x] Build green; tests green outside `specs/test-baseline.md`.
- [x] Acceptance criteria met.
- [ ] After deploy: one manual «دریافت برای همه نمادها» before Sunday 19:00 repairs 1405/09/14 (owner).
