# Change: No pointless major-shareholders checks once the last session is stored (BUG-144)

## Feature Folder   `181-tsetmc-major-shareholders/changes/no-trading-day-retries`
## Layers / Area    backend · FinancialData
## Priority         P2
## Complexity       S
## Depends On       181-tsetmc-major-shareholders (schedule-retry, partial-publication, idle-follow-ups)
## References       `docs/tsetmc-webservice-datasource.md`, `specs/181-tsetmc-major-shareholders/changes/schedule-retry/`, `specs/181-tsetmc-major-shareholders/changes/partial-publication/`, `design-proposal.md` (this folder)

## Story

As the owner, I want the scheduled major-shareholders check to stay quiet on Thursday and Friday once Wednesday's
lists are stored, because the exchange is closed and nothing new can be published.

## Context

Owner report 2026-12-10 (screenshot of «اجراهای اخیر», Thursday 1405/09/19): a scheduled «همهٔ نمادها» row every
30 minutes, each «دادهٔ تازه‌ای نبود», with data already «پس از معاملات ۱۴۰۵/۰۹/۱۸». The Thursday 00:00, 08:00,
20:00 and Friday 20:00 fallback moments each make follow-ups until 24:00, because a moment's follow-ups stop only when
a run of that same moment completed, and Wednesday's run belongs to Wednesday 22:00.

## Scope

1. A scheduled moment (slot or follow-up) is not attempted (no TSETMC request, no run row) when the last completed
   all-symbols run's publication follows the latest closed session at that moment. The latest closed session is the
   latest Saturday to Wednesday whose session ended at 12:30 Tehran at or before the moment.
2. A moment of a verify slot is still attempted until the verify run of the stored publication has completed.
3. The admin «اجرای بعدی» (next attempt) skips such moments too.

## Out of Scope

- Official holidays (no calendar, OQ-217); a Wednesday holiday still makes Thursday check (owner, option A).
- No change to Saturday–Wednesday evening checks, settle time, BUG-138 idle stop, manual runs, backfill, repair.

## Acceptance Criteria

1. Wednesday's session stored, Thursday 00:00 / 08:00 follow-ups / 20:00 and Friday 20:00 moments → nothing pending.
2. Wednesday's session not stored (stored session Tuesday) → the Thursday and Friday moments are pending as today.
3. Thursday 08:00 verify slot with Wednesday stored and no verify run → pending; after a completed verify run → its
   follow-ups are not pending.
4. Saturday 19:00 with Wednesday stored → pending (Saturday's session is expected).
5. Next attempt on Thursday with Wednesday stored and verified → Saturday 19:00.
6. Existing shareholders tests stay green.

## Assumptions

- No stored publication or a publication without `AfterSession` counts as "not stored" (the moment is attempted).
