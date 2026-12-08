# User Story: Never store a partly published major-shareholders list (BUG-126)

## Feature Folder

`181-tsetmc-major-shareholders/changes/partial-publication`

## Layers / Area

Layers: backend | database (data repair) | frontend
Area: FinancialData

## Priority

P1

## Complexity

M

## Depends On

181-tsetmc-major-shareholders (dated-daily-read, schedule-retry, latest-session-date)

## References

- `specs/181-tsetmc-major-shareholders/changes/partial-publication/design-proposal.md` (Gate A approved 2026-12-08)
- `specs/181-tsetmc-major-shareholders/changes/dated-daily-read/user-story.md`
- `docs/tsetmc-webservice-datasource.md` → «Major shareholders»
- Code: `ShareholderWorkerCycle`, `ShareholderAttemptSchedule`, `MajorShareholdersSyncUseCase`, `ShareholdingStorageRule`,
  `EfCoreShareholderSyncRunStore`, `AdminShareholdersController`, `src/frontend/src/lib/chat/major-shareholders.ts`,
  `MajorShareholdersTextComposer`

## Story

As a Sapio user reading the major-shareholders change of a share, I want «ورود به فهرست» and «خروج از فهرست» to mean a
real move across 1%, so that a holder who has been in the list for weeks is never shown as a new entry.

## Context

TSETMC writes a session's dated lists row by row over a period. The scheduled run started at the first sighting of the
new date (2026-12-06, 21:30 Tehran) and stored what had been written so far: شگل without «گروه صنایع بهشهر», خزامیا
without سایپا and نیوان. Follow-ups skip stored shares, so the part lists stayed; the next session showed the missing
holders as «ورود». Evidence and figures: design proposal.

## Scope

1. Settle time: a scheduled run reads a newly published session only after the probe instruments have shown that date
   for at least `TsetmcShareholders:PublicationSettleMinutes` (default 60, 0 = off). The first sighting is kept on the
   attempt record; the existing 30-minute follow-ups carry the wait.
2. Morning re-read: `TsetmcShareholders:VerifySlots` (default Sunday–Thursday 08:00 Tehran) run, once per published
   session, a full re-read of the session the last completed run stored. The storage rule replaces a day's snapshot that
   differs (`ReplaceDay`), removes it when it equals the earlier day (`RemoveDay`), and confirms an equal one. When a
   newer session is out and was never run, the morning slot runs it as a normal run.
3. Empty during a scheduled/verify run: no dated list at all for a share whose stored latest list has holders is
   `Waiting`, not `Empty`. A share without a stored list stays `Empty`.
4. Session repair: admin API `POST api/v1/admin/tsetmc/shareholders/repair-sessions` with `sessions` (dates, oldest first)
   and `dryRun`. For each session in order and each share: read the dated list of the session's published date and apply
   the storage rule for that session's day. Dry-run writes nothing and reports, per session, counts of Insert, ReplaceDay,
   RemoveDay, Unchanged, Waiting and Failed, plus the named check shares' before/after holders. The run is recorded like a
   manual run (trigger `Repair`) and can be followed in «اجراهای اخیر».
5. Percent: in the change line of the card, the poster and the text answer, when the two percents of a holder are equal at
   two decimals but the share count changed, both are shown with three decimals (٪۲٫۲۶۱ ← ٪۲٫۲۶۳).

## Out Of Scope

- Detecting a part list by comparing it with the earlier list (rejected in the design).
- Filling a missed day between two stored lists (known backfill gap).
- Changing the evening slot times.

## Acceptance Criteria

1. Given the probe shows a new date first at 21:30 Tehran, no all-symbols run of that session starts before 22:30; the
   attempts in between are recorded as `Settling` with the published date.
2. Given a session stored with شگل's 2 rows and, at the morning re-read, 3 rows of the same session, the day's snapshot is
   replaced by the 3-row list; the next session's change shows no «ورود» for «گروه صنایع بهشهر» (regression test with
   the real rows).
3. Given a morning re-read whose list equals the stored one, the snapshot is unchanged and its session confirmed.
4. A morning slot whose session was already re-read does not read again (one verify per published date).
5. In a scheduled run, a share with stored holders and no dated list is counted Waiting and read again by the follow-up;
   a share without stored holders is counted Empty.
6. Repair dry-run returns the counts and the شگل/خزامیا before/after rows without writing; the real run with sessions
   2026-12-05, 2026-12-06, 2026-12-07 leaves شگل and خزامیا with no «ورود» on the latest day (checked on production
   after the owner's go-ahead on the dry-run).
7. شگل's «شخص حقیقی» change reads ٪۲٫۲۶۱ ← ٪۲٫۲۶۳ on the card, the poster and in text; unequal two-decimal percents still
   show two decimals.
8. `docs/tsetmc-webservice-datasource.md` describes the row-by-row publication, the settle time and the morning re-read.

## Assumptions

- Owner (Gate A, 2026-12-08) accepted the proposed values: 60-minute settle, 08:00 Tehran re-read, item 5 in this change.
- TSETMC finishes writing a session's lists well before 08:00 the next morning (12-06 and 12-07 lists were complete
  when read on 2026-12-08 01:50 UTC).
- Sessions affected on production: 2026-12-05 (first dated run), 2026-12-06, 2026-12-07; the repair covers all three.
