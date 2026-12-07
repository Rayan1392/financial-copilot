# Tasks: paged, paid list of all-green shares

Status: Gate A: Approved by Kamran on 2026-12-07 (OQ-422–OQ-425 as proposed). Gate B: Approved by Kamran on 2026-12-07 (decision card «تأیید Gate B»).

1. [ ] Application: `GreenRankingRequest(Order, Offset, Size)`, `PageSize = 5`; builder returns the page rows with
       global ranks, `Total`, `Offset`, `HasNext`; card schema version 2 (drop the full list); unit tests.
2. [ ] Intent rules: range parsing («ردیف a تا b», «a تا b»), count ≤ 5, range as list signal; next-page question
       builder in one place (used by text and card); unit tests incl. «سه‌تا سبز».
3. [ ] Billing: `CreditsPerPage = 3`; status unchanged; offset past the end → NoData (free); hold 3 credits before the
       read on the gate path (as OQ-140); tests for short balance and settlement.
4. [ ] Text composer: page rows, «ردیف a تا b از n», next-page sentence; out-of-range sentence; OQ-193 check.
5. [ ] Rewrite hints (F189) keep ranges; registry/guide price text from the constant; tests.
6. [ ] Frontend: parser for schema 2, card with page line, next button (price shown), order chips asking page 1,
       picture without buttons; Vitest.
7. [ ] Update Feature 190 user-story (requirements 4, 7, 12) and README entry; CHANGELOG stays held (switch off).
8. [ ] Build, unit + architecture tests, Vitest, typecheck at baseline; PR to develop.
