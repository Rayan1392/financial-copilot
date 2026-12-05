# User Story: Retry the scheduled major-shareholders check every 30 minutes until midnight

## Feature Folder

`181-tsetmc-major-shareholders/changes/schedule-retry`

## Layers / Area

Layers: backend | frontend
Area: FinancialData

## Priority

P1

## Complexity

S

## Depends On

181-tsetmc-major-shareholders

## References

- `specs/181-tsetmc-major-shareholders/changes/schedule-retry/design-proposal.md` (approved at Gate A and B on 2026-12-05)
- `docs/tsetmc-webservice-datasource.md` → «Major shareholders», Worker and Configuration
- Code: `ShareholderAttemptSchedule` (Domain), `ShareholderWorkerCycle`, `ShareholderSyncSettings`, `ShareholdersQueries`,
  `MajorShareholdersBackfillUseCase` (Application), `EfCoreShareholderSyncRunStore`, `TsetmcShareholdersOptions`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As the data admin,
I want a scheduled moment that finds no new shareholder list to try again every 30 minutes until 24:00 Tehran,
so that a list TSETMC publishes late in the evening is still stored that day instead of being skipped.

## Context

On Saturday 1405/09/14 19:00 the scheduled moment found no new list (TSETMC published the list after Saturday's session
later). The next moment was Sunday 19:00, which reads Sunday's list; Saturday's would never be stored by the daily run, and the
history backfill only reads days before each symbol's oldest list.

## Scope

- Follow-up moments every `ScheduleRetryMinutes` (default 30) after each slot, until 24:00 Tehran of that slot's day.
- A follow-up is skipped once a scheduled all-symbols run of that slot (or a later moment) completed.
- The admin page's «نوبت بعدی» shows the next pending follow-up; the slot card states the retry rule.

## Out Of Scope

- Filling a day still missing after all follow-ups (gap backfill) — backlog.

## Acceptance Criteria

1. Saturday 19:00 with no new list → tries at 19:30, 20:00 … 23:30, each recorded like a slot («دادهٔ تازه‌ای نبود»).
2. When a follow-up finds the new list, an all-symbols run starts; once it completed, the remaining follow-ups of that day make
   no TSETMC request and add no row, and «نوبت بعدی» shows the next slot (Sunday 19:00).
3. A run that ended Failed, Aborted or Abandoned does not stop the follow-ups.
4. No follow-up after 24:00; a worker restarted after midnight catches up only the slot itself (6-hour window, as before).
5. `ScheduleRetryMinutes` 0 turns follow-ups off; values other than 0 or 5–180 fail start-up.
6. The history backfill steps aside for a pending follow-up exactly as for a slot, and not for a skipped one.

## Assumptions

- "Until 24:00" means the last follow-up starts at 23:30 (before midnight).
