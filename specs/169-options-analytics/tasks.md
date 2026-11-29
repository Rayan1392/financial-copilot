# Tasks: Options Analytics Foundation — Adjusted Prices and Pricing Kernel (Phase P0)

Status: Gate B: Approved by the owner on 2026-11-29 («گیت B تأیید»); Gate A approved the same day

## Feature Folder

`169-options-analytics`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done: 167 and 168 are implemented and released dark (167 AC-13 and 168 AC-23 are production checks, not needed here).
- [x] Read `user-story.md`, the design, and the references it lists.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-189–206 answered 2026-11-29).

## Implementation Tasks

The work has two checkpoints that need the owner: after stage 1 (a release and the production check that fixes
the `DEven` rule) and before stage 2's reference tests (the reference symbols, OQ-205).

### 1. Stage 1 — `AdjPrice` ingestion and diagnostics (ships dark)

- [x] 1.1 `TsetmcAdjPriceRecord` and `GetAdjPriceAsync(flow)` on `TsetmcWebServiceClient` through `InvokeStreamedAsync`; row mapper; config `TsetmcWebService:AdjPriceFlows` (default `[1, 2, 4]`) with validation.
  Role interface `ITsetmcAdjPriceWebServiceClient`. An empty `AdjPriceFlows` means the default, because the
  configuration binder appends configured array items to an initial value; validated on start (distinct, 1–4).
  Malformed rows (no code or date) are returned and counted, never dropped silently.
- [x] 1.2 Migration: `PriceAdjustmentEvents` (design section 6; `ExDate` nullable until the boundary rule is coded).
  Folded into `20261128221928_Feature169OptionsAnalyticsFoundation` with stage 4. Deviation: `Flow` is part of the unique natural key
  (Source, Flow, InsCode, SourceDate, GroupOrdinal, Revision), because each flow is reconciled on its own and an
  instrument that changes market may be reported by two flows; stage 2 counts exact cross-flow duplicates once.
  Stage 1 adds the state `Pending` (stored, not evaluated, never applied) until stage 2 evaluates every event.
- [x] 1.3 `AdjPriceSyncUseCase`: per-flow full reconcile in one transaction (new, unchanged, revised, missing, shrink guard ≥ 20%, empty response), instrument resolution by `InsCode`, watermark `Tsetmc_AdjPrice_Flow{n}`.
  Rules in Domain `PriceAdjustmentReconciliation` (pure); adapter `TsetmcAdjPriceSyncService` behind
  Application `IPriceAdjustmentSyncService` (Feature 167's sync pattern). Shrink baseline = stored active rows of
  the flow; events, reappearances, instrument links and the watermark are saved together.
- [x] 1.4 Worker: run after the end-of-day datasets in `TsetmcPollingWorker.RunEodAsync`, switch `TsetmcPolling:AdjPriceEnabled` (default off), compose variable and `.env.example` line.
  `TSETMC_ADJPRICE_ENABLED` (default false); runs after the end-of-day datasets and option contracts.
- [x] 1.5 Admin: `POST /api/v1/admin/tsetmc/adjprice/sync`; read-only `GET …/price-adjustments/boundary-check` (H1/H2 match counts with ±1 rial and mismatch samples) and `GET …/price-history/coverage`.
  `AdminPriceAdjustmentController`: sync `?flow=` (200 all flows applied, 503 with the same body when one failed,
  409 not operational, 400 unknown flow). Boundary rule evaluation in Domain `AdjustmentBoundaryCheck` (verdict
  needs ≥ 99% and ≥ 30 checked price-changing events, and only one hypothesis passing).
- [x] 1.6 Tests: mapper and parser on a recorded SOAP fixture (no credentials); sync integration (insert, idempotent rerun, revision, missing, shrink guard, provider failure).
  `PriceAdjustment169Tests` (19 unit tests) and `PriceAdjustment169PostgreSqlTests` (migration, revisions,
  check constraint, boundary-check SQL, coverage on PostgreSQL), all green on 2026-11-29.
- [ ] 1.7 **Checkpoint:** release dark; the owner runs the sync and both checks on production and sends the results; record the chosen rule (H1 or H2) in the design and OQ-203.

### 2. Stage 2 — Shared adjusted prices

- [ ] 2.1 Domain `Financial/MarketPrices/Adjustments`: `PriceAdjustmentEvent`, event-set rules (duplicates, chains, conflicts, factor bounds, verification states), `BackwardAdjustment` as of a date; boundary rule from 1.7 as a named constant.
- [ ] 2.2 Sync fills `ExDate`, status and verification for every event (backfills stage 1 rows).
- [ ] 2.3 Application `FinancialData/MarketPrices`: `IAdjustedPriceService` / `AdjustedPriceService`, ports `IRawDailyCloseReader`, `IPriceAdjustmentEventStore`; provisional factor; bounded window.
- [ ] 2.4 Infrastructure readers (provider-agnostic, spec 054); admin `GET …/prices/{symbol}/adjusted` and `GET …/price-adjustments?status=`.
- [ ] 2.5 Tests: event rules (unit), no-look-ahead properties, reference symbols from OQ-205 fixtures (needs the owner's list).

### 3. Stage 3 — Pricing kernel and Feature 168

- [x] 3.1 Pin Feature 168's current outputs with a behaviour test before any move.
  `OptionComparison168PinTests` (63 pinned values, green before the move). After the move one IV moved by one
  rounding step (0.7024 → 0.7025, exact 0.70245162): the old normal CDF was less precise; documented in its test.
- [x] 3.2 Domain `Financial/Options/Pricing`: `NormalDistribution` (double-precision erfc), `BlackScholesMerton` (price, Δ Γ Θ ν ρ with q), `ImpliedVolatilitySolver` (Newton + bisection, bounds and no-solution reasons), `HistoricalVolatility` (30/60/90 windows, flags).
  Also `PricingInputs` (validated) and `PricingConventions` (`OptionRight`, 365 calendar / 240 trading days,
  ln(1 + r)). `HistoricalVolatility.OfSeries` keeps 168's rule (a figure from 20 returns); `ForWindow` /
  `ForStandardWindows` need the full window (design 5.5). IV at the no-arbitrage floor returns the lower bound
  0.01 instead of an arbitrary bisection midpoint (see the owner note in the stage summary).
- [~] 3.3 Feature 168 uses the kernel (remove `BlackScholes` from `OptionComparisonPolicy.cs`) and `IAdjustedPriceService` for its HV closes (replaces `GetUnderlyingDailyClosesAsync` as the HV source).
  Kernel part done (`BlackScholes` removed; 168's E2E tests green). The adjusted-close switch waits for stage 2.
- [x] 3.4 Tests: reference values, parity, finite differences, IV grid and no-solution cases, HV windows; architecture test that the kernel and adjustment code reference no infrastructure or AI packages.
  `OptionPricingKernel169Tests`; `OptionPricingKernel169ArchitectureTests` covers `Options/Pricing`,
  `Options/RiskFreeRates`, `MarketPrices/Adjustments` and `MarketPrices/TradingStates`.

### 4. Stage 4 — Market data completeness

- [x] 4.1 `DailyInstrumentTrades`: store `PriceFirst`, `PriceMin`, `PriceMax` (nullable) from the daily feed.
  Both writers (TSETMC `TradeOneDay` and StockMarketDb); a provider 0 is stored as null. Older rows stay null.
- [x] 4.2 Confirm the TSETMC methods for the price band and trading status from the service description (no credentials needed); if present, `InstrumentTradingStates` and its sync; if absent, tell the owner and move it to the backlog.
  The WSDL (fetched 2026-11-29, no credentials) has `StaticThresholds(Flow)` and `InstrumentsState(Flow)`, but
  not their result columns. Mapped with TSETMC's documented names (`PSGelStaMax`, `PSGelStaMin`, `CEtaval`,
  `DEven`, `HEven`); rows without them are counted as malformed, so the owner's first production run confirms
  the names (checkpoint 1.7). `TsetmcInstrumentStateSyncService`: unexpired option contracts and their
  underlyings only; latest row per instrument; flows `TsetmcWebService:InstrumentStateFlows` (default 1–4);
  Worker switch `TsetmcPolling:InstrumentStateEnabled` (default off, every 300 s in session and after the
  end-of-day datasets); admin `POST /api/v1/admin/tsetmc/instrument-states/sync`; two-year retention, bounded
  cleanup per run. The WSDL also lists `ShareChange(Flow)` (capital changes), useful for stage 2 verification.
- [x] 4.3 `OptionContractTermChanges` written by the option contract sync when strike or contract size changes.
  Expiry changes are logged as well.
- [x] 4.4 `RiskFreeRates` with the seed row, `IRiskFreeRateProvider`, `PUT /api/v1/admin/options/risk-free-rate`; Feature 168 reads the rate effective at its valuation date (config value becomes the fallback only when the table is empty).
  Append-only history (a correction for the same date is a newer row; latest wins); also `GET` of the rate in
  force on a date. 168's valuation date = the underlying's trading date.
- [x] 4.5 Tests for each (integration for persistence, unit for the rate lookup).
  `MarketData169Tests`, two new tests in `OptionMarket167Tests`, one in `OptionComparison168Tests`, and
  `PriceAdjustment169PostgreSqlTests.MigrationSeedsTheRateAndTheStage4TablesHoldTheirConstraints`.
  One migration for stages 1 and 4: `20261128221928_Feature169OptionsAnalyticsFoundation` (all additive).

### 5. Docs

- [x] 5.1 `docs/tsetmc-webservice-datasource.md` (`AdjPrice`, flows, band and status methods), `docs/domain-glossary.md` (adjustment event, ex-date, backward adjustment, as-of date, kernel terms), `docs/option-comparison-answers.md` (adjusted HV, rate history), `docs/architecture.md` (Market Prices context), `specs/README.md`.
  Done for stages 1, 3 and 4 (2026-11-29); the adjusted-price service and adjusted HV are added with stage 2.

## Tests

- [x] Unit, integration and architecture tests listed in each stage (`tests/FinancialCopilot.UnitTests`, `tests/FinancialCopilot.IntegrationTests`, `tests/FinancialCopilot.ArchitectureTests`) — for stages 1, 3 and 4.
- [x] No frontend work.

## Definition Of Done

- [~] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md` (BUG-053 known).
  2026-11-29, stages 1, 3 and 4: build 0 warnings; unit 4,853 tests, the only failures outside the baseline are
  BUG-050 and BUG-057, both failing the same way on clean `HEAD` `e30584e3`; architecture 30/30; the Feature
  167/168/169 PostgreSQL integration tests 20/20. The whole integration suite has no baseline yet.
- [x] `dotnet ef migrations has-pending-model-changes --context FinancialIngestionDbContext` reports no pending changes.
- [ ] Acceptance criteria in `user-story.md` all checked (AC-03 and AC-04 need the owner's production check and reference symbols).
- [~] Reference docs updated (stages 1, 3 and 4; stage 2 adds the adjusted-price service).
- [x] No `CHANGELOG.md` line until a user-visible change ships (switches off; Feature 168 answers are still off on production).
- [x] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`; defects → `specs/bugs.md` (BUG-057, 2026-11-29).
