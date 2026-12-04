# Tasks: BUG-105 — Monthly sales trend uses the understood company

Status: Gate A: Approved by Kamran on 2026-12-04 · Gate B: Approved by Kamran on 2026-12-04

## Feature Folder

`077-ai-monthly-production-sales-trend-query/changes/use-understood-company-on-trend-route`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Read `user-story.md` and `design-proposal.md`.

## Implementation Tasks

### 1. Route uses the understood company (A)
- [x] In `FinancialCopilotWorkflowDefinition`, add one private helper `MonthlyTrendCompany(request)`:
      `SemanticFrame.Value(CompanyOrSymbol) ?? SemanticFrame.EntityCorrection?.Symbol ?? ExtractCompanySymbol(message)`.
- [x] Use it in the monthly activity trend branch (symbol passed to the use case, gauge and no-data reply) and in
      the "Chat route selected" log line.

### 2. One vocabulary for non-company words (B)
- [x] `MonthlyActivityTrendIntentRules`: drop entries of `StopWords` covered by `DeterministicCapabilityInterpreter.IsNonEntityWord`;
      filter candidates with `StopWords.Contains(token) || IsNonEntityWord(token)`.
- [x] Raise `MaxSingleTokenSymbolCandidateLength` from 6 to 12.
- [x] Mark BUG-054's change `fix-long-company-symbol-extraction` as superseded by this change.

## Tests
- [x] Unit (`MonthlyActivityTrend077Tests`): acceptance criteria 1, 2, 3, 6 on `ExtractCompanySymbol`.
- [x] Unit (`Bug105MonthlyTrendUnderstoodCompanyTests`): a framed request whose `CompanyOrSymbol` is «فولاد» and message «چارت روند فروش فولاد» calls
      the fake trend use case with «فولاد» (criterion 4).
- [x] Golden dataset (`SemanticDialogueGovernance`): add both owner questions.
- [x] Run the touched suites, then the full `dotnet test -c Release` once; compare failures with a clean develop run.

## Definition Of Done
- [x] Release build and tests green, no failure outside `specs/test-baseline.md` / known env-only failures.
- [x] Acceptance criteria in `user-story.md` checked.
- [x] `specs/bugs.md` BUG-105 and BUG-054 marked fixed.
- [x] Persian line under `## [Unreleased]` in `CHANGELOG.md`; release per the owner's standing instructions.

## Notes on implementation
- Order in the route: Feature 178 `EntityCorrection.Symbol` first, then the frame's valid `CompanyOrSymbol`, then the
  text parser. Both frame values are the same canonical symbol when a correction exists; keeping the correction first
  preserves Feature 178 exactly.
- `MonthlyActivityTrend077Tests.Feature113_CanonicalAlias_UnknownSymbolPreservesTrendRouting` asserted that the
  7-letter «نامعتبر» yields no symbol only because of the old 6-letter limit; it now expects «نامعتبر» (the resolver
  decides it names no company). Intent routing assertion unchanged.
- Verification (2026-12-04, cloud container): unit 6510 passed / 4 failed, the same 4 fail on clean develop 2c25bf9
  (Feature141 UAT authorization ×2, TelegramAssistantResponseRenderer089 ×2, env-only); architecture 45/45;
  integration 45 failures, identical list on clean develop.
