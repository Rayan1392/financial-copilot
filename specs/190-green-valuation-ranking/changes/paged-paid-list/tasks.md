# Tasks: paged, paid list of all-green shares

Status: Gate A: Approved by Kamran on 2026-12-07 (OQ-422–OQ-425 as proposed). Gate B: Approved by Kamran on 2026-12-07 (decision card «تأیید Gate B»).

1. [x] Application: `GreenRankingRequest(Order, Offset, Size)`, `PageSize = 5`; builder returns the page rows with
       global ranks, `Total`, `Offset`, `HasNext`; card schema version 2 (drop the full list); unit tests.
2. [x] Intent rules: range parsing («ردیف a تا b», «a تا b»), count ≤ 5, range as list signal; next-page question
       builder in one place (used by text and card); unit tests incl. «سه‌تا سبز».
3. [x] Billing: `CreditsPerPage = 3`; status unchanged; offset past the end → NoData (free); hold 3 credits before the
       read on the gate path (as OQ-140); tests for short balance and settlement.
4. [x] Text composer: page rows, «ردیف a تا b از n», next-page sentence; out-of-range sentence; OQ-193 check.
5. [x] Rewrite hints (F189) keep ranges; registry/guide price text from the constant; tests.
6. [x] Frontend: parser for schema 2, card with page line, next button (price shown), order chips asking page 1,
       picture without buttons; Vitest.
7. [x] Update Feature 190 user-story (requirements 4, 7, 8, 9, 12; superseded note) and README entry; CHANGELOG stays held (switch off).
8. [x] Build, unit + architecture tests, Vitest, typecheck at baseline; PR to develop.

## Notes

- The hold of 3 credits sits next to the OQ-140 gauge hold in `FinancialCopilotWorkflowDefinition` (semantic route).
- Next-page and order questions are worded once in `GreenRankingQuestions` and read back by the intent rules
  (round-trip unit test).
- Integration test `GreenValuationRankingBillingTests`: 3 credits settled in all three billing modes; balance 2 fails
  at the hold and releases it.
- Test run 2026-12-07: build 0 warnings; unit 7145/7150 (4 known cloud failures: Feature141DeveloperUatAuthorization ×2,
  TelegramAssistantResponseRenderer089 ×2; OptionScenario171 timing test flapped once, passes alone); architecture 45/45;
  Vitest card 8/8, other failures in untouched files; typecheck at the 37-error baseline; frontend build green.
