# Tasks: Mistyped Symbols and Fund Names in the Fixed-Rule Chat Capabilities

Status: Gate A: Approved by Kamran on 2026-12-04 (BUG-100; «گیت Aوگیت B مورد تایید هستند.» after the proposal and plan). Gate B: Approved by Kamran on 2026-12-04 (same message)

## Feature Folder

`178-chat-question-understanding/changes/typo-path-for-fixed-rule-capabilities`

Branch: `fix/099-symbol-typo-fund-capabilities`.

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] `Depends On` done: 178 slice 1, 179, 180 and 182 released (182 in v1.51.0).
- [x] Read `user-story.md`, the code listed under References and change `bare-symbol-typo` (the same pattern for the bare-ticker card).
- [x] No open question in `specs/open-questions.md` blocks this change.

## Implementation Tasks

### 1. Fund holders and major shareholders: typo path before the model (plan item 1)

- [x] 1.1 Failing tests first (fakes only): «کدام صندوق ها شکل دارند؟» → شگل, «کدام صندوق‌ها فنلی دارند» → فملی, «چه صندوق‌هایی ککهر دارند» → کگهر, «سهامداران عمده فولد» → فولاد; the model fake records no call (AC-01, AC-02).
- [x] 1.2 `FundHoldersIntentRules` and `MajorShareholdersIntentRules`: when the question shape matches but the symbol word is not an exact symbol, return the shape with the typed word as an unresolved mention (instead of no match). — done as a flag on the match (`FundHoldersMatch.MistypedShare`; major shareholders returns its match), with the acceptance rule of the user story's Assumptions.
- [x] 1.3 `ConversationDialogueGate.PrepareAsync`: for such a match, apply `SymbolCorrectionPolicy`; on Accept or Ask hand the turn to the Feature 178 path with the capability and the typed word, before the model. With no close symbol keep today's route (fund holders: model, then fallback rules). — done with the narrower rule recorded in the user story's Assumptions («Mistyped symbol, implemented rule») instead of plain Accept/Ask; fund holders: `MatchMistypedShareAsync` before the model, exact and free wordings keep the model first.
- [x] 1.4 Credits: "did you mean" and not-found turns charge 0 credits; an accepted correction is charged like the capability's normal answer (AC-03).
- [x] 1.5 Join the shared lists in `FinancialCopilotWorkflowDefinition`: the Feature 141 fallback exclusion for 178 candidate turns of these capabilities.

### 2. Picking a suggestion continues the same capability (plan item 2)

- [x] 2.1 Failing tests first: the "did you mean" turn of 1.1, then the `ChooseEntity` option → the same capability's answer, while the pending action of the previous turn is active (the BUG-089 pattern) (AC-04).
- [x] 2.2 `RecordOutcomeAsync`: record `fund_holders` and `major_shareholders` frames with their own capability, so the pending question stays theirs.
- [x] 2.3 The option's message is answered by the capability's fixed rule (exact symbol now), not by the pending action of another capability.

### 3. Fund portfolio: similarity matching of fund names (plan item 3)

- [x] 3.1 Failing tests first: a fund-portfolio question with a mistyped fund alias from the test fakes → correction notice and fund card, or at most three fund options; picking an option opens that fund's card (AC-05).
- [x] 3.2 `FundPortfolioIntentRules` / `FundPortfolioMatcher`: when the question shape matches and no alias matches exactly, compare the fund aliases by `SymbolSimilarity` with the 178 correction rule (Accept, Ask, none).
- [x] 3.3 Offer fund options with the 178 button mechanism (`ChooseEntity`, the question rewritten with the fund's alias); 0 credits for the options turn.
- [x] 3.4 If the fund options cannot use the 178 button mechanism (for example because `ChooseEntity` carries only a company), stop task 3.3, record an open question in `specs/open-questions.md` and the user story's Assumptions, and ask the owner before choosing another mechanism. — not needed: `ChooseEntity` carries the fund (`FundNameCorrection` builds the candidates).
- [x] 3.5 Keep: «کدام صندوق‌ها …» questions are not taken by the fund-portfolio matcher (Feature 180 collision rule).

### 4. Rule for future capabilities (plan item 4)

- [x] 4.1 Contract test: enumerate the capability registry's capabilities with a symbol, company or fund slot; each needs a typo example with its expected outcome (correction, options or not-found), checked through the gate with fakes, or an entry on an explicit exemption list that names its `specs/backlog.md` row (AC-07).
- [x] 4.2 Exemption list: the early matchers already listed in the Feature 178 row of `specs/backlog.md` (valuation gauges, options, production and sales, symbol snapshot, technical analysis) where they do not yet have the behavior; no new backlog row for them. — exempted: the four option analytics capabilities (Feature 178 early-matcher row) and `symbol_pair_within_industry`, `industry_relative_valuation_summary` (new backlog row 11). Valuation gauges, option comparison, production and sales, the symbol card and technical analysis pass the contract and are not exempted.
- [x] 4.3 Rule in `specs/FEATURE_DEVELOPMENT_WORKFLOW.md` (Phase 2 — Solution Design) linking this change (AC-08).

### 5. Regression tests (plan item 5)

- [x] 5.1 Existing tests stay green: `FundHolders180Tests`, `MajorShareholders182Tests`, `FundPortfolioCard179Tests`, `Feature178BareSymbolTypoTests`, `Feature178ChatQuestionUnderstandingTests`, `ProductionSalesTrend077RoutingTests` (AC-06).
- [x] 5.2 Exact symbols (شگل, فملی, کگهر, فولاد) and a word with no close symbol keep today's route (AC-06).
- [x] 5.3 Fakes only: no live OpenAI or other model call, no database.

### 6. Records

- [x] 6.1 BUG-100 row in `specs/bugs.md`.
- [x] 6.2 Backlog row: the generic unsupported reply charges 1 credit after a model call.
- [x] 6.3 `CHANGELOG.md` Persian line under `[Unreleased]` → `### Fixed`.
- [x] 6.4 Update the BUG-100 status when the fix is done.

## Tests

- [x] Unit: the tests of 1.1, 2.1, 3.1, 4.1 and 5.2 in `tests/FinancialCopilot.UnitTests` (file names chosen by the implementer).
- [x] Architecture tests unchanged and green.

## Definition Of Done

- [~] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`. — not run in full: unit (related filter) and architecture tests green; integration tests not run (coordinator's instruction).
- [x] No frontend, Telegram or API contract change; no schema change, migration or switch.
- [x] AC-01 – AC-08 checked in `user-story.md`; AC-09 by the owner after release.
- [x] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`; defects found → `specs/bugs.md`.

## Verification Notes (2026-12-04)

- Build: `dotnet build src/backend/FinancialCopilot.sln -c Release` — 0 warnings, 0 errors.
- Unit, related filter (`SymbolTypoContract100|SymbolTypoFixedRules100|FundHolders180|MajorShareholders182|Feature178|FundPortfolio|ProductionSalesTrend077|SymbolSnapshot156`): 616 passed, 0 failed. Of these: `SymbolTypoFixedRules100Tests` 29, `SymbolTypoContract100Tests` 23 (21 typo examples, the coverage check, the exemption check), `FundPortfolioTypo100Tests` 9.
- Architecture: `tests/FinancialCopilot.ArchitectureTests` 45/45.
- Failing first: with the new early fund holders step disabled, the four fund holders typo cases (شکل, فنلی, ککهر, فولد) failed (routed to the model's wrong answer); with it, they pass.
- Contract coverage: 27 registry capabilities with a `symbol`/`symbols` slot or the fund card; 21 have a typo example (13 chosen by the model, 8 by the gate's fixed rules), 6 are exempted with their backlog rows (see 4.2).
- Fakes only: the model is a counting fake; no database (EF Core in-memory provider for the unused tables); no live OpenAI call.
- Not run: integration tests; the owner's production check (AC-09).

