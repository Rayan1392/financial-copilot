# Tasks: hedge answer separates protection from cost, fair price, lost upside, clearer terms

Status: Gate A: Approved by Kamran on 2026-12-14 — plan proposed, Gate B not approved

## Feature Folder

`188-protective-put-planner/changes/hedge-cost-and-wording`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [ ] Depends On changes are released (v1.71.0, v1.82.0, v1.83.0).
- [ ] Read `user-story.md`, `design-proposal.md` and their references.
- [ ] No open question blocks this change (OQ-537–540 answered at Gate A).

## Implementation Tasks

### 1. Domain (`Domain/Financial/Options/Hedging`)

- [ ] 1.1 `HedgeAssessor.Assess`: verdict from G1/G2/G4; new `HedgeCostLevel { Reasonable, High }` from G3; `Shortfalls`
      keeps every failed gate (Expensive included) for the reasons list.
- [ ] 1.2 `HedgeAssessment`: `UpsideBreakevenPriceRial` (whole position at expiry, exact on the piecewise-linear P&L),
      `PriceLocked` (floor ≥ `LockedFloorRatio` × today, policy default 0.97).
- [ ] 1.3 `HedgeMarketReference(decimal Volatility, double Rate)` optional input to `HedgePresentation.Present` and
      `Assess`; `FairPremiumRatio` = Σ ask·shares ÷ Σ BSM put(spot, strike, days, rate, σ)·shares, null without input.
- [ ] 1.4 `HedgePresentation`: main plan / default expiry use the new verdict (no rule change); record the 14-day
      rationale on `MinimumDisplayDays`.

### 2. Application

- [ ] 2.1 `ProtectivePutHedgeUseCase`: pass HV90 and the log rate (same source as the scenario estimate) to the insight mapper.
- [ ] 2.2 `OptionHedgePlanView` additive fields: `CostLevel`, `FairPremiumRatio?`, `HistoricalVolatility?`,
      `UpsideBreakevenRial?`, `UpsideBreakevenRise?`, `PriceLocked`; mapper fills them.
- [ ] 2.3 `OptionHedgeEffectivenessOptions.LockedFloorRatio` (0.97, validated in (0, 1.2]).
- [ ] 2.4 `OptionHedgeTextComposer`: «قدرت پوشش» + «هزینهٔ پوشش» lines, fair-price line, locked sentence, new
      breakeven and «معادل سالانه» wording; keep ≤ 14 lines (D2/D3 lines replace the breakeven line when short).

### 3. Frontend (`src/frontend`)

- [ ] 3.1 `option-hedge-insight.ts/.tsx`: protection verdict banner + cost chip, fair-price line, locked sentence,
      upward breakeven in «جزئیات محاسبه»; fall back to the stored verdict when `costLevel` is absent.
- [ ] 3.2 `option-hedge.ts` / card: «قابل خرید» row status and «قابل خرید (N قرارداد)».
- [ ] 3.3 `hedge-guide/content.ts`: verdict, cost, fair price, locked price, breakeven sections.

### 4. Docs

- [ ] 4.1 188 `design-proposal.md`: 14-day rationale; this change linked from `specs/README.md`.
- [ ] 4.2 CHANGELOG `[Unreleased]` Changed line (Persian).

## Tests

- [ ] Unit: `HedgeCostAndWording188Tests` — اهرم fixture (AC-1), G1/G2/G4 cases (AC-2), fair ratio with/without
      inputs and the ±5% band (AC-3), locked vs OTM (AC-4), exact upward breakeven (AC-5).
- [ ] Unit: existing `HedgeAssessment188Tests`, `HedgeAnswerClarity188Tests`, `HedgeTargets188Tests` updated only where
      the verdict changes because of G3; goldens and property tests untouched and green (AC-8).
- [ ] Text: composer tests for wording and line count (AC-6, AC-8).
- [ ] Frontend: Vitest for the card (new and saved payloads, AC-7), banned-words test over hedge strings and guide (AC-6);
      `npm run test:option-hedge-answer-browser`.

## Definition Of Done

- [ ] `dotnet test` green (unit, integration, architecture) with no failure outside `specs/test-baseline.md`.
- [ ] `npm run lint`, `npm run test`, `npm run build` green; typecheck adds no error.
- [ ] Acceptance criteria checked; docs and CHANGELOG updated; PR into develop.
