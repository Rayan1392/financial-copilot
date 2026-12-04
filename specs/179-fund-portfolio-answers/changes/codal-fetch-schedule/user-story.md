# User Story: Fetch Fund Portfolio Reports from Codal Automatically

## Feature Folder

`179-fund-portfolio-answers/changes/codal-fetch-schedule`

## Layers / Area

Layers: backend · frontend · ops
Area: FinancialData · Administration

## Priority

P1

## Complexity

S

## Depends On

`179-fund-portfolio-answers/changes/codal-fetch` (PR #9).

## References

- `design-proposal.md` in this folder (approved 2026-12-04).
- `../codal-fetch/user-story.md`: runs, leases, idempotency.
- Code: `CodalFetchUseCases.cs` (`CodalFetchCycle`), `CodalFundPortfolioFetchWorker`, `CodalFundPortfolioOptions`.

## Story

As the data admin, I want the server to fetch the funds' monthly portfolio reports from Codal by itself, every day while
the funds publish them, so that new reports and corrections arrive without pressing «دریافت از کدال».

## Scope

1. When `CodalFundPortfolio:Enabled` and `CodalFundPortfolio:Schedule:Enabled` are on, the worker queues one run a day for
   all funds and the last month, on Jalali days `FirstDay`..`LastDay` (default 5..25), from `HourTehran` (default 10)
   Tehran time. The run's requester is `schedule`.
2. A run already queued or running delays the scheduled run to a later cycle of the same day; a failed scheduled run is not
   retried before the next day.
3. The admin panel shows the schedule under the button and marks a scheduled run «خودکار».
4. The window is validated at startup (1 ≤ FirstDay ≤ LastDay ≤ 29, HourTehran 0..23).

## Out of Scope

- Notifications about new or failed rows; editing the window from the panel.

## Acceptance Criteria

- AC-01: On days 5..25 from 10:00 Tehran exactly one scheduled run is queued per Tehran day; none outside the window or before the hour.
- AC-02: While a manual run is active the scheduled run waits and is queued on a later cycle of the same day.
- AC-03: Nothing is queued when either switch is off.
- AC-04: The panel shows «اجرای خودکار: هر روز از ۵ تا ۲۵ ماه، از ساعت ۱۰» (or «اجرای خودکار: خاموش») and «خودکار» on a scheduled run.
- AC-05 (on the server): with the schedule on, the worker log shows «scheduled run … queued» once a day in the window.

## Assumptions

- Iran keeps a fixed UTC+03:30 offset (no daylight saving since 2022), as the rest of the Codal fetch assumes.
