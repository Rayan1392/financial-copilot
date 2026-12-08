# BUG-126 — False «ورود به فهرست» after a partly published TSETMC list

Status: **Gate A approved by Kamran on 2026-12-08** (with the proposed answers: settle 60 minutes, morning re-read 08:00 Tehran, item 5 included)
Change folder (after Gate A): `specs/181-tsetmc-major-shareholders/changes/partial-publication/`
Layers / Area: backend · database (data repair) · FinancialData
Reported by the owner 2026-12-08: شگل (holder «شرکت سرمایه گذاری گروه صنایع بهشهرایران») and خزامیا (سایپا, نیوان)
shown as «ورود به فهرست» on the latest-day change, although they were holders on earlier days.

## Evidence (production, read 2026-12-08)

| | stored list of 1405/09/15 (observedOn 2026-12-06) | TSETMC dated list for the same session (dEven 20261207) |
|---|---|---|
| شگل | مدیریت صنعت شوینده 69.328% · شخص حقیقی 2.261% (2 rows) | the same two **+ گروه صنایع بهشهر 67,772,620 / 1.102%** (3 rows) |
| خزامیا | BFM fund 1.250% only (1 row) | BFM 1.250% **+ سایپا 38.266% + نیوان 9.476%** (3 rows) |

TSETMC today returns the full 3-row list for that session, so the stored list was a part of it. The rows of one dated
list carry increasing `shareHolderShareID`s, and the missing rows are the ones with the highest ids
(شگل: 28339288, 28340714 stored; 28341933 missing. خزامیا: 28339813 stored; 28344862, 28345157 missing).

## Root cause

TSETMC writes a session's lists row by row over a period, not all at once. Our scheduled run starts as soon as a probe
instrument shows the new date (2026-12-06 18:00 UTC, 21:30 Tehran) and reads all 3,722 instruments in ~20 minutes.
`ReadPublishedAsync` accepts any list dated `PublishedFor`, even one with only the rows written so far, and stores it as
the session's snapshot. Waiting-only follow-ups skip shares already stored, so the part list stays. On the next session
the full list arrives and every missing holder is shown as «ورود» (and on the bad day, the earlier holders were shown
as «خروج»).

Scale signal: the 12-06 run stored 1,340 changed lists, the 12-07 run 2,275, against a normal 200–500. Most of the
12-07 "changes" are the part lists of 12-06 being completed. The same can have happened on 12-05 (first dated run).

Also seen: the 12-06 run counted 2,334 shares as Empty (12-05: 411). The dated service answering with no list while it
is being written is read as "this share has no major holder". Nothing is stored for Empty, but the list is not confirmed
either.

### «شخص حقیقی» +111,111 with ٪۲٫۲۶ → ٪۲٫۲۶ (not a data error)

TSETMC: 139,078,436 → 139,189,547 shares, 2.261% → 2.263%. The buy is real; the card rounds percent to two decimals,
so both sides read 2.26.

## Proposed fix

1. **Settle before reading (prevent).** A scheduled run starts only when the probe instruments have shown the new date
   for at least `TsetmcShareholders:PublicationSettleMinutes` (proposed 60). The first sighting is recorded on the
   «NoNewData»/waiting record; the existing 30-minute retry slots carry it forward. Manual runs are unchanged.
2. **Re-read the same session once more (repair what slipped through).** One more all-symbols pass for the same
   session the next morning before the market opens (proposed 08:00 Tehran). It reads the dated list again and uses the
   existing same-day rule: an equal list confirms, a different list replaces the day's snapshot (`ReplaceDay`), a list
   equal to the earlier day's removes the day (`RemoveDay`). So a part list is replaced, never kept.
3. **Empty during publication is Waiting, not Empty.** In a scheduled run, a share that had holders in its stored list
   and gets no dated list at all is Waiting (follow-ups read it again); a share with no stored list stays Empty.
4. **Data repair (one-time, dry-run first).** For each share, re-read the dated lists of sessions 2026-12-05,
   2026-12-06 and 2026-12-07, and re-apply the storage rule in date order (replace or remove snapshots, re-confirm).
   Dry-run reports how many snapshots change, with شگل and خزامیا as named checks; the owner sees it before the real run
   (same practice as the fund backfill).
5. **Percent display (small).** When two-decimal rounding makes the two percents equal but the share count changed,
   show three decimals (٪۲٫۲۶۱ → ٪۲٫۲۶۳).

Tests: unit tests for the settle rule, Empty→Waiting, the morning re-read replacing a part list, and a regression test
with the شگل rows (2 rows then 3 rows of the same session → no «ورود» on the next session).

## Alternatives considered

- Detect a part list by comparing with the previous list (missing big holders). Rejected: a holder really can drop
  below 1%; no rule separates that from a part list.
- Only read in the morning. Simplest and safe, but the evening answer would show yesterday's list until 08:00. Can be
  chosen instead of 1+2 if the owner prefers.
- Retry each share until two reads in a row match. Doubles calls to TSETMC (3,722 × 2) and still fails on a slow writer.

## Questions for the owner

- OQ: settle time 60 minutes and morning re-read at 08:00 Tehran — fine, or other times?
- OQ: include item 5 (three-decimal percent) in this fix, or leave it for later?
