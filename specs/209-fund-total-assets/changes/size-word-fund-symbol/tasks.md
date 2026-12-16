# Tasks: «ارزش صندوق اهرم» and a screen after it (BUG-159)

Status: Gate A: Approved by Kamran on 2026-12-16 — Gate B: Approved by Kamran on 2026-12-16 (card)

## Feature Folder

`209-fund-total-assets/changes/size-word-fund-symbol`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done (209 and 199 phase 1 released in v1.115.0).
- [x] Read `user-story.md` and the references it lists.
- [x] No open question in `specs/open-questions.md` blocks this spec.

## Implementation Tasks

### 1. Fund rule (A)

- [x] `FundPortfolioIntentRules.FindFund`: a one-word alias match on a size word (`SizeOnlyWords` / `FundCategoryIntentRules.SizeWords`) does not count as a fund when another fund is named; the word is then read by `ReadWords` as a size word.
- [x] Check the same message in `FundCategoryIntentRules.TryMatch` (category sum) so a category question with «ارزش» is not read as the fund «ارزش».

- [x] Follow-up (prod retest 2026-12-16, v1.118.0): a matched alias that starts with «صندوق» («صندوق اهرم» in prod) gives up that word as the trigger, so `ReadWords` reads the size words around the name. Tests use prod's stored aliases.

### 2. Screen beats a pending company question (B)

- [x] `TryInterpretTechnicalScreenAsync` and `TryInterpretTechnicalRadarAsync`: step aside only when the pending action expects a slot other than `CompanyOrSymbol`; a screen/radar question never names a company, so it cannot answer that question.
- [x] The routed turn writes the task state without the old pending action (TaskSwitched), so the next turn starts clean.

### 3. No raw English (C)

- [x] `LlmSymbolLookupParser` and `LlmScannerQueryParser`: the "metric not recognized" clarification text in Persian («معیار «X» را نمی‌شناسم؛ مثلاً قیمت، P/E یا ارزش بازار را بپرسید.»); the learning signal keeps the term.
- [x] `AiDialogueOutcomePolicy.IsCompatibleWithLanguage`: for fa, text with more Latin than Persian letters is not compatible (so `ComposeSystemMessage` uses the Persian standard sentence).

### 4. Records

- [x] `specs/bugs.md` BUG-159 status → Fixed (PR link).
- [x] `CHANGELOG.md` `## [Unreleased]` → `### Fixed`: one Persian line.

## Tests

- [x] `FundTotalAssets209Tests`: catalog with «ارزش» + «اهرم» (AC-1, AC-2), gate run shows `fund_portfolio` and no pending action.
- [x] `TechnicalScreen199Tests` (gate): pending disambiguation then P/E list / RSI → `technical_screen`, pending cleared (AC-3); «اولی» keeps resolving the pending (AC-4).
- [x] `AiDialogueOutcomePolicy` tests: mixed English text with a Persian word, fa → not compatible; Persian text with «P/E» → compatible (AC-5).
- [x] Parser tests updated for the Persian clarification text.

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [x] Acceptance criteria in `user-story.md` all checked.
- [x] CHANGELOG line under `[Unreleased]`.
