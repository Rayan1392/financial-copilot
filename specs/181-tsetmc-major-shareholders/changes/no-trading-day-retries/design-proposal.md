# Design proposal: no pointless shareholder checks on Thursday and Friday

Status: Gate A approved by Kamran on 2026-12-10 (card «تأیید، فقط قاعدهٔ اصلی»)
Feature: 181 major shareholders, change `181-tsetmc-major-shareholders/changes/no-trading-day-retries` (bug, provisional BUG-144)
Layers / Area: backend · FinancialData

## What happened (Thursday 1405/09/19)

The admin «اجراهای اخیر» list shows a scheduled «همهٔ نمادها» row every 30 minutes on Thursday, each «دادهٔ تازه‌ای نبود», with the data already «پس از معاملات ۱۴۰۵/۰۹/۱۸». Wednesday's lists were already stored, and the exchange is closed on Thursday and Friday, so none of these checks could find anything.

## Cause

- The default schedule has four fallback moments for Wednesday's late lists: Thursday 00:00, Thursday 08:00, Thursday 20:00 and Friday 20:00 (Gate A 2026-12-03, "while nothing new is published").
- Change «schedule-retry» (2026-12-05) adds a follow-up every 30 minutes until 24:00 to every moment, and a moment's follow-ups stop only when a run **of that same moment** completed.
- Wednesday's run belongs to the Wednesday 22:00 moment. The Thursday and Friday moments never get a run of their own, so each keeps trying until midnight: Thursday 00:00 to 23:30 is about 48 checks, Friday 20:00 to 23:30 is 8. Each check reads the dated lists of the three probe shares (فولاد, فملی, شستا) on TSETMC, three to six requests.
- The «۰ میلی‌ثانیه» duration is most likely because a check row without a run has no run time recorded; the probe requests are still sent (not verified on prod).

## Proposed rule

**A scheduled moment does nothing (no TSETMC request, no row) when the stored lists already follow the latest session that has closed.**

- "Latest session that has closed" at a moment is the latest Saturday to Wednesday whose session ended (12:30 Tehran) at or before that moment. On Thursday and Friday that is Wednesday. On Sunday 08:00 it is Saturday.
- "Already stored" means the last completed all-symbols run's lists are after that session.
- The morning re-read (verify, Sunday to Thursday 08:00, BUG-126) still runs once for the session it re-reads, and its follow-ups stop after it, as today.
- The admin «اجرای بعدی» shows the next moment that will really check, not a skipped one.

Result for a normal week: on Thursday only the 08:00 re-read of Wednesday's session runs; Friday has no row. If Wednesday's lists are late or missing, the Thursday and Friday moments still check, as the owner decided on 2026-12-03.

What does not change: Saturday to Wednesday evenings, the 30-minute follow-ups on those days, the settle time, the BUG-138 idle stop, manual runs, backfill and repair.

## Choice for the owner

If Wednesday itself is an official holiday, Wednesday has no session but the calendar rule still expects one, so Thursday would still check every 30 minutes all day. Two ways to handle it:

1. **Rule above only (recommended).** A Wednesday holiday is rare, and Wednesday's lists, when late, are caught within 30 minutes on Thursday.
2. **Also no 30-minute follow-ups on Thursday and Friday.** The four fallback moments are themselves the retries. A Wednesday list that appears on Thursday morning after 08:00 would then wait until Thursday 20:00.

Official holidays from Saturday to Wednesday are not handled: the repository has no holiday calendar (same as OQ-217). Such a day costs about 10 empty checks from 19:00 to 24:00. A holiday date list in configuration could be added later; it goes to the backlog unless the owner wants it now.

## Where the change goes

- Domain: a small `TehranTradingSession` helper in `Financial/Shareholders` (latest closed Saturday to Wednesday session at a moment, Iran is UTC+03:30 all year).
- Application: `ShareholderSyncSettings.PendingAttemptAsync` and `NextAttemptAsync` skip such moments, reading the last completed run's session and whether the verify run is done. One owner of the rule, used by the worker, the backfill and the admin status.
- No migration, no setting, no frontend, no gateway change. CHANGELOG [Unreleased] Fixed line.
- Tests: Thursday and Friday moments with Wednesday stored (skipped), with Wednesday missing (checked), Thursday 08:00 verify (runs once, then skipped), Saturday 19:00 (unchanged), next-attempt time.
