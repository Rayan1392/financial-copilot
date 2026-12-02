# Tasks: TSETMC market watch feed — slice 1 (client, shadow comparison, share count)

Status: Gate B: Approved by the owner on 2026-12-01 («Gate B  مورد تایید است»)

## Feature Folder

`177-tsetmc-market-watch-feed`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`, "Recording Approval").
- [x] The features in `Depends On` are done (054, 167, 169 are released).
- [x] Read `user-story.md`, the references it lists, and `docs/tsetmc-webservice-datasource.md`.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-274 to OQ-277 are answered).

## Expected files

| Area | Files |
|---|---|
| Application | `FinancialData/Ingestion/MarketWatchContracts.cs` (ports: `IMarketWatchSession`, `IMarketWatchShadowComparer`, `IInstrumentShareCountWriter`; result records) |
| Infrastructure, provider | `Financial/Providers/Tsetmc/MarketWatch/`: `TsetmcMarketWatchOptions.cs`, `ITsetmcMarketWatchClient.cs`, `TsetmcMarketWatchClient.cs`, `TsetmcMarketWatchParser.cs`, `TsetmcMarketWatchModels.cs` |
| Infrastructure, ingestion | `Financial/Ingestion/Tsetmc/MarketWatch/`: `MarketWatchSession.cs` (cursor), `MarketWatchShadowComparer.cs`, `InstrumentShareCountWriter.cs`; one added log-only check in `TsetmcDirectFeedSyncService.SynchronizeInstrumentsAsync` |
| Persistence | `FinancialIngestionRows.cs` (two columns, one row class), `FinancialIngestionConfigurations.cs`, `FinancialIngestionDbContext.cs`, one migration `Feature177MarketWatch` |
| Worker | `TsetmcMarketWatchWorker.cs`, `Program.cs`, `appsettings.json` |
| Wiring | `Infrastructure/ServiceCollectionExtensions.cs` |
| Tests | `tests/FinancialCopilot.UnitTests/TsetmcMarketWatch177Tests.cs`, `TsetmcMarketWatch177WorkerTests.cs`; `tests/FinancialCopilot.IntegrationTests/TsetmcMarketWatch177PostgreSqlTests.cs` |
| Docs | `docs/tsetmc-webservice-datasource.md`, `docs/domain-glossary.md`, `docs/sql-queries/177-market-watch-shadow.sql`, `CHANGELOG.md`, `specs/README.md` |

## Implementation Tasks

### 1. Options and client

- [x] 1.1 `TsetmcMarketWatchOptions` (`TsetmcMarketWatch` section): `Enabled`, `ShadowEnabled`, `TotalSharesEnabled`, `BaseUrl`,
  `PollIntervalSeconds` 10, `FullReadIntervalSeconds` 600, `ReinitAfterSeconds` 120, `ShadowCompareIntervalSeconds` 60,
  `MinimumFullReadInstruments` 2000, `MaxResponseBytes`, timeouts. Start-up validation: intervals ≥ 10 s, absolute HTTPS base URL,
  `ShadowEnabled`/`TotalSharesEnabled` need `Enabled`.
- [x] 1.2 Parser with its models; whole-answer refusal and per-row skip counts as in requirement 2.
- [x] 1.3 HTTP client: typed `HttpClient`, automatic decompression, per-call timeout, size cap while reading the stream, no cookie
  container, no retry handler.
- [x] 1.4 Translation of parsed rows to `TsetmcIntradayTradeRecord`, `TsetmcBestLimitRecord`, `TsetmcPriceBandRecord` (used by the
  comparer now, by slices 2 and 3 for writing).

### 2. Session cursor

- [x] 2.1 `MarketWatchSession` (singleton): state and the decision "full or delta", rounding of `h` and `r`, forward-only cursor.
- [x] 2.2 Trading-date check after a full read; refusal when the one-instrument answer disagrees on `heven`; "not today" stops the day.

### 3. Share count

- [x] 3.1 Columns `TotalShares`, `TotalSharesObservedAt` on `TradingInstrumentRow`.
- [x] 3.2 `InstrumentShareCountWriter`: rule of requirement 7, one `SaveChanges` per full read, change log line.
- [x] 3.3 Log-only comparison with `ZTitad` in the end-of-day instrument sync (requirement 8).

### 4. Shadow comparison

- [x] 4.1 `MarketWatchShadowComparisonRow`, configuration, `DbSet`.
- [x] 4.2 `MarketWatchShadowComparer`: prices, option book levels, price bands; counts and at most 20 samples; daily removal of rows
  older than 30 days.
- [x] 4.3 Migration `Feature177MarketWatch` (3.1 and 4.1 together); review of the generated SQL.

### 5. Worker and wiring

- [x] 5.1 `TsetmcMarketWatchWorker`: own loop and scopes, window of requirement 5, read → share count → comparison on its interval,
  every failure caught, logged and counted; sync state `Tsetmc_MarketWatch` stamped at start and end of a read.
- [x] 5.2 Registration in `ServiceCollectionExtensions` and `Program.cs`; `appsettings.json` section with everything off.

### 6. Documentation

- [x] 6.1 `docs/tsetmc-webservice-datasource.md`: new section "Market watch" with the field map, the cursor rules, switches and the
  runbook to turn shadow on and off.
- [x] 6.2 `docs/domain-glossary.md`: total shares (تعداد سهام) and what it is not (registered capital).
- [x] 6.3 `docs/sql-queries/177-market-watch-shadow.sql`: match rate per day, differences by field, date check, share-count coverage.
- [~] 6.4 `specs/README.md` entry done. `CHANGELOG.md`: no line written, because nothing in this slice is visible to a user
  (everything is off and no page or answer changes); see "Deviations".

## Tests

- [x] T1 Parser: the three evidence samples; truncated answer at each section; bad `refid`; below minimum; wrong field count; Persian text.
- [x] T2 Client with a fake handler: timeout, oversize answer, non-200, gzip.
- [x] T3 Cursor with a fake clock: every full-read cause, rounding, unknown delta row, forward-only, date mismatch, not-today.
- [x] T4 Share count: share, fund, option, futures, zero, unchanged, changed (log captured), instrument not stored.
- [x] T5 Comparer: prepared web-service rows against a prepared cursor; every count; sample cap.
- [x] T6 Worker with a fake clock: window, Thursday single read, switches off make no call, a hanging client does not block
  `TsetmcPollingWorker` (separate service), failures swallowed.
- [x] T7 PostgreSQL: migration up and down, share-count write, comparison row and retention, no write to price, quote, book or band tables.
- [x] T8 Architecture tests still green (no provider type outside Infrastructure).

No test calls the real provider; the evidence samples are the fixtures.

## Changes after Gate B

- **Reads until 12:45 (owner, 2026-12-01, relayed by the session `financial-copilot-51`):** «ایجنت همکارت داره دیتای جدیدی از tsetmc
  میخوانه که قرار هست هر 10 ثانیه کال بشه. بشه بگو که اون سرویس رو تا ساعت 12:45 ادامه بده. MarketWatchInit». Implemented as the setting
  `TsetmcMarketWatchWorker:SessionEndTehran`, default `12:45`. The web service window (12:30) is unchanged. Shadow comparisons stop at
  12:30, because after its close the web service's rows only grow older and would count as differences. The request did not reach
  this session from the owner directly; it is listed for confirmation in the final report.

## Deviations from the plan

1. **Date check (design D3, requirement 4).** The plan refused a full read when the one-instrument answer "differs" in time from the
   full read. The full answer is cached by the provider for up to 99 seconds, so in the session the one-instrument answer is often
   newer. Implemented: refused only when it is **older** or unreadable.
2. **Implausible rows.** `pmin > pmax` and "outside the band" rows of a traded instrument are skipped and counted, but do not count
   towards the 1% that refuses the whole answer; only unreadable rows do. Otherwise a market condition could refuse every answer.
3. **Ports.** `IMarketWatchSession` and `IMarketWatchShadowComparer` are Application ports. The share-count writer is an
   Infrastructure class called by the session, not a third port: the worker never calls it.
4. **One more column,** `OnlyMarketWatchNotTraded`, so instruments without a trade today do not inflate `OnlyMarketWatch`.
5. **Client reads the whole answer** (capped at `MaxResponseBytes`) and then parses it; it is not parsed as a stream.
6. **No `CHANGELOG.md` line** (task 6.4): not user-visible. The release manager adds one if the owner wants it announced.
7. **Thursday and Friday:** the single read is tried at most three times.

## Verification by the owner after release (not part of the build)

- [x] V1 Turn on `Enabled` and `ShadowEnabled` in production; first day: reachability and read counts in the log. Done 2026-12-02:
  the server reaches the source; first comparison 05:54 UTC (09:24 Tehran), one about every 70 seconds until 12:30.
- [~] V2 AC-09: three trading days and one Thursday or Friday with the query of 6.3. Day 1 (2026-12-02): 99.993% equal; order book
  levels differ in 46% (levels shifted by one, read at different moments; not part of AC-09); price bands 0 different.
- [x] V3 Turn on `TotalSharesEnabled`; AC-10 for five symbols. Done 2026-12-02 (owner): six symbols equal the source's page;
  1,651 active instruments carry a share count.

## Risks and blockers

- The production server may not reach `old.tsetmc.com`: seen on day one of V1; nothing else depends on it.
- The session may show row shapes not seen after the close: the parser counts and reports them; the comparison still runs on the rest.
- Ten-second reads add about 1,260 small requests per session; the interval is a setting.

## Definition Of Done

- [~] `dotnet test src/backend/FinancialCopilot.sln --configuration Release`, run on an isolated tree (HEAD plus 177 only) on
  2026-12-01: architecture green; unit and integration are **not** green, but 177 adds no failure of its own. Compared with the same
  base without 177 (`a6c7a5c7`): unit 34 against 28 failures, integration 243 against 250; every failure seen only with 177
  (6 unit, 2 integration) passed when run alone. The integration suite is not in `specs/test-baseline.md`.
  Rechecked before the commit on top of `ec1ad533`: build without warnings, architecture 41/41, unit 28 failures (each also
  fails without 177), integration tests of 177 and of the option feed and final read 9/9.
- [x] `dotnet ef migrations has-pending-model-changes --context FinancialIngestionDbContext` reports no pending model changes.
- [x] Acceptance criteria AC-01 to AC-08 in `user-story.md` checked; AC-09 and AC-10 handed to the owner as V1–V3. AC-06 holds by
  construction (the market watch is a separate hosted service); there is no test that hangs it beside `TsetmcPollingWorker`.
- [x] Reference docs updated (tasks 6.1–6.4).
- [x] No new warnings.
- [~] New questions: none open. Found and reported to the owner, not yet in `specs/bugs.md`: the integration suite fails broadly
  without this feature too.
