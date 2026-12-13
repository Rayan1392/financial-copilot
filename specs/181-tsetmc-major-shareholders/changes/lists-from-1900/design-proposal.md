# Design proposal and plan: no shareholder checks for today's session before 19:00 Tehran

Status: Gate A: Approved by Kamran on 2026-12-13 (card «تأیید Gate A و Gate B») — Gate B: Approved by Kamran on 2026-12-13 (same card)
Feature: 181 major shareholders, change `181-tsetmc-major-shareholders/changes/lists-from-1900` (bug, provisional BUG-148)
Layers / Area: backend · FinancialData

## What happened (Sunday 1405/09/22)

«اجراهای اخیر» in /admin/data/shareholders: 08:00 morning re-read and the 08:30 follow-up stored session 09/21 correctly. Then
12:30, 13:00, 13:30, 14:00 (and on, until the 19:00 moment) each wrote «دادهٔ تازه‌ای نبود». The owner: today's lists are never
published on TSETMC before 19:00 Tehran.

## Cause

- Every moment (here the Sunday 08:00 re-read) gets a follow-up every 30 min until 24:00 (change «schedule-retry», 2026-12-05).
- BUG-144 (v1.92.0) skips a moment silently when the stored lists already follow "the latest session that has closed". A
  session counts as closed at **12:30**.
- So from 08:30 to 12:00 the follow-ups were skipped (Saturday stored, Sunday not closed yet). From 12:30 on, Sunday counts as
  closed, Sunday's lists are "missing", and each follow-up sends 3–6 probe reads to TSETMC and writes a row, about 13 per
  trading day until 19:00.

## Proposed rule

**A session's lists are expected from 19:00 Tehran of its day, not from its 12:30 close.** In BUG-144's skip rule, "the latest
session that has closed" becomes "the latest session whose lists can be out": a Saturday–Wednesday day once 19:00 Tehran has
passed, otherwise the trading day before.

Result:

- Sunday to Wednesday: 08:00 re-read and its waiting-share follow-up (08:30) run as today; after that, nothing until 19:00.
  At 19:00 the evening moment runs and its 30-minute follow-ups continue until midnight while nothing new is found (unchanged).
- If the previous session's lists are still missing in the morning (for example a deploy cut the evening run), the follow-ups
  keep checking all day, as today, because something is really missing.
- Wednesday 22:00, Thursday and Friday: unchanged (Wednesday's lists count as expected from Wednesday 19:00).
- The admin «اجرای بعدی» shows 19:00 instead of the next 30-minute follow-up.
- Not changed: the 08:00 re-read, settle time (60 min), BUG-138 idle stop, manual runs, backfill, repair, the schedule config.

19:00 is a constant beside the 12:30 close in `TehranTradingSession`, no new setting (same as BUG-144). If the owner prefers a
setting (`TsetmcShareholders:ListsPublishedFromTehran`), it costs one validated option.

## Plan (Gate B)

1. Domain `TehranTradingSession`: add `ListsPublishedFrom = 19:00` and `LatestPublishableAt(moment)`; unit tests (Sunday 18:59 →
   Saturday, 19:00 → Sunday, Thursday → Wednesday, Saturday 10:00 → Wednesday).
2. Application `ShareholderSyncSettings.IsCaughtUpAsync`: use `LatestPublishableAt` instead of `LatestClosedAt` (one owner of the
   rule; worker, next-attempt and admin status all go through it).
3. Tests with the in-memory run store: Sunday follow-ups 12:30–18:30 after the morning re-read write no row and send no read;
   Sunday 19:00 moment runs; a missing previous session still checks during the day; next attempt is 19:00; existing BUG-144
   and BUG-138 tests stay green.
4. `specs/bugs.md` BUG-148 row, change folder (user story, tasks), `docs/tsetmc-webservice-datasource.md` schedule paragraph,
   CHANGELOG [Unreleased] Fixed line (Persian).
5. Build, shareholders + architecture tests, PR into develop. No migration, frontend or gateway change.

Acceptance: on a normal Sunday–Wednesday, «اجراهای اخیر» shows no scheduled row between the morning re-read chain and 19:00.
