# Tasks: Read Monthly Portfolio Workbooks of Non-Equity Funds (BUG-116)

Status: Gate A: Approved by Kamran on 2026-12-07 — plan proposed, Gate B not approved

## Feature Folder

`179-fund-portfolio-answers/changes/nonequity-workbooks`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [ ] `multi-sheet-import` and `unlisted-funds` are released (v1.61.0).
- [ ] Read `user-story.md`, `design-proposal.md`, the referenced code.
- [ ] No open question blocks this spec (OQ-416 does not).

## Implementation Tasks

### 1. Fixtures and safety net (before any reader change)

- [ ] T1 Bring the 36 files from the owner's PC; copy all to `/mnt/project-files/nonequity-workbooks/fixtures/`.
- [ ] T2 Commit ~12 fixtures under `tests/FinancialCopilot.UnitTests/Fixtures/FundPortfolio/codal-1405-08/`: سیلور (A empty),
      وبازار (A «طی آبان ماه»), اندوخته (B no equity, date on deposits), گارانتی (C «به تاریخ … آبان»), نارین (C 08/31),
      نورا (C end-date only), فرا الگوریتم (C hidden stale sheet), صدف (D), هورسان (E `.xls`), دارا یکم, دریا, رخش, سلام.
- [ ] T3 Snapshot test: serialize the develop reader's output (period, lines with amounts, deposits, total assets,
      issue codes) for دریا، رخش، سلام + Ahrom, Atlas, Ebtekar, Tekpad into `*.snapshot.json`; assert equality (FR-12).

### 2. Workbook access (Infrastructure)

- [ ] T4 `WorkbookFormat.Detect` (FR-1) and an `IWorkbookCells`-style internal abstraction over sheets (name, raw
      name, hidden, cells) implemented by `XlsxWorkbookPackage` and new `XlsWorkbookPackage` (ExcelDataReader 3.9.0,
      `CodePagesEncodingProvider` registered once; VBA storage refused; same limits) (FR-2).
- [ ] T5 Read `state` of `<sheet>` (hidden / veryHidden) in `XlsxWorkbookPackage.ReadSheets` (FR-4).
- [ ] T6 Real-cell limit counting; per-sheet limit failure → `SheetLimitExceededException` caught by the reader as
      `SHEET_SKIPPED_LIMIT` (FR-3).

### 3. Reader (`MonthlyDisclosureWorkbookReader`)

- [ ] T7 Sheet-name normalization helper (FR-5); hidden sheets → role `Hidden`, Info `HIDDEN_SHEETS_IGNORED` (FR-4).
- [ ] T8 Change-block titles with month names (FR-6).
- [ ] T9 Header detection without data rows; column-number row; `HOLDINGS_TABLE_EMPTY` (FR-7).
- [ ] T10 Period candidates from every visible portfolio sheet, all date forms, clamping, majority + conflict
      warnings; one-date date row (FR-8, FR-9).
- [ ] T11 Blocking rule for missing equity / unread equity header (FR-10).
- [ ] T12 Issue codes into `FundDisclosureIssueCodes` with Persian messages; admin preview shows them (no UI change needed beyond text).

### 4. Entry points

- [ ] T13 `PreviewFundPortfolioImportUseCase`: format by content, not extension (FR-13).
- [ ] T14 Admin upload controller endpoint for the monthly import: accept `.xls` + `application/vnd.ms-excel` (FR-13).
- [ ] T15 Frontend `fund-portfolio-admin-page.tsx`: `accept` and drop-zone text (FR-13); Vitest updated.
- [ ] T16 `CodalFundDisclosureClient.DownloadAsync` accepts both signatures; `CodalFetchUseCases` keeps the detected
      extension in the file name (FR-14).
- [ ] T17 `FundPortfolioPersistenceServices` stores with the detected extension; rebuild / reprocess pass the
      stored bytes unchanged (FR-15).
- [ ] T18 `CodalAttachmentPageParser` HTML-decodes `onclick`; fixture page of 2026-12-06 (FR-16).

### 5. Docs

- [ ] T19 `specs/bugs.md` BUG-116, `specs/open-questions.md` OQ-413–416, `specs/README.md` index line,
      `docs/fund-portfolio-source-policy.md` (`.xls`, hidden sheets, period rule), CHANGELOG `[Unreleased]` Persian line.

## Tests

- [ ] Unit: one test per category fixture (AC-01), hidden sheets (AC-03), Dara Yekom (AC-04), limits (AC-05),
      `.xls` vs `.xlsx` equality for هورسان (AC-06), regression snapshots (AC-07), consistency checks on an edited
      in-memory copy (AC-08), Codal client + attachment page (AC-09), rebuild of an `.xls` report (AC-10), format
      detection, date forms (table-driven), block titles.
- [ ] Opt-in: `FUND_PORTFOLIO_CODAL_SAMPLES` folder → all 36 files, no Blocking, period in Aban 1405 (AC-02); skipped when unset.
- [ ] Frontend: upload accept / text.

## Definition Of Done

- [ ] `dotnet test` Release green, no failure outside `specs/test-baseline.md` (stage explicit paths; full runs write specs/141 artifacts).
- [ ] `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green.
- [ ] Acceptance criteria in `user-story.md` checked; AC-02 run on the owner's 36 files.
- [ ] Docs and CHANGELOG updated.
