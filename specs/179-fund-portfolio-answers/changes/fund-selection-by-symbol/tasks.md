# Tasks: Choose the Fund by Symbol on the Import Page

Status: Gate A: Approved by Kamran on 2026-12-04 (BUG-100; the owner's message specified the correction: a fund chosen by hand is the fund the report is stored for, and no «replace» of another fund's report is offered). Gate B: Approved by Kamran on 2026-12-04 (same message, «انجامش بده» with this as priority 1)

## Feature Folder

`179-fund-portfolio-answers/changes/fund-selection-by-symbol`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] `Depends On` done (179 released in v1.48.0).
- [x] Read `user-story.md` and the code listed under References.
- [x] No open question in `specs/open-questions.md` blocks this change.

## Implementation Tasks

- [x] 1. `FundMatching.FindAllByReportName`; the preview proposes a fund only for a single match and returns `FundCandidates`.
- [x] 2. `FundImportContextBuilder` (same-month report, previous-month comparison, checks) used by the preview.
- [x] 3. `GetFundImportFundContextUseCase` + `GET …/{previewId}/fund-context?fundId=`; registered in DI.
- [x] 4. Page: `unset` fund choice with the candidates notice; reload the context on a fund change (newest answer wins); «ثبت» disabled while unset or loading; manual-choice note; funds sorted by symbol.
- [x] 5. BUG-100 in `specs/bugs.md`; `CHANGELOG.md` under `[Unreleased]` → `### Fixed`.

## Tests

- [x] Unit: three tests in `tests/FinancialCopilot.UnitTests/FundPortfolioImportUseCases179Tests.cs` (AC-01 to AC-04).
- [x] Vitest: two tests in `src/frontend/src/components/admin/__tests__/fund-portfolio-admin-page.test.tsx` (AC-01, AC-02).

## Definition Of Done

- [x] Unit, architecture and admin page tests: no failure outside `specs/test-baseline.md`.
- [x] No schema change, no migration.
- [ ] AC-05 by the owner after release.
