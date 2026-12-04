# Tasks: Read Codal Portfolio Workbook Variants

Status: Gate A: Approved by Kamran on 2026-12-04 (BUG-099; the owner's message gave the five corrections and the tests to write). Gate B: Approved by Kamran on 2026-12-04 (same message)

## Feature Folder

`179-fund-portfolio-answers/changes/codal-workbook-variants`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] `Depends On` done (179 released in v1.48.0).
- [x] Read `user-story.md` and the code listed under References.
- [x] No open question in `specs/open-questions.md` blocks this change.

## Implementation Tasks (`MonthlyDisclosureWorkbookReader`)

- [x] 1. `IsPortfolioWord` («پرتفو» / «پورتفو») in the portfolio test and the cover test of `Classify`.
- [x] 2. `SectionTitleRole` / `RoleOfTitle`: the role from the numbered «سرمایه گذاری در …» title; the fallback skips the first row and texts starting with «صندوق».
- [x] 3. `IsChangesTitle`: «تغییرات طی دوره» or «طی دوره»; «طی دوره» added to the block titles skipped as column labels.
- [x] 4. `ReadHoldings` returns whether it read the sheet; `EQUITY_SHEET_NOT_FOUND` is a Warning when a FundUnits or FixedIncome sheet was read.
- [x] 5. `SheetGrid.TryNumber`: a dash cell is zero.
- [x] 6. BUG-099 in `specs/bugs.md`; requirement 3 of `specs/179-fund-portfolio-answers/user-story.md` points here; `CHANGELOG.md` under `[Unreleased]` → `### Fixed`.

## Tests

- [x] Unit: `tests/FinancialCopilot.UnitTests/FundMonthlyDisclosureCodalVariants099Tests.cs` — small generated workbooks for AC-01 to AC-05. Seven of its eight tests fail on the old reader; the no-holdings case is the regression for the blocking path.
- [x] Existing Feature 179 tests unchanged (AC-06).

## Definition Of Done

- [x] Unit and architecture tests: no failure outside `specs/test-baseline.md` (see the PR for the run).
- [x] No schema change, no migration, no frontend change.
- [ ] AC-07 by the owner after release.
