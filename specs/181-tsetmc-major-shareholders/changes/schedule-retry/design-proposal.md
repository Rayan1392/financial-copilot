# Design proposal: retry the scheduled major-shareholders fetch every 30 minutes until midnight

Status: Gate A: Approved by Kamran on 2026-12-05 (Gate A and Gate B together, decision card in the project thread)
Feature folder: `specs/181-tsetmc-major-shareholders/changes/schedule-retry/`
Layers / Area: backend · FinancialData
Requested by: Kamran, 2026-12-05 19:08 Tehran

## Problem (observed 2026-12-05)

- Slot Saturday 1405/09/14 19:00 ran and recorded «دادهٔ تازه‌ای نبود»: TSETMC still answered only lists dated 2026-12-05 (the
  list after Wednesday's session). The list after Saturday's session (dated 2026-12-06) was not yet published.
  Checked by hand at 19:10: `cdn.tsetmc.com/api/Shareholder/778253364357513/20261205` → only `dEven: 20261205`.
- The next attempt is Sunday 19:00. By then TSETMC publishes Sunday's list, so Saturday's list is never stored by the daily
  run. The history backfill does not fill it either: it only reads days **before** each symbol's oldest stored list, not gaps.

## Owner's rule

After a scheduled moment finds no new data, try again every 30 minutes until 24:00 Tehran the same day. Stop at the first
attempt that fetches the new list; the next attempt is the next scheduled moment (here Sunday 1405/09/15 19:00).

## Design

1. **Domain — `ShareholderAttemptSchedule`** (one owner of the timetable): each configured slot gets follow-up moments
   `slot + k × RetryInterval` while they are before the end of the slot's Tehran day (24:00).
   - Sat–Tue 19:00 → 19:30, 20:00, … 23:30 (9 retries).
   - Wed 22:00 → 22:30, 23:00, 23:30; then the existing Thursday 00:00 slot continues as before.
   - Thu 20:00 / Fri 20:00 → 20:30 … 23:30. Thu 00:00 / 08:00 → follow-ups until 24:00 (00:30 … only while the
     slot's chain has no success; in practice the Wednesday rule already makes these cheap).
   - `DueSlot` returns the latest base or follow-up moment; `NextSlot` (admin page «نوبت بعدی») shows the next follow-up
     while one is pending.
2. **Stop on success — `ShareholderWorkerCycle.RunDueSlotAsync`**: a follow-up moment is skipped (no TSETMC request, no row)
   when a scheduled all-symbols run started from the same base slot is **Completed** or still **Running**. A run that
   ended Failed/Abandoned does not stop the follow-ups, so a later moment tries again.
   The existing «newer than last completed publication» check stays the single test for new data.
3. **Records**: every follow-up that does check TSETMC adds a row like today («دادهٔ تازه‌ای نبود» / check failed / run), with
   the follow-up moment as its slot, so the admin page shows each attempt. Cost per empty attempt: one dated read per probe
   instrument (as today) — at most 9 extra small requests per evening.
4. **Configuration** (validated at startup, safe defaults): `TsetmcShareholders:ScheduleRetryMinutes` = 30 (0 = off, keeps
   today's behaviour; 5–180). Admin status lists the retry rule under «نوبت‌های دریافت».
   Implementation note: the end of the follow-ups is the owner's fixed rule (24:00 Tehran of the slot's day), not a setting;
   the proposed `ScheduleRetryUntilTehran` was left out to keep one owner for that rule.
5. **Logs**: follow-up attempts log the base slot and the follow-up number (e.g. «19:00 + 3»).

## Out of scope (→ backlog)

- Filling a day that is still missing after all follow-ups (gap backfill for a single date).
- Feature 181's trading-board variant lists.

## Risks

- More rows in «اجراهای اخیر» on late evenings (up to 9). Acceptable: each shows a real attempt.
- TSETMC throttling: unchanged pacing; follow-ups are 30 min apart.

## Plan (Gate B)

1. Spec files in `specs/181-tsetmc-major-shareholders/changes/schedule-retry/` (user-story, tasks).
2. Domain: follow-up moments in `ShareholderAttemptSchedule` + unit tests (Sat 19:00 chain, Wed 22:00 → Thu 00:00 hand-off,
   midnight boundary, retry off).
3. Application: base-slot success check in `ShareholderWorkerCycle` (+ store query by base slot) + tests: no new data → retry;
   success at 20:30 → 21:00…23:30 skipped; failed run → retry continues.
4. Settings + validation + appsettings; admin status shows the retry rule (frontend label only).
5. Build, tests, architecture tests; PR to develop; CHANGELOG [Unreleased] with Persian note; release with the owner's
   standing permission.

## Tonight (2026-12-05)

Independent of this change: Claude checks TSETMC from the owner's Chrome every 30 minutes until 24:00 and reports when the
2026-12-06 list appears, so a manual «دریافت برای همه نمادها» run can store Saturday's lists.
