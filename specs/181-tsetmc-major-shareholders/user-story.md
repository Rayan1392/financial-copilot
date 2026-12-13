# User Story: TSETMC Major Shareholders Sync («سهامداران عمده»)

## Feature Folder

`181-tsetmc-major-shareholders`

## Layers / Area

Layers: backend · database · frontend · ops
Area: FinancialData · Administration

## Priority

P2

## Complexity

M

## Depends On

None (uses the `TradingInstruments` catalog that the TSETMC web service sync already fills; Feature 177 is not required).

## References

- `specs/181-tsetmc-major-shareholders/design-proposal.md` (approved at Gate A on 2026-12-03, with the schedule amendment)
- Old implementation: `C:\Source\AAICCOFetchData\PersisteAndProvideLibrary\PersistAndProvideMainShareHolders.cs`, `CommonObjects\DTO\MainShareHolder.cs`, `AAICCO.BackgroundServices\Startup.cs` (`MainShareHolderJobs`)
- `docs/domain-glossary.md` — new terms: major shareholder, shareholding snapshot, holder change, shareholder sync run
- `docs/tsetmc-webservice-datasource.md` — TSETMC hosts, Tehran-time schedule conventions
- Data model: `FinancialIngestionDbContext`, `TradingInstrumentRow` (`InstrumentCode`, `InstrumentIsin`, `Symbol`, `IsActive`)
- Patterns: `TsetmcMarketWatchOptions` (public TSETMC client options), `TsetmcPollingWorker` (IRST schedule), `AdminMarketPricesController` (DataAdmin endpoints), `EfCoreFundShareInstruments` (ordinary share = ISIN `IRO…`), `PersianSymbolNormalizer`, `FundInstrumentPicker` (admin symbol search)
- Open questions: OQ-327 – OQ-332 (answered)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a data admin,
I want the major shareholders (1% or more) of every listed share to be read from TSETMC automatically after each trading day, and on demand for all shares or one share,
so that Sapio keeps a dated history of who holds each company and what changed, ready for later answers and alerts.

## Business Context

The old AAICCO system read this list every day with a Hangfire job. Sapio has no shareholder data. A change-only history (who entered, left, bought, sold) is the base for later chat answers («سهامداران عمده فولاد») and alerts; those are not in this spec.

## Scope

- Reading `GetInstrumentShareHolderLast/{insCode}` for every active ordinary share (ISIN `IRO1`, `IRO3`, `IRO5` or `IRO7`, one per instrument code) — OQ-327.
- A publication check on the dated endpoint `/api/Shareholder/{insCode}/{yyyyMMdd}` before scheduled runs.
- Change-only snapshots with holder-level rows and a run history.
- Scheduled attempts (Tehran): Saturday – Tuesday 19:00; Wednesday 22:00, Thursday 00:00, Thursday 08:00, Thursday 20:00, Friday 20:00 — a run happens at an attempt only when new data is published (OQ-330 as amended).
- Manual runs from the admin panel: all symbols (queued, run by the worker) or one symbol (run in the request).
- Admin page «سهامداران عمده» under «مدیریت داده» → «منابع داده».

## Out Of Scope

- Chat answers, alerts, Telegram posts about holders (→ `specs/backlog.md`).
- Backfill of earlier dates from the dated endpoint (→ backlog).
- Funds, rights, bonds (OQ-327).
- Linking holder names to companies or funds in the catalog.

## Functional Requirements

1. **Instrument scope.** An all-symbols run reads the active `TradingInstruments` rows whose ISIN is an ordinary share — 12 characters starting with `IRO1`, `IRO3`, `IRO5` or `IRO7` (checked against the TSETMC market watch on 2026-12-03: `IRO9`, `IROA`, `IROB` and `IROF` are options, `IRO4` and `IRO6` other instrument types) — one row per instrument code, ordered by symbol. A single-symbol run accepts only such an instrument (404 otherwise).
2. **Reading.** One `GET` per instrument to `GetInstrumentShareHolderLast/{insCode}`; timeout `RequestTimeoutSeconds`; at most `MaxRetries` retries with jittered back-off on timeout, 5xx or 429 only; a pause of `DelayBetweenRequestsMilliseconds` between instruments; responses above 1 MB or not matching the expected shape are failures for that instrument.
3. **Normalization.** Holder names are kept raw and with a normalized key (Arabic `ي`/`ك` → `ی`/`ک`, ZWNJ and repeated spaces folded, trimmed). Rows with the same key are merged by summing shares and percent (OQ-328), except «شخص حقیقی» rows, which are different people and stay apart (BUG-149). Rows with no name, shares ≤ 0 or percent outside (0, 100] are dropped and counted.
4. **Validation.** A list whose total percent exceeds 100.5 is refused for that instrument (nothing stored; counted as `Refused`, apart from failed reads, and it does not count toward the consecutive-failure limit).
5. **Change detection and dating (owner, Gate B).** The `Last` service carries no date, so a snapshot is dated with the Tehran date of the read (`ObservedOn`). A list is compared with the instrument's latest stored snapshot of an earlier day by a fingerprint of sorted (key, shares). Unchanged → nothing stored; changed or first → a new snapshot holding the **whole list of that day** (unchanged holders too), in one transaction. A second read on the same day replaces that day's snapshot when it differs from it, and removes it when it equals the earlier day's snapshot again.
6. **Empty response.** An empty list for an instrument whose latest snapshot has holders stores nothing and counts as `Empty` (OQ-329). An empty list with no stored snapshot stores nothing and counts as `Empty`.
7. **Publication check.** The check reads the dated endpoint for each configured probe instrument with the Tehran date of the attempt; the published date is the largest `dEven` returned. New data = the published date is later than the `PublishedFor` of the last completed all-symbols run (or no such run). The check fails only when every probe fails; then the attempt is recorded as `CheckFailed`.
8. **Scheduled attempts.** At each configured attempt (`ScheduleTehran`, default as in Scope), with `Enabled` and `ScheduleEnabled` on: run the publication check; new data → an all-symbols run that records the published date (`PublishedFor`) and the session it follows (`AfterSession`, the other date of the dated response); no new data → an attempt record `NoNewData` and nothing else. Each attempt runs at most once (recorded by its slot time). After a restart, the most recent missed attempt of the last 6 hours runs once.
9. **Run rules.** One instrument's failure never stops a run. After `MaxConsecutiveFailures` failed instruments in a row the run stops as `Aborted`; what it stored stays. Only one all-symbols run at a time (a lease on the run row, renewed while running; an expired lease lets the next worker take over and mark the old run `Abandoned`).
10. **Manual all-symbols run.** Queued by the API, picked up by the worker within 15 s, no publication check; the run's `PublishedFor` / `AfterSession` come from the dated reads of the probe instruments, as in requirement 7 (null if none answers); snapshots are dated as in requirement 5.
11. **Manual single-symbol run.** Runs inside the API request: one `Last` read, comparison and storage; returns the outcome, the holders and the changes against the previous snapshot. Recorded as a run.
12. **Holder changes.** For two snapshots of one instrument: `Entered` (new key), `Left` (key gone), `Increased` / `Decreased` (shares changed), `Unchanged`.
13. **Switches.** `TsetmcShareholders:Enabled` off → no request at all, scheduled or manual (API 409). `ScheduleEnabled` off → no scheduled attempts; manual runs still work.

## Data / Schema

`FinancialIngestionDbContext`, migration `Feature181MajorShareholders`:

- `MajorShareholderSnapshots`: `Id` (uuid), `TradingInstrumentId` (uuid, FK `TradingInstruments`), `InstrumentCode` (bigint), `ObservedOn` (date, Tehran date of the read), `FetchedAt` (timestamptz), `Fingerprint` (text, 64), `HolderCount` (int), `TotalPercent` (numeric(7,3)), `SyncRunId` (uuid). Unique `(InstrumentCode, ObservedOn)`.
- `MajorShareholderHoldings`: `Id`, `SnapshotId` (FK, cascade), `HolderName` (text 300), `HolderNameKey` (text 300), `NumberOfShares` (numeric(24,0)), `Percent` (numeric(7,3)). Index `(SnapshotId)`, `(HolderNameKey)`.
- `MajorShareholderSyncRuns`: `Id`, `Trigger` (Scheduled/Manual), `Scope` (AllSymbols/SingleSymbol), `InstrumentCode` (null), `SlotAt` (timestamptz of the Tehran slot, null; unique when not null), `RequestedBy` (text), `Status` (Queued/Running/Completed/Aborted/Abandoned/Failed/NoNewData/CheckFailed), `PublishedFor` (date, null), `AfterSession` (date, null), `Planned`, `Processed`, `Changed`, `Unchanged`, `Empty`, `Failed`, `Refused`, `RowsDropped` (int), `RequestedAt`, `StartedAt`, `CompletedAt`, `LeaseOwner`, `LeaseExpiresAt`, `LastError` (text 2000). Index `(Status, RequestedAt)`; partial unique index on `Scope` where `Scope = 'AllSymbols'` and `Status` is `Queued` or `Running` (one active all-symbols run).

Growth: first run ≈ 700 snapshots / ≈ 6k holdings; afterwards only changed instruments. Run rows: ≈ 10 a week; no cleanup in v1.

## API

Policy `DataAdmin` (`data.sync.manage`), route prefix `api/v1/admin/tsetmc/shareholders`.

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| POST | `/sync` | `{}` | 202 run (queued) · 200 the active run | 409 when `Enabled` is off |
| POST | `/sync` | `{ "instrumentCode": 463… }` | 200 `{ run, outcome, observedOn, holders[], changes[] }` | 404 not an active ordinary share; 503 provider failure (body says why); 409 switch off |
| GET | `/status` | — | `{ enabled, scheduleEnabled, scheduleTehran[], nextAttempt, lastPublishedFor, lastAfterSession, activeRun, recentRuns[20] }` | progress = processed / planned |
| GET | `/instruments?query=` | — | `[{ instrumentCode, symbol, name, isin }]` (at most 20; fewer than two letters → empty) | symbol search of the page (added in implementation) |
| GET | `/{instrumentCode}` | — | `{ instrumentCode, symbol, name, observedOn, fetchedAt, totalPercent, holders[], previousObservedOn, changes[], snapshotDates[] }` | 404 not an active ordinary share; no snapshot → `observedOn` null |

Instrument codes have up to 17 digits, beyond the integers a JavaScript number holds exactly: responses write them as JSON strings, and `/sync` accepts a string or a number.

## UI

Route `/admin/data/shareholders` (`admin_.data.shareholders.tsx`), menu item «سهامداران عمده» in group «منابع داده» of `data-management-shell.tsx`, behind `DataManagementGuard`.

- Status card: «دریافت خودکار: روشن / خاموش»، «آخرین داده: پس از معاملات …» (`AfterSession`, OQ-332), «تلاش بعدی: …».
- Button «دریافت برای همه نمادها» with a confirmation; while a run is active: progress «خوانده … · تغییر … · خطا …» (counts, no bar), refreshed every 5 s; the button is disabled.
- Symbol search (the page's own search on `/instruments`, because `FundInstrumentPicker` does not return the TSETMC instrument code) + «دریافت این نماد» → holder table (نام سهامدار، تعداد سهم، درصد) with badges «ورود»، «خروج»، «افزایش»، «کاهش» and the removed holders listed below; «مشاهده» shows the stored list without a new read.
- «اجراهای اخیر» table: زمان، نوع (خودکار/دستی)، دامنه (همه/نماد)، وضعیت، تغییر/بدون تغییر/خالی/خطا، پیام خطا.
- Persian copy follows `docs/ui-copy-glossary-fa.md`; numbers with Persian digits and thousands separators; RTL.

## Non-Functional Requirements

- Typed `HttpClient` with explicit timeouts; no infinite waits; cancellation honoured between instruments and on shutdown (a stopped run is `Abandoned` on the next start, not left `Running`).
- Validation of every response before storage (shape, size, values); provider text never logged in full (first 200 characters on parse failure).
- Logging: one structured line per run (status, counts, duration, `PublishedFor`), one per attempt outcome, a warning per failed instrument with code and reason; no per-instrument information lines.
- Config validated at startup (`ValidateOnStart`): HTTPS base URL ending in `/`, timeout 1–60 s, delay ≥ 100 ms, retries 0–3, consecutive failures ≥ 5, valid `Day HH:mm` slots, at least one probe instrument code.
- Domain and use case tests run without network or database.

## Acceptance Criteria

- [x] AC-01 With both switches on, the worker runs the publication check at each configured attempt (Tehran time) and starts an all-symbols run only when the published date is later than the last completed run's; otherwise it records `NoNewData` (unit tests with `FakeTimeProvider`).
- [x] AC-02 The Wednesday chain: no new data at Wednesday 22:00 → attempts at Thursday 00:00, 08:00, 20:00 and Friday 20:00; once one of them ran, the later ones record `NoNewData` (unit test).
- [x] AC-03 An unchanged list stores nothing; a changed list stores one snapshot with its holdings; an empty list after a non-empty snapshot stores nothing and counts `Empty` (unit + PostgreSQL integration tests).
- [x] AC-04 Names with `ي`/`ك` and extra spaces match the same holder written with `ی`/`ک`; duplicate keys are merged (unit tests).
- [x] AC-05 One failing instrument does not stop the run; `MaxConsecutiveFailures` in a row stop it as `Aborted` with the stored snapshots kept (unit tests).
- [x] AC-06 A second all-symbols request while one runs returns the running run; an expired lease is taken over and the old run marked `Abandoned` (integration test).
- [x] AC-07 `POST /sync` with an instrument code returns the holders and changes of that symbol; a non-share code returns 404; switch off returns 409 (HTTP integration tests).
- [x] AC-08 The admin page starts an all-symbols run, shows its progress and the recent runs, and shows one symbol's holders with change badges (frontend tests).
- [x] AC-09 The adapter parses the 2026-12-03 فولاد fixtures (Last and dated) and treats timeout, 403, malformed JSON and an oversized body as instrument failures without retrying 403/malformed (unit tests with a fake handler).
- [ ] AC-10 Owner check on production after release: the server reaches `cdn.tsetmc.com` (both outbound IPs), a manual run for one symbol and one for all symbols complete, and the first scheduled attempt is recorded.

## Assumptions

- The newest `dEven` of the dated endpoint moves forward when TSETMC publishes the lists after a session (verified on 2026-12-03 for 25/11, 29/11 and 02/12; meaning confirmed by the owner, OQ-332).
- The `Last` endpoint returns the newest published list (verified on two instruments on 2026-12-03).
- `cdn.tsetmc.com` needs no credentials and answered from the development machine; production reachability is AC-10.
- Default probe instruments: فولاد `46348559193224090`, فملی `35425587644337450`, شستا `2400322364771558` (ISINs `IRO1FOLD0009`, `IRO1MSMI0000`, `IRO1TAMN0006`, checked on TSETMC `GetInstrumentInfo` on 2026-12-03).
