# Tasks: BUG-137 Implausible option quotes

Status: Gate A: Approved by Kamran on 2026-12-09 (Option A) — plan proposed, Gate B not approved

## Feature Folder

`168-option-comparison-answers/changes/implausible-quotes`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [x] 168 and 171 are done.
- [x] Read `user-story.md` and `design-proposal.md`.
- [x] No open question blocks this change.

## Implementation Tasks

### 1. Domain rule (Application, pure)

- [ ] `OptionComparisonPolicy.MaxPlausiblePrice(side, strike, spot)` (put → strike, call → spot) and
  `IsPlausible(price, bound)` (`price < bound`).
- [ ] `Fill(levels, quantity, askSide, maxPlausiblePrice)` skips implausible levels; returns `ImplausibleOrder` with the
  best implausible price and its volume when no plausible level exists. `TopVolume` gets the same bound.
- [ ] `OptionRowState.ImplausibleOrder`; `BuildRow` passes the bound and computes no measures for it;
  `OptionComparison.CurrentVersion` 3 → 4.

### 2. Callers

- [ ] `OptionScenarioUseCase.EntryPrice` passes the bound (AC-6).
- [ ] `OptionComparisonTextComposer`: such rows are not listed as fillable; footnote line when any exist.
- [ ] Discount alert: verify unchanged behaviour (AC-5) with a test only.

### 3. Frontend

- [ ] `OptionRowState` type + label «قیمت عرضهٔ غیرعادی»; card shows the quoted price, groups the row with the hidden
  rows, footnote line.

## Tests

- [ ] Unit: AC-1..AC-6 in `tests/FinancialCopilot.UnitTests` (new `OptionImplausibleQuotes168Tests.cs`).
- [ ] Vitest: card label/grouping (AC-7).

## Definition Of Done

- [ ] `dotnet test` Release green, no failure outside `specs/test-baseline.md`.
- [ ] `npm run lint`, `npm run test`, `npm run build` green; `typecheck` adds no error.
- [ ] Acceptance criteria all checked.
- [ ] `specs/bugs.md` BUG-137 → Fixed; backlog row for the F188 hedge table.
- [ ] CHANGELOG `[Unreleased]` Persian line (Fixed).
- [ ] PR to `develop` (not to the F196 branch).
