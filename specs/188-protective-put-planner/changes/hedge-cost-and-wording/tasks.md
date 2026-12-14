# Tasks: hedge answer separates protection from cost, fair price, lost upside, clearer terms

Status: Gate A approved by Kamran 2026-12-14 (card «تأیید طرح (OQها طبق پیشنهاد)»); Gate B approved by Kamran 2026-12-14 21:29Z (project chat «گیت A و B مورد تایید است»)

## Feature Folder

`188-protective-put-planner/changes/hedge-cost-and-wording`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On changes are released (v1.71.0, v1.82.0, v1.83.0).
- [x] Read `user-story.md`, `design-proposal.md` and their references.
- [x] No open question blocks this change (OQ-537–540 answered at Gate A).

## Implementation Tasks

### 1. Domain (`Domain/Financial/Options/Hedging`)

- [x] 1.1 `HedgeAssessor.Assess`: verdict from G1/G2/G4; new `HedgeCostLevel { Reasonable, High }` from G3; `Shortfalls`
      keeps every failed gate (Expensive included) for the reasons list.
- [x] 1.2 `HedgeAssessment`: `UpsideBreakevenPriceRial` (whole position at expiry, exact on the piecewise-linear P&L),
      `PriceLocked` (floor ≥ `LockedFloorRatio` × today, policy default 0.97).
- [x] 1.3 `HedgeMarketReference(decimal Volatility, double Rate)` optional input to `HedgePresentation.Present` and
      `Assess`; `FairPremiumRatio` = Σ ask·shares ÷ Σ BSM put(spot, strike, days, rate, σ)·shares, null without input.
- [x] 1.4 `HedgePresentation`: main plan / default expiry use the new verdict (no rule change); record the 14-day
      rationale on `MinimumDisplayDays`.

### 2. Application

- [x] 2.1 `ProtectivePutHedgeUseCase`: pass HV90 and the log rate (same source as the scenario estimate) to the insight mapper.
- [x] 2.2 `OptionHedgePlanView` additive fields: `CostLevel`, `FairPremiumRatio?`, `HistoricalVolatility?`,
      `UpsideBreakevenRial?`, `UpsideBreakevenRise?`, `PriceLocked`; mapper fills them.
- [x] 2.3 `OptionHedgeEffectivenessOptions.LockedFloorRatio` (0.97, validated in (0, 1.2]).
- [x] 2.4 `OptionHedgeTextComposer`: «قدرت پوشش» + «هزینهٔ پوشش» lines, fair-price line, locked sentence, new
      breakeven and «معادل سالانه» wording; keep ≤ 14 lines (D2/D3 lines replace the breakeven line when short).

### 3. Frontend (`src/frontend`)

- [x] 3.1 `option-hedge-insight.ts/.tsx`: protection verdict banner + cost chip, fair-price line, locked sentence,
      upward breakeven in «جزئیات محاسبه»; fall back to the stored verdict when `costLevel` is absent.
- [x] 3.2 `option-hedge.ts` / card: «قابل خرید» row status and «قابل خرید (N قرارداد)».
- [x] 3.3 `hedge-guide/content.ts`: verdict, cost, fair price, locked price, breakeven sections.

### 4. Docs

- [x] 4.1 188 `design-proposal.md`: 14-day rationale; this change linked from `specs/README.md`.
- [x] 4.2 CHANGELOG `[Unreleased]` Changed line (Persian).

## Tests

- [x] Unit: `HedgeCostAndWording188Tests` — اهرم fixture (AC-1), G1/G2/G4 cases (AC-2), fair ratio with/without
      inputs and the ±5% band (AC-3), locked vs OTM (AC-4), exact upward breakeven (AC-5).
- [x] Unit: existing `HedgeAssessment188Tests`, `HedgeAnswerClarity188Tests`, `HedgeTargets188Tests` updated only where
      the verdict changes because of G3; goldens and property tests untouched and green (AC-8).
- [x] Text: composer tests for wording and line count (AC-6, AC-8).
- [x] Frontend: Vitest for the card (new and saved payloads, AC-7), banned-words test over hedge strings and guide (AC-6);
      `npm run test:option-hedge-answer-browser`.

## Definition Of Done

- [x] `dotnet test` green (unit, integration, architecture) with no failure outside `specs/test-baseline.md`.
- [x] `npm run lint`, `npm run test`, `npm run build` green; typecheck adds no error.
- [x] Acceptance criteria checked; docs and CHANGELOG updated; PR into develop.

## Implementation notes (2026-12-14)

- D1 keeps the old preference order through `HedgePresentation.TierOf` (effective at a reasonable cost, then costly or
  limited), so main plans, default expiries and every money figure of existing answers are unchanged; only the verdict
  word of a hedge that failed only G3 changes («محدود» → «مؤثر» + «هزینهٔ پوشش: بالا»).
- D3 «locked» uses the exercise floor K·(1 − exercise fee − tax) before the premium (see user-story Assumptions); the
  answer's «کف قیمت مؤثر» is net of the premium and stays below today for in-the-money puts.
- Text answer: the cost line and the fair-price sentence share one line, so the answer grows by one line only.
- Card: the upward breakeven and the «معادل سالانه» note sit under the drops table, beside the breakeven line.
- Frontend failures outside this change, also on develop: markdown-message quarterly table, monthly-product-trend chart,
  fa-terminology (جستجو/رمز عبور in other files), changelog glossary (an older «جستجو» entry).
