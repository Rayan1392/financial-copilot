# Tasks: No pointless major-shareholders checks once the last session is stored (BUG-144)

Status: Gate A: Approved by Kamran on 2026-12-10 (card «تأیید، فقط قاعدهٔ اصلی») — Gate B: pending

## Feature Folder

`181-tsetmc-major-shareholders/changes/no-trading-day-retries`

## Implementation Tasks

- [ ] Domain `TehranTradingSession.LatestClosedAt(DateTimeOffset)`: latest Saturday–Wednesday date whose 12:30 Tehran close is at or before the moment; unit tests.
- [ ] `ShareholderSyncSettings.PendingAttemptAsync`: return null when the stored publication's `AfterSession` ≥ latest closed session and (not a verify slot or `HasCompletedVerifyRunAsync`).
- [ ] `ShareholderSyncSettings.NextAttemptAsync`: walk forward past such moments (bounded to 8 days) to the first real one.
- [ ] Unit tests for AC 1–5 with the in-memory run store.
- [ ] `specs/bugs.md` BUG-144 row; `docs/tsetmc-webservice-datasource.md` schedule paragraph; CHANGELOG [Unreleased] Fixed line.
- [ ] Build, shareholders tests green; PR into develop.

## Definition of Done

Build green, tests green outside `specs/test-baseline.md`, AC 1–6 met, docs updated.
