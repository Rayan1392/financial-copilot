# Change: No major-shareholders checks for today's session before 19:00 Tehran (BUG-148)

## Feature Folder   `181-tsetmc-major-shareholders/changes/lists-from-1900`
## Layers / Area    backend · FinancialData
## Priority         P2
## Complexity       S
## Depends On       181-tsetmc-major-shareholders (schedule-retry, partial-publication, idle-follow-ups, no-trading-day-retries)
## References       `docs/tsetmc-webservice-datasource.md`, `specs/181-tsetmc-major-shareholders/changes/no-trading-day-retries/`, `design-proposal.md` (this folder)

## Story

As the owner, I want the scheduled major-shareholders check to stay quiet during the day once the morning re-read has the
previous session, because TSETMC never publishes a session's lists before 19:00 Tehran.

## Context

Owner report 2026-12-13 (Sunday 1405/09/22): after the 08:00 re-read and 08:30 follow-up stored session 09/21, rows at 12:30,
13:00, 13:30, 14:00 each «دادهٔ تازه‌ای نبود». BUG-144 counted the day's session as expected from its 12:30 close.

## Scope

1. The skip rule of `no-trading-day-retries` uses the latest session whose lists can be out: a Saturday–Wednesday day once
   19:00 Tehran has passed, otherwise the trading day before.
2. Everything else (verify moment, Waiting re-read, settle, idle stop, manual runs, backfill, repair, configuration) unchanged.

## Out of Scope

A configurable publication time; an official-holiday calendar.

## Acceptance Criteria

1. With the previous session stored and re-read, follow-ups from 12:30 to 18:30 on a trading day are not attempted.
2. The 19:00 moment is attempted; «اجرای بعدی» after the morning chain is 19:00.
3. With the previous session missing, follow-ups during the day still check.
4. Thursday/Friday behavior of BUG-144 is unchanged.

## Assumptions

TSETMC publication starts at 19:00 or later every trading day (owner, 2026-12-13).
