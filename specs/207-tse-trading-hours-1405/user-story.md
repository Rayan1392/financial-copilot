# User Story: TSE trading hours from 1405/10/08

## Feature Folder

`207-tse-trading-hours-1405`

## Layers / Area

Layers: backend | frontend | ops
Area: FinancialData | Scanner | Notifications | cross-cutting

## Priority

P0 (the new hours start Tuesday 1405/10/08 = 2026-12-29)

## Complexity

M

## Depends On

None

## References

- `specs/207-tse-trading-hours-1405/design-proposal.md` (Gate A and Gate B approved 2026-12-14)
- TSE notice 181/1405150068 of 1405/09/23 (owner upload)
- `docs/tsetmc-webservice-datasource.md` (schedules), `docs/providers/cyclicalwaves-v2/README.md`

## Story

As Sapio's owner, I want every part of Sapio that depends on the Tehran trading hours to follow the new hours from
1405/10/08 (continuous trading 09:00–13:00, closing-price trading 13:15–13:30), while days before it keep 12:30, so
that live data, market states, alerts, the option practice and backfills stay right on both sides of the change.

## Scope

The 13 places of design §2, through one Domain owner `TehranMarketHours`.

## Out of scope

Official holidays (OQ-217), IME hours, separate schedules per market (OQ-537/538: one schedule for all).

## Acceptance criteria

1. `TehranMarketHours.On(date)` returns 09:00/12:30/12:45/13:00 for any day up to 2026-12-28 and 09:00/13:00/13:15/13:30
   from 2026-12-29.
2. TSETMC session polling runs until the day's close; the read after the close runs from close + 5 minutes until the end of
   closing-price trading (12:35–13:00 before, 13:05–13:30 after).
3. The market watch reads until close + 15 minutes and compares only until the close.
4. CyclicalWaves market-hours slots end at the day's close when no end is configured.
5. Market pulse, conditional trackers («closing» = last 10 minutes), microstructure, Data Tools as-of, shareholders'
   latest closed session and the F199 book replay use the day's close.
6. Option practice: close and cut-off (close − 30 minutes) by date, in the backend and the frontend refresh window; the
   lapse text no longer names «ساعت ۱۲».
7. F199 technical backfill default quiet window is 08:30–14:00.
8. Tests cover the last old day and the first new day for each of the above; build and tests green (baseline only).

## Assumptions

- A prod `.env` that sets `CYCLICALWAVES_V2_INTRADAY_WINDOW_END_TEHRAN=12:30` keeps 12:30 (an explicit override); the
  release notes ask the owner to clear it.
