# Tasks: Complete Import of Multi-Sheet Fund Portfolio Workbooks (BUG-110)

Status: Gate A: Approved by Kamran on 2026-12-05 · Gate B: Approved by Kamran on 2026-12-05 (decision card «تأیید Gate B»)

## Feature Folder

`179-fund-portfolio-answers/changes/multi-sheet-import`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] `Depends On` done (BUG-107, BUG-109, unresolved-backfill released in v1.58.0–v1.59.0).
- [x] Read `user-story.md`, `design-proposal.md` and the references.
- [x] No open question blocks this spec (OQ-371 affects only the Gate C "before" column).

## Implementation Tasks

### 1. Domain rules

- [x] 1.1 `FundDisclosureRowLabel`: `CarryIn` / `CarryOut` kinds, carry prefixes with or without «جمع» before the «جمع» test; «جمع کل», «جمع نهایی» stay `Total`.
- [x] 1.2 `FundDisclosureSection.CommodityCertificates`; `FundInstrumentKindRule` maps it to `CommodityCertificate`.

### 2. Reader (`MonthlyDisclosureWorkbookReader`)

- [x] 2.1 Header labels skip unit-only texts; non-rial unit → `HOLDINGS_UNIT_NOT_RIAL` (Error). Same for deposits.
- [x] 2.2 Read all holdings sheets; section runs per role; layout inherited by a header-less continuation sheet; remove `EXTRA_EQUITY_SHEET`.
- [x] 2.3 Carry rows skipped; labeled and unlabeled totals end the sheet's section.
- [x] 2.4 Completeness: carry chain and final totals for value, purchase cost, sale proceeds (`CARRY_CHAIN_MISMATCH`, `SECTION_TOTAL_MISMATCH`, Error); `HOLDINGS_SHEET_NOT_READ`; deposits and commodity totals.
- [x] 2.5 Commodity sheet classification (title before fixed-income words; or all item names are commodity names).

### 3. Application

- [x] 3.1 Card: `FundPortfolioMix.CommodityCertificates`; commodity outside equity counts, concentration and movements; completeness note from report issues.
- [x] 3.2 `FundPortfolioTextComposer`: commodity bucket and completeness note.
- [x] 3.3 Import preview summary counts commodity section; admin funds table flag for completeness errors.
- [x] 3.4 `RebuildStoredFundReportsUseCase` (dry-run / apply / result rows), new store port; reuse `FundLineResolution` and `CommitImportAsync` with a rebuild flag (same hash, supersedes active, history «StoredReportRebuilt»).
- [x] 3.5 `CodalLetterSkipPolicy`: blocked-only letters are not settled.

### 4. Infrastructure / database

- [x] 4.1 `FundPortfolioReports` unique `(ProviderName, FileSha256)` filtered on `IsActive`; `FindReportByFileAsync` prefers the active row; migration `Change179MultiSheetRebuild`.
- [x] 4.2 EF store for the rebuild (active reports, stored line/deposit fingerprint, apply through the import commit).

### 5. API and frontend

- [x] 5.1 `POST /api/v1/admin/fund-portfolio-imports/rebuild` `{apply}` (admin policy), CSV in the client.
- [x] 5.2 Admin page section «بازخوانی کامل از فایل ذخیره‌شده» and badge «جمع نمی‌خواند».
- [x] 5.3 Card: mix segment «گواهی سپرده کالایی», completeness note; chat payload type + guard.

## Tests

- [x] T1 Fixture `tests/FinancialCopilot.UnitTests/Fixtures/FundPortfolio/tekpad-1405-08.xlsx` (public Codal report, as OQ-367 for Ebtekar); golden tests AC-01–AC-03 with expected values read from the workbook's cells by the test.
- [x] T2 Synthetic workbooks (built in the test): AC-04 cases.
- [x] T3 Row-label unit tests (carry / total / placeholder).
- [x] T4 Rebuild use case with fakes: changed / unchanged / idempotent / mappings kept (AC-05, AC-06); PostgreSQL integration test for the filtered index and supersede.
- [x] T5 Regression: Ebtekar, BUG-109, Atlas, Ahrom (AC-07).
- [x] T6 Frontend: card mix segment and note; admin rebuild section.

## Definition Of Done

- [x] `dotnet test` Release green, no failure outside `specs/test-baseline.md` (env-only failures compared with a clean develop worktree).
- [x] `dotnet ef migrations has-pending-model-changes --context FinancialProviderDbContext` clean.
- [x] Frontend `npm run lint`, `npm run test`, `npm run build` green; no new typecheck errors.
- [x] AC-01–AC-07 checked; AC-08 after release with the owner (Gate C).
- [~] AC-08 (Gate C) open until the release is deployed and the owner rebuilds production.
- [x] `specs/bugs.md` BUG-110 status, `specs/README.md`, `docs/` fund-portfolio sections, CHANGELOG `[Unreleased]` Persian line.
- [x] Income-sheet continuation → `specs/backlog.md`.

## Implementation Notes (2026-12-05)

- 3.5: `ImportRefused` stays a settled outcome for new runs (a blocked file is not downloaded again every day); the
  migration `Change179MultiSheetRebuild` marks the existing `ImportRefused` fetch items unsettled once, so the next
  «دریافت از کدال» retries the files the old reader blocked.
- Completeness codes (`SECTION_TOTAL_MISMATCH`, `CARRY_CHAIN_MISMATCH`, `HOLDINGS_SHEET_NOT_READ`) drive the card note
  and the admin badge, not `NeedsReview`: Ebtekar and Ahrom already carry an unrelated `HOLDINGS_HEADER_LAYOUT` Error for
  empty template sheets (same on develop v1.59.0).
- Tests: unit `FundPortfolioMultiSheet110Tests` (13), PostgreSQL `FundPortfolioMultiSheet110PostgreSqlTests` (2: import
  of every page + same file again; rebuild of a first-page-only report as a new revision, once), frontend
  `fund-stored-rebuild-panel.test.tsx` (3) and one card test.
