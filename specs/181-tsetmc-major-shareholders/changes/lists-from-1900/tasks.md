# Tasks: No major-shareholders checks for today's session before 19:00 (BUG-148)

Status: Gate A: Approved by Kamran on 2026-12-13 (card «تأیید Gate A و Gate B») — Gate B: Approved by Kamran on 2026-12-13 (same card)

## Feature Folder

`181-tsetmc-major-shareholders/changes/lists-from-1900`

## Implementation Tasks

- [x] Domain `TehranTradingSession.ListsPublishedFrom` (19:00) and `LatestPublishableAt`; unit tests.
- [x] `ShareholderSyncSettings.IsCaughtUpAsync` uses `LatestPublishableAt` instead of `LatestClosedAt`.
- [x] Unit tests for AC 1–3 (`MajorShareholders181ListsFrom1900Tests`); BUG-144 tests (AC 4) still green.
- [x] `specs/bugs.md` BUG-148 row; `docs/tsetmc-webservice-datasource.md` item 8; CHANGELOG [Unreleased] Fixed line.
- [x] Build, shareholder unit tests green (363), architecture tests 64; PR into develop.

## Definition of Done

Build green, tests green outside `specs/test-baseline.md`, AC 1–4 met, docs updated.
