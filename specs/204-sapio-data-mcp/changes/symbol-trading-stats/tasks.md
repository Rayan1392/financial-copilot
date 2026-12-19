# Tasks: Trading figures of one symbol in chat (BUG-172)

Status: Gate A: Approved by Kamran on 2026-12-18 — plan proposed, Gate B not approved

## Feature Folder

`204-sapio-data-mcp/changes/symbol-trading-stats`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On done (F204 phase 1 released).
- [x] Read `user-story.md` and its references.
- [ ] OQ-630..633 answered (proposed answers in FR-2/FR-3).

## Implementation Tasks

### 1. Domain/Application rule and calculation

- [ ] `SymbolTradingStatsIntentRules` (Application/AI/Orchestration/SymbolTradingStats/): measure, statistic, window
      words; exclusion words (list/threshold, «ارزش بازار», «ارزش صندوق», «حجم مبنا»); Persian and Latin digits; returns
      the leftover text for symbol resolution.
- [ ] `SymbolTradingStatsRequest` value object (measure, statistic, window 1..250) and `SymbolTradingStatsCalculator`
      (pure): from newest-first bars and market trading days → value, traded-day count, latest-day value, ratio to the
      average of the 20 days before it, capital-increase-in-window flag.

### 2. Capability and routing

- [ ] `SymbolTradingStatsCapability` (code `symbol_trading_stats`, route, `BuildInterpretation`), registry definition
      (GateRoutedOnly), `ChatCapabilityAvailability` + options `SymbolTradingStats:Enabled` (env
      `SYMBOL_TRADING_STATS_ENABLED`, default true in appsettings).
- [ ] Dialogue gate: `TryInterpretSymbolTradingStatsAsync` before the model/symbol_lookup, no pending question, one
      resolved symbol (same resolver as technical overview).
- [ ] V2 workflow mapping (`FinancialCopilotAgentWorkflowRunner`, `FinancialCopilotWorkflowDefinition`) and
      `DetectedIntent` mapping like `TechnicalOverview`.

### 3. Executor and answer

- [ ] Executor: symbol → `MarketInstrument` (by ISIN/symbol), `GetTradingDaysAsync` + `GetLatestBarsAsync`,
      `GetAdjustmentsAsync` for the flag; 5 s timeout with a Persian «فعلاً در دسترس نیست» reply (free).
- [ ] Text composer (Persian, Jalali dates, billion toman + rials, «میانگین روزانه», traded-day sentence, source line),
      table payload, suggestions; Telegram/Bale renderer uses the text.

### 4. Billing, catalog, docs

- [ ] `AiQueryBillingOperationSelector`: 1 credit; free when no data.
- [ ] Askable question «میانگین حجم معاملات ۳۰ روز {نماد}» in the technical topic; guide bullet.
- [ ] `specs/bugs.md` BUG-172 row, `specs/open-questions.md` OQ-630..633, `specs/README.md`, CHANGELOG `[Unreleased]`
      Fixed line.

## Tests

- [ ] Intent rule tests: the owner's three wordings, AC-3 wordings, AC-4 negatives, digits, window limits.
- [ ] Calculator tests: missing days, fewer bars than the window, capital increase flag, ratio.
- [ ] Gate test: routed before symbol_lookup; switch off → not routed; pending question → not routed.
- [ ] Executor/composer tests with a fake `IMarketDataReader`; billing test (1 credit / 0 when no data).

## Definition Of Done

- [ ] `dotnet test` (Release) unit + architecture green; integration failures only the known cloud-env set.
- [ ] Acceptance criteria AC-1..AC-7 checked (AC-8 after release on prod).
- [ ] Docs and CHANGELOG updated.
