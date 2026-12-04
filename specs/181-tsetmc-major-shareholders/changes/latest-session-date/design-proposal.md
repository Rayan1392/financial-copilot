# Design Proposal: Major shareholders shown as of the latest session (BUG-102)

Status: Gate A: Approved by Kamran on 2026-12-04

The detailed plan (`user-story.md`, `tasks.md`) refines three points without changing the design: the confirmed
session is written with each read rather than in one batch per run; the card's schema version goes to 2 so stored cards
keep their old «آخرین تغییر» wording; the history backfill carries the confirmed session over when it removes a stored
snapshot.

## Change Folder

`181-tsetmc-major-shareholders/changes/latest-session-date` (also changes Feature 182's card and text answer)

## Layers / Area

Layers: database, backend, frontend · Area: FinancialData, AI

## Problem (owner, 2026-12-04, v1.52.0)

The admin page «سهامداران عمده» shows «اخابر» as «فهرست ۱۴۰۵/۰۸/۲۵ در مقایسه با فهرست ۱۴۰۵/۰۸/۲۰» with a change
(«شخص حقیقی» «افزایش»), although TSETMC's list has not changed since. Owner: the latest date must always be shown, and
when the last trading session brought no change, no change may be shown.

## Cause

- Feature 181 stores a list only when it differs from the previous one. A run that reads the same list stores nothing
  and records nothing per instrument (only the run's counts), so the newest snapshot's date is the day of the **last
  change**, not the last day the list was known. OQ-346 (backfill) keeps that earliest date on purpose.
- The admin page shows the newest snapshot's date and compares it with the snapshot before it.
- Feature 182 (requirements 10 and 11, as specified and implemented) dates the card by the newest snapshot, builds
  «آخرین تغییر» from the snapshot before it, and counts the 7/30/90-day windows back from the newest snapshot's day. For
  «اخابر» «۷ روز» is therefore 18–25 آبان, not the last seven days. This is a design error of Feature 182.

## Proposed Design

1. **A list's validity interval.** Each snapshot already says from when a list holds (`ObservedOn`). Add
   `ConfirmedThrough` (Tehran session date, nullable) to `MajorShareholderSnapshots`: the latest session after which the
   list was read and found the same. When a run stores a new snapshot it sets it to the run's `AfterSession`; when a run
   reads an unchanged list it moves the newest snapshot's `ConfirmedThrough` forward (one batched update per run, no new
   row). A run without `AfterSession` (single-symbol manual run) leaves it as it is. A failed read leaves it as it is, so
   the date stays honest.
2. **The date shown is the latest known session**: `ConfirmedThrough` of the newest snapshot («پس از معاملات ۱۲ آذر»),
   with «بدون تغییر از ۲۵ آبان» when the list started earlier. Without `ConfirmedThrough` (before the first run after
   the release) the present rule applies.
3. **Admin page (181).** Header as in 2. The «درصد قبلی» / «تغییر» columns compare with the list of the session before
   the latest one: when the list did not change on the latest session, they show no change, and a line names the last
   change («آخرین تغییر فهرست: ۲۵ آبان، نسبت به ۲۰ آبان»).
4. **Chat card and text answer (182).**
   - Window `latest` becomes «آخرین روز معاملاتی»: the change between the latest known session and the session before
     it. When there was none: «در آخرین روز معاملاتی (۱۲ آذر) فهرست تغییری نکرد؛ آخرین تغییر در ۲۵ آبان بود.»
   - 7/30/90 days are counted back from the latest known session; the current list is the newest snapshot (in force
     through that session), the base is the list in force N days earlier.
   - Header, pictures, posters and the text answer use the date of 2; the value price is taken on that date.
   - The payload stays schema version 1 with two new optional fields (`confirmedThrough`, `lastChange`); stored older
     cards keep rendering.
5. **Starting value.** The migration adds the column empty; the first all-symbols run after the release (manual, about
   22 minutes, or Saturday 19:00) fills it for every share it reads.

## Alternatives

- Store a snapshot every session: about 3 700 lists a day, against the approved change-only rule; rejected.
- A separate per-instrument table for the latest read: same information, one more table and join; a validity interval
  on the snapshot says it where the list is.
- Fill the column in the migration from the latest completed all-symbols run: possible only if that run read every share
  without a failure; left as OQ-356.

## Open Questions

- OQ-354: When the last session brought no change, should a question without a period («تغییرات سهامداران اخابر») open
  on «آخرین روز معاملاتی» (empty, with the sentence naming the last change) — proposal — or on «۳۰ روز»?
- OQ-355: On the admin page, is the line naming the last change enough, or should the page also show that change's
  table? Proposal: the line.
- OQ-356: Fill `ConfirmedThrough` in the migration from the latest completed all-symbols run with no failed read, or
  wait for the next run? Proposal: wait (one manual run after the release).

## Risks

- A share whose reads keep failing shows an older date than the others; that is the truth and is visible.
- Shared code: the card's window chips, the posters and the text composer change wording; their tests change with them.

## Size

M — one migration (one nullable column), the sync use case and store, the admin query and page, the 182 reader,
builder, composer and card. No outbound call is added.
