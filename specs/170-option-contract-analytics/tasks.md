# Tasks: Option Contract Analytics (options analytics P1)

Status: Gate A: Approved by the owner on 2026-11-29 — Gate B: Approved by the owner on 2026-11-29 («Gate B برای 170 تأیید، پیاده‌سازی کن»)

## Feature Folder

`170-option-contract-analytics`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`, "Recording Approval").
- [~] The features in `Depends On` are done: Feature 169's kernel, adjusted prices, rate history and trading states
  are released (v1.41.4, v1.41.5); its task 2.5 and AC-04 are open, and the owner accepted starting before them
  (Gate A, 2026-11-29).
- [ ] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-207 and OQ-208 answered 2026-11-29).

## Implementation Tasks

### 1. Domain (pure, `Domain/Financial/Options/Analytics/`)

- [x] 1.1 `PriceBasisPolicy`: inputs level-1 bid/ask, book-current flag, last trade price and date, trading date;
  output basis (`Mid`, `LastTrade`, `None`), value and reason; spread threshold 10% as a named constant.
- [x] 1.2 `ContractAnalyticsCalculator`: inputs contract terms, S, valuation date, rate, HV estimates, price basis,
  level-1 bid/ask, fees, quantity; outputs every figure of requirement 2 with a reason code for each missing one.
  Uses `BlackScholesMerton`, `ImpliedVolatilitySolver`, `PricingConventions`; no new formula.
- [x] 1.3 `OptionDataQualityFlags` and `Moneyness` (label with the ±2% band) value objects.
- [x] 1.4 Extend `OptionPricingKernel169ArchitectureTests` (or a 170 copy) to the new folder: only `using System;`,
  no clock, randomness, I/O or async.

### 2. Application and Infrastructure

- [x] 2.1 `IInstrumentTradingStateReader` (Application) and its EF Core reader: band and status of an instrument for a
  trading date; null when no row.
- [x] 2.2 `OptionContractAnalyticsUseCase` (one contract by symbol), `OptionChainAnalyticsUseCase` (underlying,
  expiry, side), `UnderlyingVolatilityUseCase` (HV 30/60/90 + ATM IV per expiry); reuse Feature 168's freshness rule
  (move it to one shared place if it is private to `OptionComparisonPolicy`, without changing its behaviour).
  `OptionComparisonPolicy.IsOrderBookCurrent` is public and is called as is.
- [x] 2.3 Contract lookup by contract symbol (Persian letter normalisation as in the adjusted-price reader); a new
  reader method only if `IOptionChainReader` cannot serve it. Done with Feature 168's
  `IOptionMarketSnapshotReader.FindContractAsync` + `GetAsync`; no new reader method. The snapshot carries two new
  optional members (contract `LastTradeDate` and `InstrumentId`, `UnderlyingInstrumentId`) for the price basis and
  the trading states.
- [x] 2.4 Options `OptionAnalyticsOptions` (`ContractAnalysisEnabled`, `VolatilityEnabled`, default false) with
  validation at start-up; DI registration.
- [x] 2.5 Production configuration: `docker-compose.yml` maps `OptionAnalytics__ContractAnalysisEnabled` and
  `OptionAnalytics__VolatilityEnabled` from `OPTION_ANALYTICS_CONTRACT_ANALYSIS_ENABLED` and
  `OPTION_ANALYTICS_VOLATILITY_ENABLED` (default false), named in `.env.example` without values that are secrets
  (production images read only `appsettings.Production.json` and the server `.env`).

### 3. API

- [x] 3.1 `MarketOptionsController`: the three routes of the user story with versioned response contracts, errors
  404 / 409 / 422 / 503, `null` + reason for missing figures.

### 4. Chat (V2 path)

- [x] 4.1 `OptionAnalyticsIntentRules` for both capabilities (positive, negative, advice wording, quantity), evaluated
  before `OptionComparisonIntentRules` for analysis wordings only.
- [x] 4.2 Capability registry entries, availability (`ChatCapabilityAvailability`), gate routing
  (`FinancialCopilotWorkflowDefinition`), executors `OptionContractAnalysisCapabilityExecutor` and
  `OptionVolatilityCapabilityExecutor` (no model call), follow-ups through `ConversationTaskStateContracts`.
- [x] 4.3 Payload `OptionAnalytics` (versioned, kinds `ContractAnalysis` and `Volatility`) on
  `AiOrchestrationContracts` / `ConversationContracts`, persistence (`MessagePersistenceFunction`), HTTP mapping
  (`AiFacadeContracts`, `AiFacadeHttpMapper`), replay of persisted messages.
- [x] 4.4 `OptionAnalyticsTextComposer` (Telegram and fallback) and `TelegramAssistantResponseRenderer` wiring.
- [x] 4.5 Billing statuses `OptionContractAnalysisAnswered` and `OptionVolatilityAnswered` (1 credit each) in
  `AiQueryBillingOperationSelector` and `AiFacadeBillingHook`; not charged without figures.
  Notes: `RecordOutcomeAsync` records the routed analytics capability (the legacy interpreter reads «تحلیل …» as
  `comprehensive_analysis`, which broke follow-ups); «بهترین خرید و فروش» became «سرخط خرید و فروش» to keep the
  banned-word rule; the contract use case maps Persian and Arabic-Indic digits to ASCII before the lookup (API).

### 5. Frontend

- [x] 5.1 Types and mapping in `src/frontend/src/lib/chat.functions.ts`; wording module
  `src/frontend/src/lib/chat/option-analytics.ts`.
- [x] 5.2 `OptionContractAnalysisCard` and `OptionVolatilityCard` (container queries, `/m` compact, both themes,
  chart with text alternative), wired in `message-list.tsx`.
- [x] 5.3 Feature 168 label «اهرم» → «اهرم ساده» (`option-comparison.ts`, `OptionComparisonTextComposer`) and their
  tests.
- [x] 5.4 Browser check script for the two cards (320, 360, 390, 1280 px × light and dark), as for Feature 168.
  Notes: `npm run test:option-analytics-browser` (also 700 px and the `/m` compact density); evidence in
  `specs/170-option-contract-analytics/evidence/browser/`. The volatility chart is HTML bars (no recharts), hidden from
  screen readers with the same numbers as an `sr-only` summary; the check skips `.sr-only` text, which is clipped by design.

### 6. Documentation

- [x] 6.1 `docs/option-contract-analytics.md`: questions, figures with formulas, price basis, flags, switches,
  billing, API.
- [x] 6.2 `docs/domain-glossary.md`: price basis, theoretical value, difference, effective leverage, simple leverage,
  moneyness, Greeks (units).
- [x] 6.3 `docs/option-comparison-answers.md` (label change), `specs/README.md` index entry.
- [x] 6.4 `CHANGELOG.md` line under `[Unreleased]` only when a switch is turned on for users (released dark otherwise). Done in v1.43.0 (2026-11-29).
  Not due: both switches stay off.

## Tests

- [x] Unit (Domain): price basis cases (two sides within and beyond 10%, one side, stale book, traded today, none);
  calculator against a hand-computed fixture contract (price, Greeks per share and per contract, IV range,
  intrinsic, time value, break-even with fees, leverages, moneyness); missing-figure reasons; repeated-run
  determinism.
- [x] Unit (Application): use cases with fakes (halt, unknown status, band limit, short history, no rate, no
  underlying price, quantity bounds); volatility ATM selection per expiry and side.
- [x] Unit (chat): intent rules positive and negative, routing order against Feature 168, follow-ups, text composer,
  banned-word check over both wording modules.
- [x] Integration (PostgreSQL): trading-state reader and contract lookup; the three API routes on stored contracts,
  books, daily rows, states and rates.
- [x] E2E (V2 path): both capabilities → payload → persistence replay → billing; switch off → not offered; unknown and
  unsupported cases not charged; Feature 168 answers unchanged apart from the label.
- [x] Architecture: the new Domain folder has no dependencies; analytics use cases reference no AI packages.
- [x] Frontend (Vitest): both cards' content, flags, units, empty figures with reasons; Feature 168 label.
- [x] No live provider call and no live model call in any test.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md` (BUG-050, BUG-053, BUG-057 known).
- [ ] No database work: `dotnet ef migrations has-pending-model-changes --context FinancialIngestionDbContext` reports none.
- [ ] In `src/frontend`: `npm run lint`, `npm run test` and `npm run build` green, and `npm run typecheck` adds no type error beyond `specs/test-baseline.md`.
- [ ] Acceptance criteria in `user-story.md` all checked (AC-12 by the owner on production).
- [ ] Reference docs updated: `specs/README.md` index entry, affected `docs/*.md` and `README.md` sections.
- [x] User-visible change: CHANGELOG line when a switch is turned on (task 6.4). v1.43.0.
- [ ] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`; defects found → `specs/bugs.md`.

## Rollout (owner, after release)

1. Turn on the instrument-state sync (`TSETMC_INSTRUMENT_STATE_ENABLED=true`, OQ-208) and let it run one session.
2. Turn on `OPTION_ANALYTICS_CONTRACT_ANALYSIS_ENABLED` and `OPTION_ANALYTICS_VOLATILITY_ENABLED` in the server
   `.env`. They are independent of `OPTION_ANSWERS_ENABLED` (Feature 168); the option data syncs of Feature 167 must
   be on.
3. AC-12 check; then the CHANGELOG line and a release.
