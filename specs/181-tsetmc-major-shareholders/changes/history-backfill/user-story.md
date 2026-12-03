# User Story: Major Shareholders History Backfill («دریافت فهرست‌های گذشته»)

## Feature Folder

`181-tsetmc-major-shareholders/changes/history-backfill`

## Layers / Area

Layers: backend · database · frontend · ops
Area: FinancialData · Administration

## Priority

P1

## Complexity

M

## Depends On

181-tsetmc-major-shareholders (done on `develop`)

## References

- `specs/181-tsetmc-major-shareholders/changes/history-backfill/design-proposal.md` (approved at Gate A on 2026-12-03) — the probe table of the dated service
- `specs/181-tsetmc-major-shareholders/user-story.md` — requirements 3 – 6 (normalization, validation, change detection, empty answer), 9 (run rules)
- `specs/182-major-shareholders-answers/user-story.md` — requirement 10 (display date), changed by one line here
- `docs/tsetmc-webservice-datasource.md` — the CDN endpoints and the date convention (section added by Feature 181)
- `docs/domain-glossary.md` — terms: shareholding snapshot, shareholder sync run; new: history backfill, provider date
- Domain: `ShareholderList`, `MajorShareholding`, `ShareholderSourceRow`, `ShareholdingStorageRule`, `StoredShareholdingSnapshot`, `ShareholderAttemptSchedule`
- Application: `IMajorShareholdersSource`, `IShareholdingSnapshotStore`, `IShareholderSyncRunStore`, `IShareholderInstrumentCatalog`, `MajorShareholdersSyncUseCase`, `ShareholderWorkerCycle`, `ShareholdersQueries`, `ShareholderSyncSettings` (`Lease`, `CatchUpWindow`)
- Infrastructure: `TsetmcShareholderCdnClient`, `TsetmcShareholdersOptions`, `MajorShareholderRows.cs` (rows, configurations, `ActiveAllSymbolsIndex`), `EfCoreShareholderStores`, `EfCoreShareholderSyncRunStore`, `FinancialIngestionDbContext`
- Worker / API / frontend: `MajorShareholdersSyncWorker`, `AdminShareholdersController`, `AdminShareholdersContracts`, `major-shareholders-page.tsx`, `shareholders-admin-client.ts`
- Open questions: OQ-344 – OQ-347 (answered at Gate A, as proposed)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a data admin,
I want to read the major-shareholder lists of earlier days from TSETMC once, for all shares or one share,
so that every share has its history of the last weeks and the answers about holder changes are useful from the first day.

## Business Context

The daily read of Feature 181 stores a list only from the day it starts. Feature 182 shows «آخرین تغییر» and the net change over 7, 30 and 90 days; without earlier lists most shares show «از … پایش می‌شود» for weeks. TSETMC's dated service returns the lists of earlier days (probed back to 2010), so the gap can be filled once.

## Scope

- Reading the dated service `Shareholder/{insCode}/{yyyyMMdd}` for a period of at most 400 days before today.
- Storing the lists of that period as snapshots on the same time line as the daily snapshots.
- A queued, resumable backfill run (all ordinary shares or one), started, stopped and resumed by the admin.
- A block on the admin page «سهامداران عمده».
- One line of Feature 182's requirement 10.

## Out Of Scope

- History older than 400 days; the older date conventions of TSETMC (→ `specs/backlog.md`).
- Automatic backfill of a newly listed share (→ backlog).
- Correcting daily snapshots with the dated service.

## Functional Requirements

### Reading one instrument

1. **Period.** `from` = the Tehran date of the request − `days`. `until` = the `ObservedOn` of the instrument's oldest stored snapshot, or the Tehran date at which the instrument is processed when it has none. When `from` ≥ `until` the instrument needs no request and counts as `Unchanged`.
2. **Dated read.** `IMajorShareholdersSource.GetDatedListsAsync(insCode, date)` returns the lists of the answer, each with its provider date (`dEven`) and its rows, in date order; an answer without rows is an empty result, not a failure. Limits, retries and failure rules are those of the existing dated call.
3. **The walk** (`ShareholderHistoryWalk`, pure):
   - the first request asks for `from`;
   - every list whose date is later than the newest date seen is added in date order;
   - the next request asks for the day after the newest date seen;
   - an empty answer before any list was seen: the next request asks 7 days later;
   - the walk ends when an answer adds no new date, when the newest date seen is ≥ `until`, or when the asked date is ≥ `until` with no list seen (outcome `Empty`);
   - the walk fails when it used more than (`until` − `from` in days) + 5 requests.
4. **Dating.** For two neighbouring list dates (P, X) of the walk, the list dated X is stored as a snapshot with `ObservedOn` = P and `ProviderDate` = X. The first list of the walk has no predecessor and is not stored. Only lists with P < `until` are stored.
5. **Lists.** Each list goes through `ShareholderList.From` (name key, merged duplicates, dropped rows). A list above `ShareholderList.MaximumTotalPercent` or left empty after dropping rows is skipped and counted as refused; its neighbours are then compared with each other.
6. **Change-only.** In time order, a list is kept only when its fingerprint differs from the list kept before it. The first list of the instrument is always kept.
7. **Junction.** When the instrument has stored snapshots and the newest kept list has the fingerprint of the oldest stored snapshot, that stored snapshot is removed (OQ-346).
8. **One write.** The kept snapshots of an instrument and the junction removal are written in one transaction with the backfill run's id as `SyncRunId`. A request failure, a failed walk or a write conflict stores nothing for that instrument (outcome `Failed`).

### The run

9. **Start.** `POST /backfill` with `days` (1 – `BackfillMaxDays`) and an optional `instrumentCode` queues a run with scope `Backfill`, trigger `Manual`, `BackfillFrom` = `from`. At most one backfill is queued or running; a second request returns the active one. `TsetmcShareholders:Enabled` off → 409. A code that is not an active ordinary share → 404.
10. **Order and cursor.** The worker processes the instruments in instrument-code order after `LastInstrumentCode`. After each instrument it saves the cursor, the counts and renews the lease; during a long walk the lease is renewed at least every 60 seconds. `Planned` is set when the run is first claimed.
11. **Pace.** One request at a time; `DelayBetweenRequestsMilliseconds` between any two requests of the run.
12. **Daily work first.** The worker cycle runs a queued all-symbols run, then the due scheduled moment, then the backfill. Before each instrument the backfill goes back to `Queued` (cursor kept, `Attempts` unchanged) when a scheduled moment is due and not yet recorded, or an all-symbols run is queued; it is claimed again on a later cycle.
13. **Restart.** A worker shutdown puts the run back to `Queued`. `AbandonExpiredAsync` puts a running backfill whose lease ran out back to `Queued` with `Attempts` + 1; when `Attempts` reaches 10 it becomes `Abandoned`. All-symbols and single-symbol runs keep their present rule.
14. **Failures.** A failed instrument does not stop the run. `MaxConsecutiveFailures` failed instruments in a row end it as `Aborted` with the reason; what was stored stays.
15. **Stop and resume.** `POST /backfill/{runId}/stop` sets a queued or running backfill to `Aborted` («متوقف شد»); the worker ends at its next save and does not overwrite the status. `POST /backfill/{runId}/resume` puts an `Aborted` or `Abandoned` backfill back to `Queued` with `Attempts` = 0 (409 for another status or when another backfill is active).
16. **Counts.** `Planned`, `Processed`, `Changed` (instruments that got at least one snapshot), `Unchanged`, `Empty`, `Failed`: instruments. `Refused`: skipped lists. `RowsDropped`: dropped rows. `SnapshotsStored`: stored snapshots.
17. **No effect on the schedule.** A backfill run stores no `PublishedFor` / `AfterSession`; `GetLastCompletedPublicationAsync` and the one-active-all-symbols rule do not see it. `ClaimQueuedAsync` claims all-symbols runs only.
18. **Again.** A new backfill of the same or a smaller depth reads only instruments that do not yet reach back to its `from` (failed, skipped or newly listed ones).

### Feature 182

19. In `specs/182-major-shareholders-answers/user-story.md` requirement 10: a snapshot with a `ProviderDate` is shown as «پس از معاملات {ObservedOn}».

## Data / Schema

`FinancialIngestionDbContext`, migration `Feature181ShareholderBackfill` (no data change):

- `MajorShareholderSnapshots`: `ProviderDate` (date, null).
- `MajorShareholderSyncRuns`: `BackfillFrom` (date, null), `LastInstrumentCode` (bigint, null), `Attempts` (int, not null, default 0), `SnapshotsStored` (int, not null, default 0).
- Unique partial index `IX_MajorShareholderSyncRuns_ActiveBackfill` on `Scope` where `"Scope" = 'Backfill' AND "Status" IN ('Queued', 'Running')`.
- `Scope` gains the value `Backfill` (the column is text 16).

Growth: at most one snapshot per share and session of the period (45 days: about 21,000 snapshots and 170,000 holder rows when every session changed; in practice fewer).

## API

Policy `DataAdmin`, prefix `api/v1/admin/tsetmc/shareholders`.

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| POST | `/backfill` | `{ "days": 45, "instrumentCode": null }` | 202 the queued run · 200 the active backfill | 400 `days` out of range · 404 not an ordinary share · 409 switch off |
| POST | `/backfill/{runId}/stop` | — | 200 the run | 404 unknown or not a backfill · 409 already finished |
| POST | `/backfill/{runId}/resume` | — | 202 the run | 404 · 409 not `Aborted` / `Abandoned`, or another backfill active |
| GET | `/status` (existing) | — | adds `backfill` (the active or latest backfill run: `from`, `instrumentCode`, status, counts, `snapshotsStored`, `attempts`, times, `lastError`), `ordinaryShares`, `delayBetweenRequestsMilliseconds`, `backfillMaxDays` | |

Every start, stop and resume writes the audit log line the existing endpoints write, with the actor.

## UI

`major-shareholders-page.tsx`, a block «دریافت فهرست‌های گذشته» under the all-symbols block:

- Depth: «۴۵ روز (حدود ۳۰ روز معاملاتی)» (default), «۹۰ روز», «۱۸۰ روز», «۳۶۵ روز».
- Estimate for the chosen depth, from `ordinaryShares` and the pause: «حدود … تا … هزار درخواست · … تا … ساعت», and the notes «اجراهای روزانه مقدم‌اند و این کار برای آن‌ها مکث می‌کند» and «بهتر است عصر شروع شود».
- «شروع دریافت» with a confirmation that repeats the depth and the estimate.
- While a backfill is active (refreshed every 5 s): «… از … نماد · … فهرست ذخیره شد · … خطا», the status («در صف», «در حال اجرا», «مکث برای اجرای روزانه» when queued with progress), and «توقف».
- After the end: the outcome; for `Aborted` / `Abandoned` the reason and «ادامه».
- In the single-symbol block: «دریافت گذشتهٔ این نماد» with the same depth choice; the stored dates list of the symbol is refreshed when its run ends.
- Persian copy follows `docs/ui-copy-glossary-fa.md`; Jalali Tehran times as on the rest of the page; RTL.

## Non-Functional Requirements

- No infinite wait: every request has the client's time limit; the walk has a request budget; the run has the consecutive-failure limit and the attempt limit.
- Provider answers are validated before storage (shape, size, values, total); provider text is never logged in full.
- Logging: one structured line when a backfill starts, pauses, resumes and ends (status, counts, duration, `from`); a warning per failed instrument with code and reason; no line per request.
- Cancellation is honoured between requests.
- Configuration: `TsetmcShareholders:BackfillMaxDays` (default 400, validated 1 – 400 at startup). No new switch.
- Domain and application tests run without network or database.

## Acceptance Criteria

- [ ] AC-01 The walk reproduces the probe table: two dates, one date, a weekend, consecutive sessions, the newest list, an empty start with 7-day steps; no list date is skipped or stored twice; the budget ends a walk that does not advance (unit tests with fixtures).
- [ ] AC-02 Lists are dated `ObservedOn` = P with `ProviderDate` = X; the first list is not stored; lists with P ≥ `until` are not stored (unit tests).
- [ ] AC-03 Change-only reduction, refused lists skipped, junction removal when the fingerprints are equal and none when they differ, a second deeper backfill joining the first, `from` ≥ `until` without a request (unit tests).
- [ ] AC-04 An instrument is stored whole or not at all; a failed instrument does not stop the run; `MaxConsecutiveFailures` in a row abort it (unit tests with a fake source).
- [ ] AC-05 The run continues after its cursor when claimed again; it pauses for a due scheduled moment and for a queued all-symbols run without losing progress; a stop ends it as `Aborted` (unit tests).
- [ ] AC-06 A running backfill with an expired lease is queued again with `Attempts` + 1 and abandoned at 10; all-symbols runs are still abandoned as before; only one backfill is active; the history write with the junction is one transaction (PostgreSQL integration tests).
- [ ] AC-07 The migration applies to a database with Feature 181's tables and data; `has-pending-model-changes` is clean.
- [ ] AC-08 The three routes answer as in the API table, need `data.sync.manage`, and `/status` carries the backfill fields (HTTP integration tests).
- [ ] AC-09 The adapter parses the dated fixtures of 2026-12-03 into lists with their dates and treats failures as the existing calls do (unit tests with a fake handler).
- [ ] AC-10 The page block shows the estimate, starts, shows progress, pause, stop and resume, and the single-symbol action (frontend tests).
- [ ] AC-11 The scheduled daily run and the publication check behave as before with a backfill queued, running or finished (existing Feature 181 tests stay green; one new test for a completed backfill run before a scheduled moment).
- [ ] AC-12 Owner check on production: a 45-day backfill of one symbol (فولاد) stores lists that match TSETMC's site for three chosen days, and its newest backfilled list joins the first daily snapshot without two equal neighbours (query in `docs/sql-queries`).
- [ ] AC-13 Owner check on production: a 45-day backfill of all symbols ends `Completed`; the count of shares with two equal neighbouring snapshots is zero; the daily run of that evening is recorded as usual.

## Assumptions

- For the last 400 days the list dated X follows the trades of the list date before it (OQ-345; probes for 2024-12 – 2026-12). AC-12 checks it on real data; `ProviderDate` allows re-dating without a new read.
- TSETMC serves the dated service to the production server at the pace of the daily run for some hours (Feature 181's AC-10 covers reachability; the first all-symbols backfill is watched by the owner).
- The daily read stores a list on the Tehran day of its session or the day after (Wednesday's list read on Thursday); the junction rule handles both.
