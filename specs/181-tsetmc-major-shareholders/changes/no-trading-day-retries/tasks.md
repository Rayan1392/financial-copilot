# Tasks: No pointless major-shareholders checks once the last session is stored (BUG-144)

Status: Gate A: Approved by Kamran on 2026-12-10 (card «تأیید، فقط قاعدهٔ اصلی») — Gate B: Approved by Kamran on 2026-12-10 (card «تأیید Gate B»)

## Feature Folder

`181-tsetmc-major-shareholders/changes/no-trading-day-retries`

## Implementation Tasks

- [x] Domain `TehranTradingSession.LatestClosedAt(DateTimeOffset)`: latest Saturday–Wednesday date whose 12:30 Tehran close is at or before the moment; unit tests.
- [x] `ShareholderSyncSettings.PendingAttemptAsync`: return null when the stored publication's `AfterSession` ≥ latest closed session and (not a verify slot or `HasCompletedVerifyRunAsync`).
- [x] `ShareholderSyncSettings.NextAttemptAsync`: walk forward past such moments (bounded to 8 days) to the first real one.
- [x] Unit tests for AC 1–5 with the in-memory run store.
- [x] Found while testing: a follow-up that may still re-read Waiting shares (dated-daily-read chain) is not skipped; the rule
      is shared with the worker cycle as `ShareholderFollowUpRule`. `DueAttempt` gives a moment shared by a slot and another
      slot's follow-up (Thursday 08:00) to the slot itself, so the Thursday verify is seen as one. Tests that expected a
      `NoNewData` row after an idle chain with the session stored now expect no row (`Idle`).
- [x] `specs/bugs.md` BUG-144 row; `docs/tsetmc-webservice-datasource.md` schedule paragraph; CHANGELOG [Unreleased] Fixed line.
- [x] Build, shareholders tests green (177), architecture 61; PR 122 into develop.

## Definition of Done

Build green, tests green outside `specs/test-baseline.md`, AC 1–6 met, docs updated.
