# Tasks: hedge profiles, floor wording, implied volatility, longer-expiry facts

Status: Gate A approved by Kamran 2026-12-17 15:57 UTC («گیت A مورد تایید است»); Gate B approved by Kamran 2026-12-17 15:58 UTC («گیت B هم مورد تاییده بعدش ادامه بده»). Scope = design phases 1–2; phase 0 replay pending production data (OQ-621).

## Feature Folder

`188-protective-put-planner/changes/hedge-profiles-and-explainability`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On changes are merged into develop.
- [x] Read `user-story.md`, `design-proposal.md` and their references.
- [x] OQ-617–621 answered at Gate A.

## Implementation Tasks

### 1. Domain

- [x] 1.1 `HedgeCostLevel.VeryHigh` from policy `VeryHighAnnualCost` (0.60); `TierOf` treats it as High.
- [x] 1.2 `HedgeAssessment`: `ExerciseFloorRial`, `TimeValueRial`, `ImpliedVolatility` (with market inputs).
- [x] 1.3 `HedgeProfiles` on `ExpiryPresentation` (policy `BalancedProtectionShare` 0.90).
- [x] 1.4 `HedgePresentationResult.LongerExpiry` (policy `LongerExpiryDaysFactor` 1.5, `LongerExpiryCostFactor` 1.10).

### 2. Application

- [x] 2.1 `OptionHedgeEffectivenessOptions` new values + validation.
- [x] 2.2 Payload additive fields: plan `exerciseFloorRial`, `timeValueRial`, `impliedVolatility`; expiry `profiles`;
      insight `longerExpiry`; cost level `very_high`.
- [x] 2.3 Text composer: locked sentence, IV in fair line, «بسیار بالا», profile lines, longer-expiry line.

### 3. Frontend

- [x] 3.1 Types and labels (`option-hedge-insight.ts`), very-high cost chip, locked sentence, IV.
- [x] 3.2 Profile table in the card (desktop columns, phone stacked), longer-expiry line.
- [x] 3.3 Hedge guide: profiles, implied volatility, exercise floor.

### 4. Docs

- [x] 4.1 OQ-617–621 in `specs/open-questions.md`; link in `specs/README.md`; CHANGELOG `[Unreleased]` Changed line.

## Tests

- [x] T1 Domain: profiles (dominance, ρ boundary, merge, Limited fallback), very-high level, IV, exercise floor, longer expiry.
- [x] T2 Reconstruction of the اهرم 39,500 case (AC-9).
- [x] T3 Composer: locked sentence, fair line with IV, profile lines, longer-expiry line, old payload unchanged.
- [x] T4 Existing hedge unit, solver oracle and architecture tests green; frontend lint, build, vitest, hedge browser test. (Solver oracle project not re-run: solver code untouched.)

## Definition of Done

- [x] Build green, tests green (no failure outside `specs/test-baseline.md`), ACs met, docs updated, no new warnings.
- [~] Phase 0 replay report (needs the stored answer payload / book-probe data from production).
