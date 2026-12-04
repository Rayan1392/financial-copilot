# User Story: Major shareholders shown as of the latest session (BUG-102)

## Feature Folder

`181-tsetmc-major-shareholders/changes/latest-session-date` (also changes Feature 182's card and text answer)

## Layers / Area

Layers: database, backend, frontend
Area: FinancialData, AI

## Priority

P1

## Complexity

M

## Depends On

181-tsetmc-major-shareholders, 182-major-shareholders-answers (both released in v1.51.0)

## References

- `specs/181-tsetmc-major-shareholders/changes/latest-session-date/design-proposal.md` (approved at Gate A, 2026-12-04)
- `specs/181-tsetmc-major-shareholders/user-story.md`, `specs/181-tsetmc-major-shareholders/changes/history-backfill/`
  (OQ-346: the backfill removes a stored snapshot that repeats its newest list)
- `specs/182-major-shareholders-answers/user-story.md` requirements 10, 11, 13, 22 (changed here)
- `docs/domain-glossary.md` terms used: Major shareholder snapshot, Change set, Entry/exit, Capital change guard
- `docs/tsetmc-webservice-datasource.md` «Major shareholders» and «Chat answer (Feature 182)»
- Data model: `FinancialIngestionDbContext`, `MajorShareholderSnapshotRow` (`MajorShareholderSnapshots`),
  `MajorShareholderSyncRunRow` (`AfterSession`)
- Code: `MajorShareholdersSyncUseCase`, `ShareholdingStorageRule`, `EfCoreShareholdingSnapshotStore`,
  `ShareholdersQueries`, `AdminShareholdersController`, `EfCoreMajorShareholdersReader`, `ShareholdingWindowBases`,
  `MajorShareholdersCardBuilder`, `MajorShareholdersTextComposer`, `src/frontend/src/lib/chat/major-shareholders.ts`,
  `major-shareholders-card.tsx`, `major-shareholders-poster.tsx`, `components/admin/major-shareholders-page.tsx`
- `specs/bugs.md` BUG-102; `specs/open-questions.md` OQ-354, OQ-355, OQ-356

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a user who asks about a share's major shareholders, and as the admin who checks them,
I want to see the list as of the latest trading session, and no change when that session brought none,
so that an old change is not read as today's.

## Business Context

The owner reported on 2026-12-04 that «اخابر» showed «فهرست ۱۴۰۵/۰۸/۲۵ در مقایسه با فهرست ۱۴۰۵/۰۸/۲۰» with an
«افزایش», although TSETMC's list had not changed since. Change-only storage makes the newest snapshot's day the day of
the last change. The chat card (Feature 182) has the same date, calls that change «آخرین تغییر», and counts its
7/30/90-day windows back from it.

## Scope

- A confirmed session per snapshot, kept by every daily read and by the history backfill.
- The admin page, the chat card, its pictures and the text answer dated by the latest known session.
- The latest window of the card becomes the latest session; the 7/30/90-day windows are counted back from it.

## Out Of Scope

- A trading calendar: "the session before" is the read before; a gap after failed reads counts as one step.
- Storing a snapshot every session (rejected at Gate A).
- Filling the new column from past runs (OQ-356 proposal: the next all-symbols run fills it).
- Changes to the chat intent rules, the Telegram gateway, or the question catalog.

## Functional Requirements

1. **Confirmed session.** `MajorShareholderSnapshots.ConfirmedThrough` (date, null) is the latest session after which
   the snapshot's list was read and found the same. It never moves backward. The session of a read is the run's
   `AfterSession`; a read whose run has none (a single-symbol run; a manual run whose publication check failed) sets
   nothing.
2. **Daily read (`ShareholdingStorageRule` outcome → write).**
   - Insert, ReplaceDay: the new snapshot gets `ConfirmedThrough` = the session (null without one).
   - RemoveDay: the earlier snapshot, newest again, gets `ConfirmedThrough` = later of its own and the session.
   - Unchanged: the matched snapshot (the same-day one if any, else the earlier one) gets the later of its own and the
     session, in one `UPDATE` statement for that row; no row is added.
   - Empty, Refused, Failed: nothing changes.
3. **History backfill.** When the backfill removes the stored snapshot that repeats its newest list (OQ-346), the
   newest backfilled snapshot gets the removed snapshot's `ConfirmedThrough`, or when that is null the session of the
   removed snapshot's run.
4. **One owner of a list's dates (Domain).**
   - The day a list started: a backfilled snapshot → its `ObservedOn`, a session; else its run's `AfterSession`, a
     session; else its `ObservedOn`, a read day. This is today's Feature 182 requirement 10, moved to the Domain so the
     admin page uses it too.
   - As-of: the later of the day the newest list started and its `ConfirmedThrough`, shown as a session when it comes
     from `ConfirmedThrough`.
   - Changed on the latest session: `ConfirmedThrough` is null or not after the day the newest list started.
5. **Admin page (181).**
   - Header when the list changed on the latest session: «فهرست پس از معاملات {as-of} در مقایسه با فهرست {previous} · N
     فهرست ذخیره‌شده» (a read day keeps «فهرست {day}»); with one snapshot «… ؛ نخستین فهرست ذخیره‌شده».
   - Header when it did not: «فهرست پس از معاملات {as-of} · بدون تغییر از {list start} · N فهرست ذخیره‌شده», a line
     «آخرین تغییر فهرست: {list start}، نسبت به {previous}» (OQ-355 proposal; without a previous list the line is left
     out), «درصد قبلی» equal to «درصد», and «تغییر» «—» on every row.
   - The API adds to the instrument response: `asOf`, `asOfAfterSession`, `listSince`, `changedOnLatestSession`.
     Existing fields keep their meaning.
6. **Card payload.** Schema version 2. `asOf` is the as-of day of requirement 4. New `lastChange`: the day the current
   list started when the latest session brought no change, else null. A stored version-1 card still renders with its
   own wording.
7. **Latest window (`latest`).** With two or more snapshots:
   - changed on the latest session: the newest list against the snapshot before it (as today);
   - otherwise an empty change set whose base and current day are the as-of day.
   With one snapshot there is no change set (as today).
8. **7/30/90-day windows.** The anchor is the later of the newest snapshot's day and its `ConfirmedThrough`. The base
   is the newest snapshot on or before anchor − N days. When that is the newest snapshot itself, the set is empty
   («در ۷ روز اخیر تغییری ثبت نشده است.»). When the share was not tracked that long, the oldest snapshot is the base and
   the set is partial (as today).
9. **Price.** The closing price is read on or before the as-of day (182 requirement 13 with the new day).
10. **Text answer.**
    - The header uses the as-of day, followed by «· بدون تغییر از {lastChange}» when `lastChange` is set.
    - The latest set's title is «در آخرین روز معاملاتی (نسبت به فهرست {base}):».
    - The empty latest set reads «در آخرین روز معاملاتی ({as-of}) فهرست تغییری نکرد؛ آخرین تغییر در {lastChange} بود.»
11. **Card and pictures (web).**
    - Header: «پس از معاملات {as-of}», followed by «· بدون تغییر از {lastChange}» when set.
    - Version-2 chip and title of `latest`: «آخرین روز» and «آخرین روز معاملاتی». Version 1 keeps «آخرین تغییر».
    - The empty latest set shows the sentence of requirement 10 instead of the base line.
    - The posters and pictures use the same wording.
12. **Default window (OQ-354 proposal).** A question without a period keeps opening on `latest`. When the latest
    session brought no change, that means the empty set with its sentence.

## Data / Schema

- `FinancialIngestionDbContext`, table `MajorShareholderSnapshots`: new column `ConfirmedThrough` `date NULL`. No
  index, because it is read only with the snapshot row. No backfill of values (OQ-356 proposal).
- Migration `Change181LatestSessionDate`: add the column; the down migration drops it.

## API (if any)

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| GET | `/api/v1/admin/tsetmc/shareholders/{instrumentCode}` | — | adds `asOf`, `asOfAfterSession`, `listSince`, `changedOnLatestSession` | existing fields unchanged |

## AI Query Path (if any)

Unchanged route (`MajorShareholders`, V2), no model or provider call. Only the card and text built from stored lists
change.

## UI (if any)

- Admin «سهامداران عمده» instrument card: header and the last-change line (requirement 5).
- Chat card «سهامداران عمدهٔ {نماد}», its window chips, empty states and the Instagram pictures (requirement 11). The
  layout is right-to-left; new labels keep `whitespace-nowrap` where BUG-098 put it.

## Non-Functional Requirements

- No outbound call is added. The daily run gains at most one single-row `UPDATE` per unchanged share (about 3 700 a
  run, through the existing primary key).
- The sync tests run without TSETMC (fakes), as today.
- Old cards (version 1) and old rows (`ConfirmedThrough` null) keep working.

## Acceptance Criteria

- [ ] AC-01: An unchanged daily read with a session moves the snapshot's `ConfirmedThrough` forward and never back;
      a read without a session, or an empty, refused or failed read, leaves it as it is (unit + PostgreSQL).
- [ ] AC-02: Insert, ReplaceDay and RemoveDay set `ConfirmedThrough` as in requirement 2 (unit + PostgreSQL).
- [ ] AC-03: A backfill that removes the repeating stored snapshot carries its confirmed session to the newest
      backfilled snapshot (PostgreSQL).
- [ ] AC-04: Admin page, share unchanged on the latest session: header «پس از معاملات {as-of} · بدون تغییر از …», no
      «افزایش»/«کاهش»/«ورود»/«خروج» badge, and the last-change line (frontend + endpoint test).
- [ ] AC-05: Admin page, share changed on the latest session: as today, dated by the session (frontend test).
- [ ] AC-06: Card of an unchanged share: version 2, `asOf` = the confirmed session, `lastChange` set, `latest` set
      empty; a question without a period shows the sentence of requirement 10 (unit + E2E).
- [ ] AC-07: 7/30/90-day bases are counted from the anchor; a window with no snapshot after its base is empty, not
      missing (unit).
- [ ] AC-08: The price is read on or before the as-of day (unit).
- [ ] AC-09: A version-1 card stored before the release renders with «آخرین تغییر» (frontend test).
- [ ] AC-10: Pictures (post, story, card) show the as-of header and the new chip and title on one line each (browser
      script, BUG-098 check).
- [ ] AC-11 (owner, production): after the first all-symbols run following the release, «اخابر» shows the latest
      session on the admin page and in chat, with no change for that session.

## Assumptions

- The run's `AfterSession` is the session the read list follows (Feature 181, OQ-332). A Thursday-morning read of
  Wednesday's lists is dated Wednesday.
- Snapshot days used by the windows stay `ObservedOn`. A read day can be a day or two after its session (Thursday
  reads), which can move a window's base by one snapshot at most. Today's windows have the same tolerance.
- Until the first all-symbols run after the release, `ConfirmedThrough` is null and the pages behave as today, except
  that the `latest` chip already reads «آخرین روز». The owner runs one manual all-symbols run after the deploy (OQ-356
  proposal).
- OQ-354, OQ-355 and OQ-356 follow their proposals unless the owner says otherwise at Gate B.
