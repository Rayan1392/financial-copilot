# Tasks: Stop major-shareholders follow-ups that find nothing (BUG-138)

Status: Gate A: Approved by Kamran on 2026-12-09 (card «توقف بی‌پیشرفت + بدون خالی‌ها») — Gate B: Approved by Kamran on 2026-12-09 (card «تأیید Gate B»)

## Feature Folder

`181-tsetmc-major-shareholders/changes/idle-follow-ups`

## Implementation Tasks

- [x] `ShareholderWorkerCycle.RunDueSlotAsync`: `onlyWaiting` also requires that the last run is not an idle follow-up
      (`lastSlot > attempt.Slot && Changed + Unchanged == 0`); otherwise record NoNewData (existing path).
- [x] `IShareholderSnapshotStore.ListListedAsync` (distinct instrument codes with any stored list) + EF Core implementation.
- [x] `MajorShareholdersSyncUseCase.RunAllAsync` (onlyWaiting): read shares that are listed and not held.
- [x] Unit tests for AC 1–4 (cycle tests with the in-memory stores); PostgreSQL test for `ListListedAsync`.
- [x] `specs/bugs.md` BUG-138 row; `docs/tsetmc-webservice-datasource.md` follow-up paragraph; CHANGELOG [Unreleased] Fixed line.
- [x] Build, shareholders tests green (unit 159, integration 27); PR into develop.

## Definition of Done

Build green, tests green outside `specs/test-baseline.md`, AC 1–5 met, docs updated.
