# Change: Stop major-shareholders follow-ups that find nothing (BUG-138)

## Feature Folder   `181-tsetmc-major-shareholders/changes/idle-follow-ups`
## Layers / Area    backend · FinancialData
## Priority         P1
## Complexity       S
## Depends On       181-tsetmc-major-shareholders (dated-daily-read, schedule-retry, partial-publication)
## References       `docs/tsetmc-webservice-datasource.md`, `specs/181-tsetmc-major-shareholders/changes/dated-daily-read/user-story.md`, `specs/181-tsetmc-major-shareholders/changes/partial-publication/user-story.md`

## Story

As the owner, I want the 30-minute follow-ups of a scheduled major-shareholders read to stop once they stop finding
lists, so that the worker does not send thousands of useless requests to TSETMC every day.

## Context

Owner report 2026-12-09: «سهامداران عمده دوباره داره هر 30 دقیقه دیتا میگیره». Production on 2026-12-09: the 08:00
Tehran run read all 3,726 shares (763 changed) and left 4 shares Waiting and 160 Empty. Every follow-up (08:30, 09:00, …)
then read the same 164 shares with no change. The 4 never publish and the 160 have no list on TSETMC, so the chain
would run until 24:00: about 30 runs and 5,000 requests a day.

## Scope

1. A waiting-only follow-up runs only while the chain makes progress: when the last run of the same slot was itself a
   follow-up and resolved no share (Changed + Unchanged = 0), the moment is recorded as NoNewData and reads nothing.
   The first follow-up after the slot's run always reads.
2. A waiting-only follow-up reads only shares that have at least one stored list and are not held through the session.
   Shares with no list at all (Empty) are left to the next session's full read.

## Out of Scope

- The 30-minute retry rule for a slot that finds no new publication (probe only, no share reads) stays as is.
- Resuming a run abandoned by a deploy (separate idea, backlog).

## Acceptance Criteria

1. Last run of the slot = follow-up with Changed 0 and Unchanged 0 and Waiting > 0 → the next follow-up is recorded
   NoNewData and reads no share.
2. Last run of the slot = the slot's own run (not a follow-up) with Waiting > 0 → the follow-up reads.
3. Last run = follow-up that resolved at least one share and still Waiting > 0 → the next follow-up reads.
4. A waiting-only run does not read a share that has no stored list.
5. Existing schedule/partial-publication tests stay green.

## Assumptions

- A share whose first-ever list is published late in the evening is picked up by the next session's full read, not by
  a follow-up (accepted with option A on 2026-12-09).
