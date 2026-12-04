# Codal fetch — monthly schedule (stage 3)

Status: Gate A and Gate B approved by Kamran on 2026-12-04 (decision cards «هر روز از ۵ تا ۲۵ ماه» and «تأیید طرح و برنامه»). Change `codal-fetch-schedule` of Feature 179.
Owner's choice on 2026-12-04: run every day from day 5 to day 25 of each Jalali month.

## Design

- The Worker's existing `CodalFundPortfolioFetchWorker` (10 s tick) also asks a new `CodalFetchSchedule` policy whether a scheduled run is due.
- Due when all hold:
  - `CodalFundPortfolio:Enabled` and `CodalFundPortfolio:Schedule:Enabled` are true (schedule default false).
  - Today in Tehran is Jalali day `FirstDay`..`LastDay` (default 5..25).
  - Tehran time is at or after `HourTehran` (default 10:00).
  - No run with requester `schedule` was created today (Tehran date).
  - No run is active. A manual run in progress delays the scheduled run to a later tick of the same day.
- A due run is queued exactly like the button: all funds, `monthsBack = 1`, requester `schedule`. Settled keys and file SHA make the repeated daily runs cheap: one search per Codal symbol (about 1 request per second) and downloads only for new letters.
- A failed run (Codal blocked or down) is not retried on the same day; the next day tries again.
- The unique active-run index still guarantees one run at a time, also across several Worker instances.
- Admin panel: a line under the button says «اجرای خودکار: هر روز از ۵ تا ۲۵ ماه، ساعت ۱۰» (or «خاموش»), and a scheduled run shows «خودکار» as its requester.
- No schema change: the scheduler reads the runs table through a new store query `GetLastRunByRequesterAsync`.

## Out of scope

- Notifying the admin about new or failed rows (could be a later change).
- Changing the window from the admin panel (config only).

## Plan

1. Application: `CodalFetchSchedule` (pure rule, Tehran clock) and `CodalScheduleSettings`; `ICodalFetchStore.GetLastRunByRequesterAsync`.
2. `CodalFetchCycle.QueueScheduledIfDueAsync`, called by the Worker before `RunQueuedAsync`.
3. Options `CodalFundPortfolio:Schedule` {Enabled, FirstDay, LastDay, HourTehran} with validation (1 ≤ FirstDay ≤ LastDay ≤ 29, 0 ≤ HourTehran ≤ 23); appsettings, `.env.example`.
4. API `GET .../schedule` returns the schedule for the panel; panel line and the «خودکار» requester label.
5. Tests: rule tests (before day 5, day 26, before the hour, already ran today, active manual run, disabled), a cycle test that a second tick on the same day queues nothing, a Vitest for the panel line.
6. Specs (`user-story.md`, `tasks.md`), CHANGELOG, PR stacked on #9.

Deploy: `CodalFundPortfolio__Schedule__Enabled=true` in the server `.env`, then restart `worker`.
