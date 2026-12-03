# Design Proposal: Major Shareholders History Backfill («دریافت فهرست‌های گذشته»)

Status: Gate A: Approved by Kamran on 2026-12-03, with the proposals of OQ-344 – OQ-347

## Gate A Record (2026-12-03)

- Approved as proposed, with OQ-344 – OQ-347 as proposed. The approval covers the one line of Feature 182's requirement 10 named in section 6.
- Planning refinements recorded in `user-story.md` (no change to the approved scope):
  - The dated service returns a date only with its rows, so "an empty list in the history" cannot occur; a list whose rows are all invalid is skipped like a refused one.
  - A stopped or failed instrument is read again by simply starting a backfill of the same depth: instruments that already reach back that far cost no request.
  - The page computes the estimate from two numbers the status answer gains (number of ordinary shares, pause between requests).

## Feature Folder

`181-tsetmc-major-shareholders/changes/history-backfill`

## Layers / Area

Layers: backend · database · frontend (admin) · ops
Area: FinancialData · Administration

## Priority / Complexity

P1 (it decides what Feature 182 can show on its first day) · M

## Depends On

- 181-tsetmc-major-shareholders done on `develop` (Gate B approved 2026-12-03; being implemented).
- Wanted before Feature 182 is switched on (OQ-339); 182 does not need it to be built.

## Goal

Feature 181 starts with one list per share, so «تغییر سهامداران عمده» has nothing to show until the list changes again, and the 30 and 90-day views of Feature 182 fill up over months. This change reads the lists of earlier days from TSETMC once, so every share has its history of the last weeks from the first day.

## Discovery

### The provider (probed 2026-12-03 from the development machine, instrument فولاد `46348559193224090` and شستا)

- `GetInstrumentShareHolderLast/{insCode}` takes no date: it returns the newest list only (the owner's point at 182 Gate B).
- `Shareholder/{insCode}/{yyyyMMdd}` takes a date. It returns the list dated on or before that date and the list dated after it, each row with its `dEven`:

  | Asked | Lists returned (`dEven`) |
  |---|---|
  | 20261128 | 20261128, 20261129 |
  | 20261130 | 20261130, 20261201 |
  | 20261203, 20261204 (no session) | 20261202, 20261205 |
  | 20261205, 20261206, 20270101 | 20261205 only (the newest) |
  | 20261101 | 20261101, 20261102 |
  | 20251203 | 20251203, 20251206 |
  | 20241203 | 20241203, 20241204 |
  | 20221203 | 20221201, 20221204 |
  | 20201203 | 20201203, 20201206 |
  | 20151203 | 20151202, 20151206 |
  | 20101203 | 20101202, 20101205 |
  | 20070315, 20050101 | none (`{"shareShareholder":[]}`) |

- Every list is whole (12 holders for فولاد, 2 for شستا) with share counts and percents. An answer is 1 – 12 KB and took 0.1 – 0.3 s.
- **The date convention is not the same over the years.** In 2024 – 2026 the list dates are trading sessions and a list carries the date of the session after the trades it follows (OQ-332: the list after Wednesday 1405/09/11 is dated Saturday). In 2020 and 2022 lists are dated on Thursdays, which are not sessions. So "which session does this list follow" is known only for the recent period.

### Feature 181 as built

- `IMajorShareholdersSource.GetListDatesAsync` already calls the dated service, but keeps the dates only (publication check). `TsetmcShareholderCdnClient` has the time limit, size limit, retries and parsing.
- A snapshot is dated with the Tehran date of the read (`ObservedOn`), stored whole, only when it differs from the latest snapshot of an earlier day (`ShareholdingStorageRule`). `PublishedFor` and `AfterSession` live on the run, not on the snapshot.
- Runs: `MajorShareholderSyncRuns` with `Scope` (`AllSymbols`, `SingleSymbol`), a lease, a partial unique index for one active all-symbols run, `AbandonExpiredAsync`, counts. `ClaimQueuedAsync` takes the oldest queued run of any scope. `GetLastCompletedPublicationAsync` reads all-symbols runs only.
- `ShareholderWorkerCycle`: first a queued manual run, then the due scheduled moment. `MajorShareholdersSyncUseCase.RunAllAsync` restarts from the first instrument when a run is abandoned (a run takes 5 – 8 minutes).
- Admin API `api/v1/admin/tsetmc/shareholders` (`sync`, `status`, `instruments`, `{instrumentCode}`); the admin page is not built yet.

## Proposed Design

### 1. Reading the history of one instrument (the walk)

For a start date `from` and an end date `until` (the `ObservedOn` of the instrument's oldest stored snapshot, or the Tehran date of the run when it has none):

1. Ask the dated service for `from`.
2. Take the lists of the answer in date order. A list follows the list dated before it: of two neighbouring list dates (P, X), the list dated X is **the list after the trades of P**.
3. Ask again for the day after the newest list date seen. The answer holds that newest date again, or the next one or two; no list date is skipped.
4. Stop when the answer holds only a date already seen (the newest list is reached), when P ≥ `until`, or when the request budget of the instrument is used (days between `from` and `until` + 5).
5. An empty answer (the share had no list yet): ask 7 days later, until a list appears or `until` is reached.

The first list of the walk has no known predecessor; it is not stored. On consecutive sessions one request brings two new lists, so 30 sessions cost about 16 – 31 requests.

This is a pure domain object (`ShareholderHistoryWalk`): it is given answers and says what to ask next and which lists it has; tested without the network.

### 2. Dating and storing

- A list after the trades of P is stored as a snapshot with `ObservedOn` = P. This is the day the daily 19:00 read would have stored it on, so backfilled and daily snapshots are on one time line.
- The provider's own date X is kept in a new nullable column `ProviderDate` of the snapshot (null for snapshots read from the `Last` service). If the convention turns out to be wrong for some days, the rows can be re-dated without reading again.
- Same rules as the daily read: `ShareholderList.From` (name key, merging, dropped rows), a list above 100.5% is refused, an empty list is skipped (OQ-329), and a list equal to the one before it in time is not stored.
- **Junction with what is already stored.** When the newest backfilled list equals the instrument's oldest stored snapshot, that stored snapshot is removed: the list was already in force on the earlier day, and the stored rule "a snapshot differs from the one before it" stays true. The same rule lets a second, deeper backfill join an earlier one.
- All snapshots of one instrument are written in one transaction with the junction step. A second run over the same days stores nothing (`until` has moved back to the oldest snapshot).
- Only days before the oldest stored snapshot are written. A daily snapshot is never replaced by a backfilled one.

### 3. Depth

- The admin chooses how far back: 45 days (default, about 30 sessions), 90, 180 or 365 days. `from` may not be earlier than 400 days before today (`BackfillMaxDays`), because the date convention is verified for 2024-12 to 2026-12 only.
- Cost for about 700 shares, with the 300 ms pause between requests:

  | Depth | Requests (about) | Time (about) | Rows at most (every session changed) |
  |---|---|---|---|
  | 45 days | 11,000 – 22,000 | 1.5 – 3 hours | 21,000 snapshots · 170,000 holders |
  | 90 days | 22,000 – 43,000 | 3 – 5.5 hours | 42,000 · 340,000 |
  | 365 days | 90,000 – 170,000 | 11 – 21 hours | 170,000 · 1,400,000 |

  The page shows this estimate before the run is confirmed.

### 4. The run

- New scope `Backfill` on `MajorShareholderSyncRuns` (all symbols, or one symbol when `InstrumentCode` is set). New columns: `BackfillFrom` (date), `LastInstrumentCode` (bigint, the cursor), `Attempts` (int), `SnapshotsStored` (int). One queued or running backfill at a time (a second partial unique index).
- Instruments are processed in instrument-code order; after each instrument the cursor and the counts are saved, so a run continues where it stopped.
- **Daily work comes first.** The worker cycle stays: queued manual run, then the due scheduled moment, then the backfill. Before each instrument the backfill checks whether a scheduled moment is due or an all-symbols run is queued; if so it goes back to `Queued` and continues after that work. A daily run is delayed by one instrument at most.
- **Restarts.** On a worker shutdown the run goes back to `Queued`. A running backfill whose lease ran out (a crash) is queued again by `AbandonExpiredAsync` instead of abandoned, with `Attempts` + 1; after 10 such attempts it is `Abandoned`. Deploys in the middle of a run therefore do not lose it.
- **Failures.** A failed instrument is counted and the run goes on (its lists read so far are not stored: an instrument is stored whole or not at all). After `MaxConsecutiveFailures` failed instruments in a row the run is `Aborted` (the provider is down or refuses the server); «ادامه» queues it again from the cursor.
- **Stop.** «توقف» sets the run to `Aborted`; the worker sees it at the next save and stops.
- The pause of `DelayBetweenRequestsMilliseconds` applies between all requests of a backfill. No parallel requests.
- A backfill run records no `PublishedFor` / `AfterSession`, so the publication check of the daily schedule is not affected.
- Counts: `Planned`, `Processed`, `Changed` (instruments that got at least one snapshot), `Unchanged` (nothing to add), `Empty` (no list in the period), `Failed` are instruments; `Refused` counts refused lists; `SnapshotsStored` counts snapshots.

### 5. Components

- **Domain** (`Domain/Financial/Shareholders/`): `ShareholderHistoryWalk` (section 1), `ShareholdingHistoryRule` (what to insert and whether the oldest stored snapshot is removed).
- **Application**: `IMajorShareholdersSource.GetDatedListsAsync(insCode, date)` → the lists with their dates (`GetListDatesAsync` keeps its contract); `IShareholdingSnapshotStore.GetOldestAsync` and `ApplyHistoryAsync`; run-store methods to queue, claim, save the cursor, re-queue and stop a backfill; use case `BackfillMajorShareholders`; `ShareholderWorkerCycle.RunBackfillAsync`; status query gains the backfill run.
- **Infrastructure**: the dated call in `TsetmcShareholderCdnClient` returns rows (same limits and retries); EF store methods; migration `Feature181ShareholderBackfill` (five nullable or defaulted columns, one partial unique index; no data change); option `BackfillMaxDays` (default 400, validated 1 – 400).
- **API** (`AdminShareholdersController`, policy `DataAdmin`):

  | Method | Route | Body | Result |
  |---|---|---|---|
  | POST | `/backfill` | `{ "days": 45, "instrumentCode": null }` | 202 the queued run · 200 the active backfill · 409 switch off · 400 days out of range · 404 not an ordinary share |
  | POST | `/backfill/{runId}/stop` | — | 200 the run · 404 |
  | POST | `/backfill/{runId}/resume` | — | 202 the run queued again · 409 not `Aborted` / `Abandoned` |
  | GET | `/status` (existing) | — | adds `backfill`: the active or latest backfill run with `from`, cursor position, counts |

- **Admin page** («سهامداران عمده», built by Feature 181): a block «دریافت فهرست‌های گذشته» with the depth choice, the estimate, a confirmation, the progress («… از … نماد · … فهرست ذخیره شد · … خطا»), «توقف» and «ادامه», and the note that daily runs come first. In the single-symbol block: «دریافت گذشتهٔ این نماد».

### 6. Effect on Feature 182

One line of 182's requirement 10 changes: a snapshot with a `ProviderDate` (backfilled) shows «پس از معاملات {ObservedOn}», not «دریافت‌شده در …». Nothing else in 182 changes; its window arithmetic already uses `ObservedOn`. The owner's approval of this change covers that line; it is then written into 182's story.

## Tests (planned)

- Unit, walk: the answers of the probe table as fixtures (two dates, one date, none, a weekend, consecutive sessions), no skipped date, stop conditions, request budget, empty start.
- Unit, history rule: change-only reduction, refused and empty lists, junction (equal and different), second deeper backfill, nothing to do.
- Unit, use case with a fake source and stores: cursor and resume, pause for a due moment, consecutive-failure abort, stop, an instrument stored whole or not at all, single symbol.
- Unit, adapter: the dated answer parsed to lists (fixtures of 2026-12-03), failures as in 181.
- PostgreSQL integration: migration, one active backfill, re-queue on lease expiry with the attempt limit, the history write with the junction in one transaction.
- HTTP integration: the three routes, status codes, authorization.
- Frontend: the block's states (idle, estimate, running, paused for a daily run, aborted with «ادامه», done).
- No test calls TSETMC.

## Alternatives Considered

1. **Keep the first list as well, dated with its own date.** Its session is unknown; one more day of history is not worth a wrong date.
2. **Date backfilled snapshots with the provider's date X.** They would sit one session later than the daily snapshots of the same list and could collide with the first daily snapshot on the unique `(InstrumentCode, ObservedOn)`. Kept as `ProviderDate` only.
3. **One request per calendar day.** Simple, but 45 requests per share instead of 16 – 31, a third of them for days without a session.
4. **A trading calendar from the stored daily prices** to ask each session once. Needs another data source in this module and still one request per session; the walk needs none.
5. **Several requests at a time.** Faster, but the provider is unofficial and one earlier TSETMC host blocked a server IP. One request at a time with a pause.
6. **Run it as a script outside the product.** No lease, no resume, no record of what was read. Rejected.

## Risks

- **The provider blocks or slows the server** after thousands of requests. Mitigation: the pause, one request at a time, abort after failures in a row, «ادامه» later, a start in the evening. A first run for one symbol and then 45 days shows the behaviour before a deeper run.
- **Wrong date convention for some days** (holidays, older periods). Mitigation: the 400-day limit, `ProviderDate` kept, and a check on stored data: for the newest days the backfilled chain must join the daily snapshots without a duplicate or a gap (acceptance criterion with real data, by the owner).
- **Name spelling changes in old lists** create false exits and entries (181's known risk); more history shows more of them. Not solved here.
- **Removing a stored snapshot at the junction.** Only a snapshot whose content equals the backfilled list of an earlier day is removed, in the same transaction; covered by tests.
- **Long run across deploys.** The cursor and the re-queue; the attempt limit stops a run that kills its worker.
- **Table growth** for deep runs (table above). 45 and 90 days are small; 365 days needs the owner's decision.

## Out of Scope

- History older than 400 days and the older date conventions.
- Automatic backfill for a newly listed share (the admin runs it for one symbol).
- Correcting daily snapshots with the dated service.
- Any change to Feature 182 beyond the one line above.

## Open Questions (in `specs/open-questions.md`)

| Id | Question | Proposal |
|---|---|---|
| OQ-344 | How far back, and who starts it? | Admin only, by hand; 45 days by default, choices 90, 180, 365; never more than 400 days. |
| OQ-345 | Is "the list dated X is the list after the trades of the list date before it" right for the last 400 days, including holidays? | Yes for 2024-12 to 2026-12 (probes above); the owner confirms, and the join with the daily snapshots is checked on real data. |
| OQ-346 | The oldest stored snapshot equals the newest backfilled list. | Remove the stored one, keep the earlier date. Alternative: keep both and let readers skip equal neighbours. |
| OQ-347 | When may a backfill run? | Any time; daily runs come first; the page advises the evening. Alternative: outside market hours only. |
