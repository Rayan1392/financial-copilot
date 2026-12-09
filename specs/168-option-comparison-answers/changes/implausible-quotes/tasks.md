# Tasks: BUG-137 Implausible option quotes

Status: Gate A: Approved by Kamran on 2026-12-09 (Option A) — Gate B: Approved by Kamran on 2026-12-09 (plan rev 2)

## Feature Folder

`168-option-comparison-answers/changes/implausible-quotes`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] 168 and 171 are done.
- [x] Read `user-story.md` and `design-proposal.md`.
- [x] No open question blocks this change.

## Implementation Tasks

### 1. Domain rule (Application, pure)

- [x] `OptionComparisonPolicy.MaxPlausiblePrice(side, strike, spot)` (put → strike, call → spot) and
  `IsPlausible(price, bound)` (`price < bound`).
- [x] `Fill(levels, quantity, askSide, maxPlausiblePrice)` skips implausible levels; returns `ImplausibleOrder` with the
  best implausible price and its volume when no plausible level exists. `TopVolume` gets the same bound.
- [x] `OptionRowState.ImplausibleOrder`; `BuildRow` passes the bound and computes no measures for it;
  `OptionComparison.CurrentVersion` 3 → 4.

### 2. Callers

- [x] `OptionScenarioUseCase.EntryPrice` passes the bound (AC-6).
- [x] `OptionComparisonTextComposer`: such rows are not listed as fillable; footnote line when any exist.
- [x] Discount alert: verify unchanged behaviour (AC-5) with a test only.

### 3. Trade fee 0.103%

- [x] `OptionAnswersOptions.TradeFeeRate` default and `appsettings.json` → 0.00103; fee file in `references/option-fees-candidate.md`.
- [x] Fee footnotes (168 composer `Percent(…, 2)` → 3 decimals; web card) show «۰٫۱۰۳٪».
- [x] Fixture test from the fee file through `OptionTradingCosts`; update golden tests that used the default rate.
- [x] Release note: check the server `.env` for `OptionAnswers__TradeFeeRate` at deploy.
- [x] Backlog: market-aware rates (IFB buy 0.102%) once a TSE/IFB flag is stored; open question for the fee cap.

### 4. Frontend

- [x] `OptionRowState` type + label «قیمت عرضهٔ غیرعادی»; card shows the quoted price, groups the row with the hidden
  rows, footnote line.

## Tests

- [x] Unit: AC-1..AC-6 in `tests/FinancialCopilot.UnitTests` (new `OptionImplausibleQuotes168Tests.cs`).
- [x] Vitest: card label/grouping (AC-7).

## Definition Of Done

- [x] `dotnet test` Release green, no failure outside `specs/test-baseline.md`.
- [x] `npm run lint`, `npm run test`, `npm run build` green; `typecheck` adds no error.
- [x] Acceptance criteria all checked.
- [x] `specs/bugs.md` BUG-137 → Fixed; backlog row for the F188 hedge table.
- [x] CHANGELOG `[Unreleased]` Persian line (Fixed).
- [ ] PR to `develop` (not to the F196 branch).
