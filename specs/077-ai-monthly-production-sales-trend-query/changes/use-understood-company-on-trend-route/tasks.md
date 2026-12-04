# Tasks: BUG-105 — Monthly sales trend uses the understood company

Status: Gate A: Approved by Kamran on 2026-12-04 — plan proposed, Gate B not approved

## Feature Folder

`077-ai-monthly-production-sales-trend-query/changes/use-understood-company-on-trend-route`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [ ] Read `user-story.md` and `design-proposal.md`.

## Implementation Tasks

### 1. Route uses the understood company (A)
- [ ] In `FinancialCopilotWorkflowDefinition`, add one private helper `MonthlyTrendCompany(request)`:
      `SemanticFrame.Value(CompanyOrSymbol) ?? SemanticFrame.EntityCorrection?.Symbol ?? ExtractCompanySymbol(message)`.
- [ ] Use it in the monthly activity trend branch (symbol passed to the use case, gauge and no-data reply) and in
      the "Chat route selected" log line.

### 2. One vocabulary for non-company words (B)
- [ ] `MonthlyActivityTrendIntentRules`: drop entries of `StopWords` covered by `DeterministicCapabilityInterpreter.IsNonEntityWord`;
      filter candidates with `StopWords.Contains(token) || IsNonEntityWord(token)`.
- [ ] Raise `MaxSingleTokenSymbolCandidateLength` from 6 to 12.
- [ ] Mark BUG-054's change `fix-long-company-symbol-extraction` as superseded by this change.

## Tests
- [ ] Unit (`MonthlyActivityTrend077Tests`): acceptance criteria 1, 2, 3, 6 on `ExtractCompanySymbol`.
- [ ] Unit/workflow: a framed request whose `CompanyOrSymbol` is «فولاد» and message «چارت روند فروش فولاد» calls
      the fake trend use case with «فولاد» (criterion 4).
- [ ] Golden dataset (`SemanticDialogueGovernance`): add both owner questions.
- [ ] Run the touched suites, then the full `dotnet test -c Release` once; compare failures with a clean develop run.

## Definition Of Done
- [ ] Release build and tests green, no failure outside `specs/test-baseline.md` / known env-only failures.
- [ ] Acceptance criteria in `user-story.md` checked.
- [ ] `specs/bugs.md` BUG-105 and BUG-054 marked fixed.
- [ ] Persian line under `## [Unreleased]` in `CHANGELOG.md`; release per the owner's standing instructions.
