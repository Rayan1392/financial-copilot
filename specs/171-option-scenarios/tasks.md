# Tasks: Option Scenarios (options analytics P2)

Status: Gate A: Approved by the owner on 2026-11-29 — Gate B: Approved by the owner on 2026-11-29 («Gate B برای 171 تأیید، پیاده‌سازی کن»; OQ-213, OQ-214 accepted as the agent's proposals)

## Feature Folder

`171-option-scenarios`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`, "Recording Approval").
- [x] The features in `Depends On` are done: Feature 170 is released dark (v1.42.0); its AC-12 is the owner's
  production check and does not block the code.
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-213, OQ-214 answered or accepted with
  Gate B).

## Implementation Tasks

### 1. Domain (pure, `Domain/Financial/Options/Analytics/`)

- [x] 1.1 `OptionPosition` value object: kind (`LongCall`, `ShortCall`, `LongPut`, `ShortPut`, `CoveredCall`),
  quantity 1–100,000, entry premium, share entry price for a covered call; validated at construction.
- [x] 1.2 `ScenarioAxes` value object: moves, valuation day offsets, volatility shifts; defaults, caps (|x| ≤ 50%,
  ≤ 21 points; ≤ 5 dates on or before expiry; |Δσ| ≤ 50 points, ≤ 5 values), merge of a requested point into the
  defaults, rejection reasons.
- [x] 1.3 `OptionPayoff`: per-node value (BSM before expiry, payoff at expiry) and P&L with fees as requirement 6
  (exercise decision, writer side per OQ-213, share leg per OQ-214), reusing `BlackScholesMerton`, `PricingInputs`,
  `OptionTradingCosts` and `ContractAnalyticsCalculator.BreakEven`.
- [x] 1.4 `ScenarioGrid.Calculate`: nodes over the three axes, extremes, break-even(s), days-to-reach under a band
  (`DailyPriceBand` → b); no clock, randomness, I/O or async.
  Deviation (names only): 1.1–1.4 live in `OptionScenario.cs` as `OptionPosition` (stance long/short/covered + the
  contract's right), `ScenarioAxes` and `OptionScenarioCalculator` (payoff, grid, break-evens, days to reach).
- [x] 1.5 Extend the Feature 170 architecture test to the new types. (Covered without a change: the test scans the
  whole `Domain/Financial/Options/Analytics/` folder, where `OptionScenario.cs` lives.)

### 2. Application and Infrastructure

- [x] 2.1 `OptionAnalyticsOptions.ScenarioEnabled` (default false), configuration validation, `appsettings.json`,
  `docker-compose.yml` (`OptionAnalytics__ScenarioEnabled` from `OPTION_ANALYTICS_SCENARIO_ENABLED`, default
  false) and `.env.example`.
- [x] 2.2 `OptionScenarioUseCase` (query: contract, position, quantity, entry price, axes): reuses Feature 170's
  contract lookup (digits normalised), snapshot, rate, HV, trading states and price basis; σ per requirement 4;
  latest stored band of the underlying; outcomes for unknown contract, no underlying price, no entry price, caps.
  Extract the shared context loading from `OptionContractAnalyticsUseCase` only as far as needed, without changing
  its behaviour.
- [x] 2.3 Payload: `OptionScenarioAnalysis` record and `OptionAnalytics.Scenario` (optional), `CurrentVersion` 2,
  `HasFigures` for `Scenario`; `OptionAnalyticsPayloadMapper` rounding.

### 3. API

- [x] 3.1 `POST /api/v1/market/options/scenarios` in `MarketOptionsController` with a versioned request and response
  contract and errors 404 / 409 / 422 / 503.

### 4. Chat (V2 path)

- [x] 4.1 `OptionScenarioIntentRules` (or an extension of `OptionAnalyticsIntentRules`): scenario wordings, position
  words, quantity, entry price, move, target price, days, volatility shift; evaluated before Feature 170's and 168's
  rules for scenario wordings only; advice wording excluded.
- [x] 4.2 Follow-ups («اگر ۲۰ روز بگذرد؟»، «اگر ۱۰٪ پایین بیاید؟»، «در سررسید؟»، «اگر نوسان ضمنی ۱۰ واحد بالا
  برود؟») from the task state of a contract-analysis or scenario answer (`ConversationTaskStateContracts`).
- [x] 4.3 Capability registry entry `option_scenario`, availability, gate routing, executor (no model call), slot
  encoding and validation against the caps.
- [x] 4.4 Persistence and HTTP mapping of the `Scenario` payload; replay of persisted messages (version 1 and 2).
- [x] 4.5 `OptionAnalyticsTextComposer` scenario text (break-even, extremes, five price points today and at expiry)
  and Telegram wiring.
- [x] 4.6 Billing status `OptionScenarioAnswered` (1 credit) in `AiQueryBillingOperationSelector` and
  `AiFacadeBillingHook`; not charged without a grid.
- [x] 4.7 Log line: capability, contract, position, grid size, flags, correlation id.

### 5. Frontend

- [x] 5.1 Types and mapping (`chat.functions.ts`, `assistant-block-mapper.ts`), availability field; wording in
  `src/frontend/src/lib/chat/option-analytics.ts` (or a scenario module next to it).
- [x] 5.2 `OptionScenarioCard`: summary tiles, payoff chart (recharts via `components/ui/chart.tsx`) with
  volatility-shift tabs, price × date table that becomes row cards on narrow widths, flags, inputs, fixed note;
  wired in `message-list.tsx` (web and `/m`).
- [x] 5.3 Browser check script for the card (320, 360, 390, 700, 1280 px × light and dark, `/m` compact), evidence in
  `specs/171-option-scenarios/evidence/browser/`.

### 6. Documentation

- [x] 6.1 `docs/option-contract-analytics.md`: scenario section (questions, axes and caps, formulas, fees, σ, API,
  switch).
- [x] 6.2 `docs/domain-glossary.md`: scenario grid, position, valuation date, volatility shift, days to reach.
- [x] 6.3 `specs/README.md` index entry.
- [x] 6.4 `CHANGELOG.md` line under `[Unreleased]` only when the switch is turned on for users. Done in v1.43.0 (2026-11-29).

## Tests

- [x] Unit (Domain): axes defaults, caps and merge; payoff equality at expiry; long/short signs; covered call =
  share + short call; fees before and at expiry, exercise decision; break-even equals Feature 170's; days-to-reach
  rise and fall, no band; σ floor; hand-computed fixture grid; determinism; 525-node grid under 50 ms.
- [x] Unit (Application): use case with fakes (σ from IV and from HV, user entry price, no entry price, caps, unknown
  contract, no underlying price, band unknown).
- [x] Unit (chat): intent rules positive and negative (Feature 170 and 168 wordings keep their routes, advice
  wording), slot round trip, follow-ups, text composer, banned words.
- [x] Integration: API route on stored data (PostgreSQL), errors; E2E on the V2 path: question → payload →
  persistence replay → billing; switch off → not offered; out-of-cap and no-entry cases not charged.
- [x] Architecture: new Domain types have no dependencies; scenario use case references no AI packages.
- [x] Frontend (Vitest): card content, tabs, table and row cards, flags, missing figures, version 1 payload still
  renders; Feature 170 cards unchanged.
- [x] No live provider call and no live model call in any test.

## Definition Of Done

- [~] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
  2026-11-29: build 0 warnings; architecture 33/33; option integration tests 72/72; unit 5,034 run, 32 failed: the
  baseline set, plus `AnalyticalAnswerAndReportScoreTests.FallbackPrompt_IsAnalytical_KeepsKeyFigures_AndScores`
  (a prompt text this change does not touch) and three timing tests that pass when run alone
  (`TelegramChannelFinancialStatementHandler143Tests.Targeted_recovery…`, `RabbitMqConnectionLifecycleTests…`,
  `TelegramAssistantResponseRenderer089Tests.Monthly_trend…`). `CyclicalWavesV2DomainAndMappingTests.
  Availability_CoversEveryRouteInBothModes`, failing since Feature 168, now knows the switch-gated option routes and
  passes.
- [x] No database work: `dotnet ef migrations has-pending-model-changes --context FinancialIngestionDbContext` reports none.
- [~] In `src/frontend`: `npm run lint`, `npm run test` and `npm run build` green, and `npm run typecheck` adds no type error beyond `specs/test-baseline.md`.
  2026-11-29: lint clean on the changed files; build green; typecheck 37 errors = the baseline, none in changed
  files; Vitest 821/824 — the 3 failures (`fa-terminology`: «رمز عبور» in `profile-editor.tsx`,
  `markdown-message` quarterly table, `monthly-product-trend-chart` failed message) fail the same way with this
  change's files stashed, so they predate it; the three `scripts/*.browser.test.mjs` suites need a browser.
- [ ] Acceptance criteria in `user-story.md` all checked (AC-11 by the owner on production).
- [x] Reference docs updated: `specs/README.md` index entry, affected `docs/*.md` and `README.md` sections.
- [x] User-visible change: CHANGELOG line when the switch is turned on (task 6.4). v1.43.0.
- [x] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`; defects found → `specs/bugs.md`.

## Implementation Order

1 → 2 → 3 → 4 → 5 → 6; each group with its tests before the next. Groups 3 and 5 can follow 2 and 4.3 respectively.

## Risks

- Writer and covered-call fees depend on market conventions (OQ-213, OQ-214); a wrong rule shifts every short-side
  P&L. Mitigation: one owner (`OptionPayoff`), fixture tests, the fees shown in the inputs line.
- Intent overlap with Feature 170 («ضمخا۹۰۲۱ در سررسید» vs «تحلیل ضمخا۹۰۲۱»): scenario rules need explicit scenario
  wording; negative tests for 170 and 168 wordings.
- Chart width on phones: recharts inside a container query; fallback to the table if the browser check fails.

## Rollout (owner, after release)

1. Feature 170's rollout done (instrument-state sync on, contract analysis switch on).
2. Turn on `OPTION_ANALYTICS_SCENARIO_ENABLED` in the server `.env`; restart the API.
3. AC-11 check; then the CHANGELOG line and a release.
