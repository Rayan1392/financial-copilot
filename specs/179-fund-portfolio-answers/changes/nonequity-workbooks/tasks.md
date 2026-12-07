# Tasks: Read Monthly Portfolio Workbooks of Non-Equity Funds (BUG-116)

Status: Gate B: Approved by Kamran on 2026-12-07 (decision card «تأیید Gate B»)

## Feature Folder

`179-fund-portfolio-answers/changes/nonequity-workbooks`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] `multi-sheet-import` and `unlisted-funds` are released (v1.61.0).
- [x] Read `user-story.md`, `design-proposal.md`, the referenced code.
- [x] No open question blocks this spec (OQ-421 does not).

## Implementation Tasks

### 1. Fixtures and safety net (before any reader change)

- [x] T1 Bring the 36 files from the owner's PC; copy all to `/mnt/project-files/nonequity-workbooks/fixtures/`.
- [x] T2 Commit ~12 fixtures under `tests/FinancialCopilot.UnitTests/Fixtures/FundPortfolio/codal-1405-08/`: سیلور (A empty),
      وبازار (A «طی آبان ماه»), اندوخته (B no equity, date on deposits), گارانتی (C «به تاریخ … آبان»), نارین (C 08/31),
      نورا (C end-date only), فرا الگوریتم (C hidden stale sheet), صدف (D), هورسان (E `.xls`), دارا یکم, دریا, رخش, سلام.
- [x] T3 Snapshot test: serialize the develop reader's output (period, lines with amounts, deposits, total assets,
      issue codes) for دریا، رخش، سلام + Ahrom, Atlas, Ebtekar, Tekpad into `*.snapshot.json`; assert equality (FR-12).

### 2. Workbook access (Infrastructure)

- [x] T4 `WorkbookFormat.Detect` (FR-1) and an `IWorkbookCells`-style internal abstraction over sheets (name, raw
      name, hidden, cells) implemented by `XlsxWorkbookPackage` and new `XlsWorkbookPackage` (ExcelDataReader 3.9.0,
      `CodePagesEncodingProvider` registered once; VBA storage refused; same limits) (FR-2).
- [x] T5 Read `state` of `<sheet>` (hidden / veryHidden) in `XlsxWorkbookPackage.ReadSheets` (FR-4).
- [x] T6 Real-cell limit counting; per-sheet limit failure → `SheetLimitExceededException` caught by the reader as
      `SHEET_SKIPPED_LIMIT` (FR-3).

### 3. Reader (`MonthlyDisclosureWorkbookReader`)

- [x] T7 Sheet-name normalization helper (FR-5); hidden sheets → role `Hidden`, Info `HIDDEN_SHEETS_IGNORED` (FR-4).
- [x] T8 Change-block titles with month names (FR-6).
- [x] T9 Header detection without data rows; column-number row; `HOLDINGS_TABLE_EMPTY` (FR-7).
- [x] T10 Period candidates from every visible portfolio sheet, all date forms, clamping, majority + conflict
      warnings; one-date date row (FR-8, FR-9).
- [x] T11 Blocking rule for missing equity / unread equity header (FR-10).
- [x] T12 Issue codes into `FundDisclosureIssueCodes` with Persian messages; admin preview shows them (no UI change needed beyond text).

### 4. Entry points

- [x] T13 `PreviewFundPortfolioImportUseCase`: format by content, not extension (FR-13).
- [x] T14 Admin upload endpoint for the monthly import (`FundPortfolioImportController.Preview`) never checked the
      extension or MIME type; the use-case extension check was removed and the reader refuses non-workbooks (FR-13).
- [x] T15 Frontend `fund-portfolio-admin-page.tsx`: `accept` and drop-zone text (FR-13); Vitest updated.
- [x] T16 `CodalFundDisclosureClient.DownloadAsync` accepts both signatures; `CodalFetchUseCases` keeps the detected
      extension in the file name (FR-14).
- [x] T17 Rebuild / reprocess pass the stored bytes unchanged and the reader decides the format (FR-15). The monthly
      import keeps the workbook bytes in the database with the original name; `FundPortfolioPersistenceServices` is the
      v1 file store, out of scope, left unchanged.
- [x] T18 `CodalAttachmentPageParser` HTML-decodes `onclick`; fixture page of 2026-12-06 (FR-16).

### 5. Docs

- [x] T19 `specs/bugs.md` BUG-116, `specs/open-questions.md` OQ-418–416, `specs/README.md` index line,
      `docs/fund-portfolio-source-policy.md` (`.xls`, hidden sheets, period rule), CHANGELOG `[Unreleased]` Persian line.

## Tests

- [x] Unit: one test per category fixture (AC-01), hidden sheets (AC-03), Dara Yekom (AC-04), limits (AC-05),
      `.xls` vs `.xlsx` equality for هورسان (AC-06), regression snapshots (AC-07), consistency checks on an edited
      in-memory copy (AC-08), Codal client + attachment page (AC-09), rebuild of an `.xls` report (AC-10), format
      detection, date forms (table-driven), block titles.
- [x] Opt-in: `FUND_PORTFOLIO_CODAL_SAMPLES` folder → all 36 files, no Blocking, period in Aban 1405 (AC-02); skipped when unset.
- [x] Frontend: upload accept / text.

## Deviations From The Plan (found on the real files, same approved scope)

- Open questions renumbered OQ-413–416 → OQ-418–421 when merging develop (Feature 190 took OQ-413–417).

- Open questions renumbered OQ-413–416 → OQ-418–421 when merging develop (Feature 190 took OQ-413–417).

- FR-10 is stricter than written: an equity sheet that has share rows but unreadable columns still blocks (storing the
  report without its shares would be wrong); only an empty or missing equity table is non-blocking.
- Added, needed by the 36 files: a numbered table further down a sheet is read on its own (Malek Atiyeh: «املاک» then
  «واحدهای صندوق» on one sheet); real-estate / project tables raise Warning `UNSUPPORTED_ASSET_TABLE`; a numbered
  «درآمد حاصل …» title is an income sheet (Ravaj); «افزایش سرمایه» over a «تعداد» stays the column's label unless it
  also says «خرید» (Diba, Petrosaba vs Petroagah); a commodity table with «افزایش»/«کاهش» columns is not deposits (Sadaf);
  a mistyped start date («145/07/30», Zargar) still marks the date row.
- AC-06 compares the `.xls` read with the cells Excel shows (xlrd dump of Hoorsan), not with a re-saved `.xlsx`: no
  converter is available in the build environment.
- Read errors are translated to Persian in the reader (`PersianReason`).

## Open Points (not blocking, reported to the owner)

- Jahesh «سرمایه گذاری کالایی و سایر»: the beginning «تعداد» label is a date in the file; the sheet stays an Error.
- Pirooz: six `CARRY_CHAIN_MISMATCH` errors on its equity pages, unchanged from before this change.
- Ravaj: four income-like sheets under a copied portfolio title still raise `HOLDINGS_SHEET_NOT_READ` (fewer than before).
- OQ-421 (بنکر، امگا، یاس) open.

## Definition Of Done

- [x] `dotnet test` Release green, no failure outside `specs/test-baseline.md` (stage explicit paths; full runs write specs/141 artifacts).
- [x] `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green.
- [x] Acceptance criteria in `user-story.md` checked; AC-02 run on the owner's 36 files.
- [x] Docs and CHANGELOG updated.
