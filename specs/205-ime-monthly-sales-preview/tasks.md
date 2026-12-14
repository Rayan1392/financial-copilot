# Tasks: IME physical trades as an early preview of monthly sales

Status: Gate B: Approved by Kamran on 2026-12-14 (Slice A first; B and C follow as separate PRs)

## Feature Folder

`205-ime-monthly-sales-preview`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Feature 140 has no code; Slice A implements it here (Gate A covers it). 057/113 are done.
- [x] Read `user-story.md`, `design-proposal.md`, `specs/140-ime-daily-trades-ingestion/*`, `docs/monthly-sales-direct-lookup-path.md`.
- [ ] OQ-529 (credits) answered.

## Implementation Tasks

Each slice is one PR to develop and can be released alone. Switches stay off until the owner turns them on.

### Slice A — ingestion and producer mapping (admin only)

- [ ] A0 Reachability: from the prod host (RC) one `curl` POST for yesterday; record status, row count, latency in `docs/ime-physical-trades.md`. Stop and report if refused.
- [~] A1 Fixtures: one real day and one real month response (public data) under `tests/.../Fixtures/Ime/`; confirm the 34 fields, types and nulls (F140 T140-02).
- [x] A2 Domain (`FinancialCopilot.Domain/FinancialData/Ime/`): `ImeProducerCode` (prefix before first hyphen, normalized, null-safe), `ImeTradeDate` (Shamsi text ⇄ `DateOnly`), `ImeContractGroup` (Spot/Forward from `ContractType`), `ImeProducer` aggregate (registry, name-variant conflict, review, one active Manual mapping), `ImeTradeFingerprint` (SHA-256 over canonical 34 fields).
- [x] A3 Application ports and use cases (`Application/FinancialData/Ime/`): `IImeTradeSource`, `IImeTradeStore`, `IImeProducerRepository`, `IImeBackfillStore`; `ImportImeTradesUseCase` (shared by schedule, admin import, backfill), `MapImeProducerUseCase`, `ReviewImeProducerConflictUseCase`, `ReResolveImeProducerTradesUseCase`, `ImeMappingSuggestionQuery`.
- [x] A4 Infrastructure client `ImeTradeHttpSource`: typed `HttpClient`, options `ImeTrades` (BaseUrl, Timeout 30 s, MaxRetries 3), jittered retry on transient only, process-wide semaphore, two-stage `d` parse, FR-2/NFR validation, gzip raw body.
- [x] A5 Persistence: EF configurations + migration `Feature205ImeTrades` (tables in user-story Data/Schema), filtered unique index on active mapping, FK to `Companies.Id` (Restrict).
- [x] A6 Worker `ImeTradesWorker`: Sat–Wed 15:00 (today) and 08:00 (yesterday) Asia/Tehran, guarded by `ImeTrades__Enabled`; daily raw-body purge (90 days, batch 500).
- [x] A7 Backfill `ImeBackfillService` + worker loop (pattern of `HistoricalBackfillWorker`/`TsetmcHistoricalBackfillService`): newest month → 1400/01, per-month status, resume, cancel, pause ≥ 5 s, one run at a time, `ImeTrades__BackfillEnabled`.
- [x] A8 Admin API (`AdminImeController`, DataAdmin): routes in user-story API table.
- [x] A9 Admin UI «بورس کالا» (tabs «تولیدکنندگان», «پوشش داده»): producer list with filters, detail drawer (name variants, products, suggestions, candidate search, map/disable, conflict review), coverage tab (FR-14).
- [x] A10 Docs `docs/ime-physical-trades.md` (source contract, units, schedule, switches, ops runbook: backfill, mapping, health).

Slice A notes (2026-12-14):
- A0 is left for the owner: the cloud session and the device VM are refused by ime.co.ir (403); only a browser in Iran reached it. After deploy, one admin import of a past day from prod (`POST /api/v1/admin/ime/import`) is the reachability check (AC-2).
- A1: the fixture is one real day (13 rows chosen to cover every row kind: unsold offers, سلف, matching rows sharing an `arzehPk`, decimal quantity, نسیه with `SettlementDate`). The month response (~4.5 MB) was not committed; the month shape is the same array.
- A2/A3 deviation in names only: `ImeTradeDate`/`ImeTradeFingerprint` live as `ImeShamsiDate`/`ImeTradeRules` in Application (pure, no I/O); the map/review/re-resolve use cases are one `ImeProducerAdministration` class and the suggestion query is `ImeMappingSuggester`.
- Deviation from NFR "reject Price × Quantity ≠ TotalPrice": real 1400 gold/saffron rows (30 in a month) break it while being genuine trades, so such rows are stored with `PriceTotalMismatch = true` and counted on the request (shown in «پوشش داده»), not rejected. Slice B decides whether flagged rows count.
- Change approved by Kamran 2026-12-14 15:18 UTC («تایید گروهی ... مورد تایید هست»): tab «تأیید گروهی» lists unmapped producers whose name matches exactly one company row; ticked rows are confirmed as ordinary manual mappings (same checks, history and actor), ≤ 100 per request (`GET bulk-suggestions`, `POST bulk-mapping`). Nothing is mapped without the administrator's tick.
- «(مچینگ)» rows are stored as they come; they add to the monthly value (OQ-530 answered 2026-12-14: count them; B4 shows both figures).
- Tests in Slice A: `Ime205DomainTests` (codes, names, aggregate, contract groups, Shamsi dates, row rules, fingerprints, schedule) and `Ime205ImportTests` (fixture parse, importer over SQLite: insert, re-run = 0 new, unsold rows kept, failure recorded, mapping + re-resolution + conflict, backfill order/retry/new-run retry); Vitest `ime-data-page.test.tsx`. The admin endpoint authorization is the class-level DataAdmin policy; no integration test was added (integration tests need PostgreSQL, not available in this session).

### Slice A2 — export statistics (owner's decision 2026-12-14 16:23 Tehran card: «اول صادراتی، بعد بخش B»)

Scope change approved by the owner on a decision card after the discovery note (API, units, Aban 1405 volume) in the
thread; same importer, mapping and admin page as Slice A.

- [x] A2-1 Domain `ImeMarket` (Physical, Export) and `ImeTradeValue` (thousand rial for both markets; export rial ÷ 1000, dollar × `NerkhArz` ÷ 1000; price × quantity factor).
- [x] A2-2 `IImeTradeSource.FetchAsync(market, …)`; `ImeTradeHttpSource` GET `subsystems/ime/fiziki/export.ashx` with Shamsi `f`/`t`, parse `{total, rows}`, refuse a paged answer; options `ExportPath`, `ExportEnabled`.
- [x] A2-3 Importer per market: request market, market-aware fingerprint (physical unchanged) and mismatch check, `ValueThousandRial` on every stored row.
- [x] A2-4 Migration `Feature205ImeExportTrades`: `Market` on requests/trades/backfill runs/months (month key = market + month), `SourceId`, `ExchangeRate`, `ValueThousandRial` (filled from `TotalPrice` for physical rows).
- [x] A2-5 Schedule reads both markets with separate slot state; backfill run per market; admin API `market` on import and backfill; producer values use `ValueThousandRial`; day table stays physical.
- [x] A2-6 Admin page: «بازار» select in «خواندن دستی» and «بک‌فیل ماهانه», market column in requests and backfill months.
- [x] A2-7 Tests: export fixture `export-1405-08-04-sample.json` (parser, paged refusal, query, values, fingerprints, import, per-market backfill) and the PostgreSQL admin test with export rows; Vitest market select. Docs `docs/ime-physical-trades.md`.

### Slice B — monthly aggregate and estimate

- [x] B1 Domain `ImeSalesPreviewCalculator` (pure, `Domain/Financial/Ime/ImeSalesPreview.cs`): MTD same-trading-days comparison (FR-7), calibration share, projection, estimate range and "no estimate" reasons (FR-8); thresholds from `ImeSalesPreview` options. Aggregation of trades into groups (spot / forward / export) is `ImeMonthlySalesAggregator` in Application.
- [x] B2 Migration `Feature205ImeMonthlySales` (table `ImeCompanyMonthlySales`, key company + month + group) + `EfCoreImeMonthlySalesProjector` recomputing affected months after an import and affected companies after a mapping change (replace in one transaction; idempotent). Admin `POST monthly-sales/rebuild` rebuilds everything once after deploy.
- [x] B3 `ImeSalesPreviewQuery` (Application) + `EfCoreImeSalesPreviewReader` joining `ImeCompanyMonthlySales` with Codal monthly sales (`CompanyMonthlyActivityTrendSnapshots.MonthlySalesAmount`, the snapshot `MonthlyActivityTrendQueryUseCase` reads) → plain records.
- [x] B4 Admin check endpoints `GET /api/v1/admin/ime/preview?yearMonth=` (all mapped companies, with the estimate error against Codal when Codal is out) and `GET /api/v1/admin/ime/preview/{companyId}?yearMonth=`, plus tab «پیش‌نمایش فروش» in `/admin/data/ime`.

Deviations in Slice B (to confirm at review):

- B4 takes the company id, not the symbol: the admin tab opens a row it already lists, and a symbol can name several company rows.
- The projection uses market trading days (days with any sold physical trade), not the company's own trading days, so a company that sold on few days is not over-projected.
- Rows flagged «قیمت × مقدار ≠ جمع» count in the value (Slice A keeps them; the flag stays visible in the producer page).
- Export value counts in the share and the estimate together with spot; forward (سلف) is shown apart and left out (FR-7).
- The admin tab was added (not in the plan) so the owner can compare the estimate with Codal before Slice C.

### Slice C — user surfaces

- [x] C1 Intent rules `ImeSalesPreviewIntentRules` (FR-9 wordings), capability `ime_monthly_sales_preview` on the V2 path, executor, billing selector (FR-12), golden dataset cases incl. 113 non-regression.
- [x] C2 Answer payload + Persian composer (numbers in Persian digits, month names, disclaimer, coverage line, no-data messages); Telegram text rendering.
- [x] C3 Frontend `ime-sales-preview-card.tsx` (RTL, light/dark, phone) + renderer registration.
- [x] C4 FR-10 row: add optional `imePreview` to the monthly answer payload (backend) and render it under `monthly-activity-trend-chart.tsx`.
- [x] C5 MCP tool `get_ime_monthly_sales` in `DataTools` + `SapioMcpTools` (FR-13).
- [x] C6 Guide text: one paragraph in the product guide/help assistant source about «پیش‌نمایش فروش از بورس کالا» and its limits.
- [~] C7 CHANGELOG Persian line under [Unreleased], held in the PR body until the owner turns `ImeSalesPreview__Enabled` on.

Deviations in Slice C (to confirm at review):

- Disclaimer (FR-11) names export too: «فقط فروش داخلی و صادراتی از طریق بورس کالا؛ …» because Slice A2 added export.
- The chat answer finds the company by symbol through its active producer mapping (ی/ي, ک/ك variants); with several,
  the largest stored IME total wins.
- C6: the guide gets a catalog question («فروش ‹نماد› در بورس کالا») that the availability hides while the switch is
  off; the guide paragraph is held in the PR body with the CHANGELOG line (C7) so a switched-off answer is not described.
- The FR-10 row is sent as one ready Persian line (`TextFa`) plus the disclaimer; on the web it is drawn under the chart
  and those lines are taken out of the answer text.
- Symbol-typo contract: the capability is exempt like the option rules (its rules read the symbol from the wording).
- No answer picture for the web card yet (sharing uses the text).

## Tests

- [ ] Unit: producer code parsing (F140 examples + malformed), fingerprint stability, conflict rules, mapping uniqueness, validation rejects, contract groups, Shamsi dates, calculator (MTD, short months, calibration thresholds, no-estimate reasons), intent rules.
- [ ] Integration: importer against fixtures (insert, re-run = 0 new, Quantity 0 rows), backfill resume/cancel, mapping + re-resolution, projector sums (AC-4 fixture), admin endpoints authz, chat answer end-to-end through `POST /api/ai/v1/query`, monthly answer with/without row, switch off.
- [ ] Architecture: Domain/Application free of HTTP/EF types; new controller is humble.
- [ ] Frontend (Vitest): card renders values, chips, estimate/no-estimate, disclaimer; admin tabs and filters.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] `dotnet ef migrations has-pending-model-changes --context FinancialIngestionDbContext` reports none.
- [ ] `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no new error.
- [ ] Acceptance criteria in `user-story.md` checked (AC-2, AC-3 and AC-4 live parts after deploy, by the owner via admin endpoints).
- [ ] `specs/README.md` index entry, `docs/ime-physical-trades.md`, `docs/handoff.md` state section updated.
- [ ] Deferred items in `specs/backlog.md` (month-close message, product-level matching, pre-1400 backfill, export ring).
