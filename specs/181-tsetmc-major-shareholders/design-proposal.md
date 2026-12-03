# Design Proposal: TSETMC Major Shareholders Sync («سهامداران عمده»)

Status: Gate A: Approved by Kamran on 2026-12-03, with the proposals of OQ-327 – OQ-331 and the schedule amendment below

## Gate A Record (2026-12-03)

- Approved as proposed, with OQ-327 – OQ-331 as proposed, **except the schedule (OQ-330)**, amended by the owner:
  Wednesday trades are published later, so the Wednesday run is at **22:00**; when there is no new data, try again **2 hours later** (Thursday 00:00), then **Thursday 08:00**, then **Thursday 20:00**, then **Friday 20:00**. Saturday – Tuesday stay at 19:00.
- "New data" needs a date the "Last" endpoint does not carry. Follow-up probe the same day (Thursday 2026-12-03, before the Gate B plan):
  - `GET /api/Shareholder/{insCode}/{yyyyMMdd}` returns two lists: the last session on or before the requested date and the **next session** (requested 20261202 → `dEven` 20261202 and 20261205; 20261125 → 20261125 and 20261128; 20261129 → 20261129 and 20261130). 20261205 is Saturday, a day not yet traded: TSETMC dates the list after a session's trades with the next session.
  - The "Last" list equals the newest dated list (instrument 7745894403636165: "Last" = the 20261205 list, which differs from the 20261202 list).
  - So the newest published date (largest `dEven`) tells whether new data is out: it moved past Wednesday 20261202 once Wednesday's list was published.
- Planned in the implementation plan (no change to the approved data source or scope): before a scheduled run, a cheap **publication check** on a few configured probe instruments reads the dated endpoint; the full run starts only when the newest published date is later than the one the last completed run stored. The snapshots keep that date (`PublishedFor`). Manual runs skip the check. OQ-332 asks the owner to confirm the meaning of the date.
- **Gate B (2026-12-03), owner clarification:** OQ-332 reading confirmed. Snapshots are dated with the Tehran date of the read (the `Last` service has no date), and a changed list is stored whole for that day; the provider dates stay on the run record only.

## Feature Folder

`181-tsetmc-major-shareholders`

## Layers / Area

Layers: backend · database · frontend (admin) · ops
Area: FinancialData · Administration

## Priority / Complexity

P2 (owner to confirm) · M

## Depends On

- 177-tsetmc-market-watch-feed (instrument catalog `TradingInstruments`, `TotalShares`) — catalog only, no switch needed
- 055 data operations redesign («عملیات داده» menu, released)

## Goal

Store the major shareholders (holders with 1% or more, as TSETMC publishes them) of every listed share:

- automatically once a day at 19:00 Tehran for all symbols;
- by hand from the admin panel, for all symbols or for one chosen symbol.

Keep a history: a new snapshot is stored only when a symbol's holder list changed, so later features (chat answers, alerts on a holder entering or leaving) can read "who entered, who left, who bought, who sold". Those later features are out of scope here.

## Discovery

### The old implementation (AAICCOFetchData)

- `PersisteAndProvideLibrary/PersistAndProvideMainShareHolders.cs` — the job body. It loads the instrument list from the stored procedure `Tse.SP_Instrument_SelectForMainShareHolders` (returns `InsCode` and the 12-letter code; the procedure's SQL is not in the repository), then for each instrument calls
  `GET https://cdn.tsetmc.com/api/Shareholder/GetInstrumentShareHolderLast/{insCode}`
  and writes every row with `Tse.SP_Persist_ShareHolder` (SQL not in the repository either).
- `CommonObjects/DTO/MainShareHolder.cs` — `ShareHolderResponse` / `ShareHolder` (fields `shareHolderID`, `shareHolderName`, `cIsin`, `dEven`, `numberOfShares`, `perOfShares`, `change`, `changeAmount`, `shareHolderShareID`).
- Scheduling: Hangfire recurring job `MainShareHolderJobs` → `HangfireServices.ExecuteMainShareHolder`, cron `CronMainShareHolderJobs` (`50 17 * * *` in `App.config`; code default `30 16 * * *`); manual run is menu item 14 of the console host.
- Weaknesses not to copy: a new `HttpClient` per call with no timeout (`.Result`, blocking), no pacing, no retry or circuit breaker, a failed call returns `null` and is only written to the console, every row is written every day (no change detection), `shareHolderID` is overwritten with `insCode`, no Arabic/Persian letter normalization, `OffDays`/`StartTime` in the class are not used by the manual path.

### The provider (probed 2026-12-03 from the development machine, no credentials)

- `GET https://cdn.tsetmc.com/api/Shareholder/GetInstrumentShareHolderLast/46348559193224090` (فولاد) → `{"shareHolder":[…12 rows…]}`, total 46.51%.
  In this endpoint `shareHolderID = 0`, `dEven = 0` (no date), `change = 1`, `changeAmount = 0` on every row.
- `GET https://cdn.tsetmc.com/api/Shareholder/46348559193224090/20261201` → `{"shareShareholder":[…24 rows…]}`: two dates (20261201 and 20261202), each with `dEven` set; the same values as "Last".
- `shareHolderShareID` differs between the two endpoints and between dates (1534099 vs 28315558 for the same holder): it is a row id, **not** a holder identity. The holder is identified only by its name.
- Names use Arabic letters (`ي`, `ك`) and irregular spacing («موسسه صندوق بازنشستگي  ،وظيفه»).
- The JSON field `change`/`changeAmount` carried no information in the samples; the change is computed by us from two snapshots.

### financial-copilot today

- Instrument catalog: `TradingInstrumentRow` (`InstrumentCode` = TSETMC `insCode`, `InstrumentIsin`, `Symbol`, `IsActive`, `TotalShares`) in `FinancialIngestionDbContext` (PostgreSQL).
- "Ordinary share" in the repository = ISIN starting with `IRO` (`EfCoreFundShareInstruments`, Feature 180).
- No client for `cdn.tsetmc.com` exists. TSETMC HTTP clients: SOAP web service (`TsetmcWebServiceClient`, credentials) and the public market watch (`TsetmcMarketWatchOptions`, `old.tsetmc.com`, off by default, explicit timeouts and response-size limit) — the model for a new public client.
- Scheduling: workers are `BackgroundService`s with Tehran-time windows and switches (`TsetmcPollingWorker`: IRST = UTC+03:30, end-of-day at 17:00/20:00, switches off by default). No Hangfire.
- Manual runs: `AdminMarketPricesController` `POST tsetmc/adjprice/sync` runs in the API request (short work); long work is queued (RabbitMQ data-sync, monthly backfill batches) or runs through a coordinator with run history (`nadpcoapi/scheduled-sync/run` + `/status` + `/runs`).
- Name normalization: `PersianSymbolNormalizer` (Domain) exists; holder names need the same letter folding.
- Admin UI: «مدیریت داده» shell (`data-management-shell.tsx`) with groups «منابع داده», «ورود دستی», «پایش»; permission `data.sync.manage`.

## Proposed Design

### Ubiquitous language (Bounded Context: FinancialData)

| Term | Meaning |
|---|---|
| سهامدار عمده / Major shareholder | A holder TSETMC lists for a share (1% or more). |
| Shareholding snapshot | The full list of major shareholders of one instrument as read on one Tehran date. |
| Holder change | Entered, Left, Increased, Decreased — computed between two snapshots of one instrument. |
| Shareholder sync run | One execution (scheduled or manual, all symbols or one) with its counts and outcome. |

### Domain (`FinancialCopilot.Domain/Financial/Shareholders/`)

- `ShareholderName` (value object): raw name + normalized key (Arabic → Persian letters, collapse spaces/ZWNJ, trim). Equality by normalized key.
- `MajorShareholding` (value object): name, number of shares (> 0), percent (0 < p ≤ 100).
- `ShareholdingSnapshot`: instrument code, observed date, holdings. Invariants: no duplicate normalized name (duplicates merged by summing? → OQ-B), total percent ≤ 100.5 (rounding tolerance); a content fingerprint built from sorted (normalized name, shares).
- `ShareholdingComparison.Compare(previous, current)` → list of holder changes (Entered/Left/Increased/Decreased/Unchanged). Pure, unit-tested.
- `ShareholdingAcceptance` rule: an empty list when the previous snapshot was not empty is **not** accepted as "everybody left" (outcome `EmptyResponse`, nothing stored) — see OQ-C.

### Application (`FinancialCopilot.Application/FinancialData/Shareholders/`)

- Port `IMajorShareholdersSource` → `GetLatestAsync(insCode, ct)` returning provider-neutral rows or a typed failure (Timeout, HttpStatus, Malformed, Empty).
- Port `IShareholdingSnapshotStore` (latest snapshot per instrument, append snapshot, run records).
- Use case `SyncMajorShareholders`:
  - Request: `Trigger` (Scheduled | Manual), `Scope` (AllSymbols | SingleSymbol + instrument code), actor.
  - For each instrument: read → validate → compare with latest stored snapshot → store only when the fingerprint changed → count outcome (Changed, Unchanged, Empty, Failed, Skipped).
  - One instrument's failure never stops the run; after `MaxConsecutiveFailures` (default 20) the run stops as `Aborted` (provider down or IP blocked) and keeps what it stored.
  - Only one all-symbols run at a time (DB lease on the run row); a second request returns the running run.
- Query `GetShareholderSyncStatus` (switches, next scheduled time, active run with progress, recent runs) and `GetInstrumentShareholders(insCode)` (latest snapshot + changes against the previous one) for the admin page.

### Infrastructure

- `TsetmcShareholderCdnClient` (typed `HttpClient`, `BaseUrl` `https://cdn.tsetmc.com/api/`): per-request timeout (10 s), at most 2 retries with jittered backoff on timeout/5xx/429 only, no retry on 4xx/malformed JSON, response-size cap (1 MB), browser-like `User-Agent`, pacing delay between instruments (default 300 ms → ~700 shares in about 5–8 minutes). Maps JSON → application rows; no JSON types leave the adapter.
- PostgreSQL tables in `FinancialIngestionDbContext` (one EF migration):
  - `MajorShareholderSnapshots` — `Id`, `TradingInstrumentId`, `InstrumentCode`, `ObservedOn` (Tehran date), `FetchedAt`, `Fingerprint`, `HolderCount`, `TotalPercent`, `SyncRunId`. Unique `(InstrumentCode, ObservedOn)`; index `(InstrumentCode, ObservedOn DESC)`.
  - `MajorShareholderHoldings` — `SnapshotId`, `HolderName` (raw), `HolderNameKey` (normalized), `NumberOfShares` (numeric), `Percent` (numeric(7,3)). Index `(HolderNameKey)` for the later "which companies does holder X own" question.
  - `MajorShareholderSyncRuns` — `Id`, `Trigger`, `Scope`, `InstrumentCode?`, `RequestedBy`, `Status` (Queued/Running/Completed/Aborted/Failed), `Planned`, `Processed`, `Changed`, `Unchanged`, `Empty`, `Failed`, `RequestedAt`, `StartedAt`, `CompletedAt`, `LastError`, `LeaseExpiresAt`.
  - Size: a change-only history; first run ~700 snapshots × ~8 rows ≈ 6k rows, then only changed symbols per day.
- Instrument scope (all symbols): active `TradingInstruments` with ISIN starting `IRO` (ordinary shares of the exchange and Fara Bourse), one row per ISIN — see OQ-A.

### Worker (`FinancialCopilot.Worker/MajorShareholdersSyncWorker.cs`)

- Every 15 s: picks up a `Queued` run (manual all-symbols requests) and runs it.
- Daily: at `DailyRunTehran` (default 19:00, IRST) on `RunDays` (OQ-D), queues and runs a `Scheduled` all-symbols run once per Tehran date (missed run after a restart is run once if the worker starts before 23:59 the same day).
- Logs one structured line per run (counts, duration, aborted reason) and a warning for each failed instrument; no per-instrument info spam.

### API (`AdminShareholdersController`, permission `data.sync.manage`)

| Endpoint | Behaviour |
|---|---|
| `POST /api/v1/admin/tsetmc/shareholders/sync` `{ }` | Queues an all-symbols run → 202 with the run; 200 with the active run if one is already running; 409 when the switch is off. |
| `POST /api/v1/admin/tsetmc/shareholders/sync` `{ "instrumentCode": … }` | Runs one symbol inside the request (one call, ≤ ~30 s) → 200 with the outcome and the changes; 404 unknown/non-share instrument; 503 provider failure. Recorded as a run too. |
| `GET /api/v1/admin/tsetmc/shareholders/status` | Switches, next 19:00 run, active run progress, last 20 runs. |
| `GET /api/v1/admin/tsetmc/shareholders/{instrumentCode}` | Latest snapshot + changes vs the previous one + observed dates. |

### Admin UI (`/admin/data/shareholders`, «سهامداران عمده», group «منابع داده»)

- Status box: «دریافت خودکار: روشن/خاموش · هر روز ساعت ۱۹:۰۰ · آخرین اجرا …».
- «دریافت برای همه نمادها» (confirmation dialog) → progress bar (processed/planned, changed, failed) refreshed every 5 s while running.
- Symbol picker (existing symbol search) + «دریافت این نماد» → shows the holder table (name, shares, percent) and the change badges («ورود»، «خروج»، «افزایش»، «کاهش»).
- Recent runs table (time, trigger, scope, counts, status, error).

### Configuration (all off by default; exact keys for release)

```json
"TsetmcShareholders": {
  "Enabled": false,              // master switch: no request without it (manual included)
  "ScheduleEnabled": false,      // daily run
  "DailyRunTehran": "19:00",
  "RunDays": ["Saturday","Sunday","Monday","Tuesday","Wednesday"],
  "BaseUrl": "https://cdn.tsetmc.com/api/",
  "RequestTimeoutSeconds": 10,
  "DelayBetweenRequestsMilliseconds": 300,
  "MaxRetries": 2,
  "MaxConsecutiveFailures": 20
}
```

Environment keys: `TsetmcShareholders__Enabled`, `TsetmcShareholders__ScheduleEnabled` (API and worker read the same section; validated at startup).

## Tests (planned)

- Domain unit tests: name normalization (ي/ك, spaces), fingerprint stability, comparison (enter/leave/increase/decrease), empty-response rule, percent invariants.
- Use case tests with a fake source and in-memory store: unchanged → nothing stored; changed → one snapshot; one failure does not stop the run; consecutive failures abort; single-symbol scope; one active run.
- Adapter tests: JSON fixture from the 2026-12-03 probe (فولاد), timeout, 403, malformed JSON, oversized body.
- Worker schedule tests with `FakeTimeProvider` (19:00 IRST, run days, once per date, restart catch-up).
- PostgreSQL integration tests for the migration and unique keys; architecture tests stay green.
- Frontend tests for the page (start all, single symbol, progress, error).

## Alternatives considered

1. **Port the AAICCO code as is (write every row daily).** Rejected: grows ~6k rows a day with no information, no failure handling.
2. **Use the dated endpoint `/api/Shareholder/{insCode}/{date}`** for exact session dates and history backfill. Kept for later (backfill); the "Last" endpoint is what the old system used and is enough for a daily run.
3. **RabbitMQ data-sync queue (`ProviderDataset`)** for manual runs. Rejected for v1: that pipeline is shaped around NADPCO datasets and raw payloads; a small DB-backed run table gives progress and history with less coupling.
4. **Run all symbols inside the API request.** Rejected: 5–8 minutes per request, ties up the API and breaks on a proxy timeout.

## Risks

- `cdn.tsetmc.com` is unofficial and may change or block. The production server's IP must be checked first (an earlier TSETMC host returned 403 on one of the two server IPs). Mitigation: off by default, abort on consecutive failures, visible in the run list.
- Holder names change spelling between days → false "left/entered" pairs. Mitigation: normalized key; residual cases visible to the admin.
- Rate limiting by TSETMC. Mitigation: pacing, 429 back-off, single run at a time.

## Out of Scope (→ `specs/backlog.md` after approval)

- Chat answers («سهامداران عمده فولاد کیست؟»، «شستا در چه شرکت‌هایی سهامدار عمده است؟»).
- Alerts or Telegram posts when a major holder enters/leaves.
- History backfill from the dated endpoint.
- Holders of funds, rights and bonds.

## Open Questions (in `specs/open-questions.md`)

- **OQ-A (OQ-327)** Which instruments are "all symbols"? Proposal: active ordinary shares (ISIN `IRO…`) of the exchange and Fara Bourse. Alternatives: also funds (`IRT…`) / rights.
- **OQ-B (OQ-328)** Same holder name (after normalization) twice in one list — not seen in the فولاد sample, not yet checked across all symbols: proposal — merge by summing shares and percent.
- **OQ-C (OQ-329)** Empty response for a symbol that had holders: proposal — keep the previous snapshot, count as `Empty`; an admin single-symbol run shows it. Alternative: accept as "no major holder".
- **OQ-D (OQ-330)** Run days for 19:00: proposal Saturday–Wednesday (trading days). Alternative: every day.
- **OQ-E (OQ-331)** Priority of this feature (P2 proposed).
