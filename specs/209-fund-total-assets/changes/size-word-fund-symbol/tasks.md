# Tasks: «ارزش صندوق اهرم» and a screen after it (BUG-159)

Status: Gate A: Approved by Kamran on 2026-12-16 — plan proposed, Gate B not approved

## Feature Folder

`209-fund-total-assets/changes/size-word-fund-symbol`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done (209 and 199 phase 1 released in v1.115.0).
- [x] Read `user-story.md` and the references it lists.
- [x] No open question in `specs/open-questions.md` blocks this spec.

## Implementation Tasks

### 1. Fund rule (A)

- [ ] `FundPortfolioIntentRules.FindFund`: a one-word alias match on a size word (`SizeOnlyWords` / `FundCategoryIntentRules.SizeWords`) does not count as a fund when another fund is named; the word is then read by `ReadWords` as a size word.
- [ ] Check the same message in `FundCategoryIntentRules.TryMatch` (category sum) so a category question with «ارزش» is not read as the fund «ارزش».

### 2. Screen beats a pending company question (B)

- [ ] `TryInterpretTechnicalScreenAsync` and `TryInterpretTechnicalRadarAsync`: step aside only when the pending action expects a slot other than `CompanyOrSymbol`; a screen/radar question never names a company, so it cannot answer that question.
- [ ] The routed turn writes the task state without the old pending action (TaskSwitched), so the next turn starts clean.

### 3. No raw English (C)

- [ ] `LlmSymbolLookupParser` and `LlmScannerQueryParser`: the "metric not recognized" clarification text in Persian («معیار «X» را نمی‌شناسم؛ مثلاً قیمت، P/E یا ارزش بازار را بپرسید.»); the learning signal keeps the term.
- [ ] `AiDialogueOutcomePolicy.IsCompatibleWithLanguage`: for fa, text with more Latin than Persian letters is not compatible (so `ComposeSystemMessage` uses the Persian standard sentence).

### 4. Records

- [ ] `specs/bugs.md` BUG-159 status → Fixed (PR link).
- [ ] `CHANGELOG.md` `## [Unreleased]` → `### Fixed`: one Persian line.

## Tests

- [ ] `FundTotalAssets209Tests`: catalog with «ارزش» + «اهرم» (AC-1, AC-2), gate run shows `fund_portfolio` and no pending action.
- [ ] `TechnicalScreen199Tests` (gate): pending disambiguation then P/E list / RSI → `technical_screen`, pending cleared (AC-3); «اولی» keeps resolving the pending (AC-4).
- [ ] `AiDialogueOutcomePolicy` tests: mixed English text with a Persian word, fa → not compatible; Persian text with «P/E» → compatible (AC-5).
- [ ] Parser tests updated for the Persian clarification text.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] Acceptance criteria in `user-story.md` all checked.
- [ ] CHANGELOG line under `[Unreleased]`.
