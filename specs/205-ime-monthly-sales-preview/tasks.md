# Tasks: IME physical trades as an early preview of monthly sales

Status: Gate A: Approved by Kamran on 2026-12-14 — plan proposed, Gate B not approved

## Feature Folder

`205-ime-monthly-sales-preview`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [ ] Feature 140 has no code; Slice A implements it here (Gate A covers it). 057/113 are done.
- [ ] Read `user-story.md`, `design-proposal.md`, `specs/140-ime-daily-trades-ingestion/*`, `docs/monthly-sales-direct-lookup-path.md`.
- [ ] OQ-527 (credits) answered.

## Implementation Tasks

Each slice is one PR to develop and can be released alone. Switches stay off until the owner turns them on.

### Slice A — ingestion and producer mapping (admin only)

- [ ] A0 Reachability: from the prod host (RC) one `curl` POST for yesterday; record status, row count, latency in `docs/ime-physical-trades.md`. Stop and report if refused.
- [ ] A1 Fixtures: one real day and one real month response (public data) under `tests/.../Fixtures/Ime/`; confirm the 34 fields, types and nulls (F140 T140-02).
- [ ] A2 Domain (`FinancialCopilot.Domain/FinancialData/Ime/`): `ImeProducerCode` (prefix before first hyphen, normalized, null-safe), `ImeTradeDate` (Shamsi text ⇄ `DateOnly`), `ImeContractGroup` (Spot/Forward from `ContractType`), `ImeProducer` aggregate (registry, name-variant conflict, review, one active Manual mapping), `ImeTradeFingerprint` (SHA-256 over canonical 34 fields).
- [ ] A3 Application ports and use cases (`Application/FinancialData/Ime/`): `IImeTradeSource`, `IImeTradeStore`, `IImeProducerRepository`, `IImeBackfillStore`; `ImportImeTradesUseCase` (shared by schedule, admin import, backfill), `MapImeProducerUseCase`, `ReviewImeProducerConflictUseCase`, `ReResolveImeProducerTradesUseCase`, `ImeMappingSuggestionQuery`.
- [ ] A4 Infrastructure client `ImeTradeHttpSource`: typed `HttpClient`, options `ImeTrades` (BaseUrl, Timeout 30 s, MaxRetries 3), jittered retry on transient only, process-wide semaphore, two-stage `d` parse, FR-2/NFR validation, gzip raw body.
- [ ] A5 Persistence: EF configurations + migration `Feature205ImeTrades` (tables in user-story Data/Schema), filtered unique index on active mapping, FK to `Companies.Id` (Restrict).
- [ ] A6 Worker `ImeTradesWorker`: Sat–Wed 15:00 (today) and 08:00 (yesterday) Asia/Tehran, guarded by `ImeTrades__Enabled`; daily raw-body purge (90 days, batch 500).
- [ ] A7 Backfill `ImeBackfillService` + worker loop (pattern of `HistoricalBackfillWorker`/`TsetmcHistoricalBackfillService`): newest month → 1400/01, per-month status, resume, cancel, pause ≥ 5 s, one run at a time, `ImeTrades__BackfillEnabled`.
- [ ] A8 Admin API (`AdminImeController`, DataAdmin): routes in user-story API table.
- [ ] A9 Admin UI «بورس کالا» (tabs «تولیدکنندگان», «پوشش داده»): producer list with filters, detail drawer (name variants, products, suggestions, candidate search, map/disable, conflict review), coverage tab (FR-14).
- [ ] A10 Docs `docs/ime-physical-trades.md` (source contract, units, schedule, switches, ops runbook: backfill, mapping, health).

### Slice B — monthly aggregate and estimate

- [ ] B1 Domain `ImeMonthlySales` value object and `ImeSalesPreviewCalculator` (pure): MTD same-trading-days comparison (FR-7), calibration share, projection, estimate range and "no estimate" reasons (FR-8); thresholds from `ImeSalesPreview` options.
- [ ] B2 Migration `Feature205ImeMonthlySales` + `ImeMonthlySalesProjector` recomputing affected `(company, month)` rows after import/re-resolution (idempotent upsert).
- [ ] B3 `IImeSalesPreviewQuery` (Application) + EF reader joining `ImeCompanyMonthlySales` with Codal monthly sales (existing monthly reader used by `MonthlyActivityTrendQueryUseCase`) → `ImeSalesPreviewResult` (plain DTO).
- [ ] B4 Admin check endpoint `GET /api/v1/admin/ime/preview/{symbol}` to compare with Codal before the user surfaces go live.

### Slice C — user surfaces

- [ ] C1 Intent rules `ImeSalesPreviewIntentRules` (FR-9 wordings), capability `ime_monthly_sales_preview` on the V2 path, executor, billing selector (FR-12), golden dataset cases incl. 113 non-regression.
- [ ] C2 Answer payload + Persian composer (numbers in Persian digits, month names, disclaimer, coverage line, no-data messages); Telegram text rendering.
- [ ] C3 Frontend `ime-sales-preview-card.tsx` (RTL, light/dark, phone) + renderer registration.
- [ ] C4 FR-10 row: add optional `imePreview` to the monthly answer payload (backend) and render it under `monthly-activity-trend-chart.tsx`.
- [ ] C5 MCP tool `get_ime_monthly_sales` in `DataTools` + `SapioMcpTools` (FR-13).
- [ ] C6 Guide text: one paragraph in the product guide/help assistant source about «پیش‌نمایش فروش از بورس کالا» and its limits.
- [ ] C7 CHANGELOG Persian line under [Unreleased], held in the PR body until the owner turns `ImeSalesPreview__Enabled` on.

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
