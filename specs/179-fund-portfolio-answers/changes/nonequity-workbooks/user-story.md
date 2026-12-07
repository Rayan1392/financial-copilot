# User Story: Read Monthly Portfolio Workbooks of Non-Equity Funds (BUG-116)

## Feature Folder   `179-fund-portfolio-answers/changes/nonequity-workbooks`
## Layers / Area    backend · frontend · FinancialData · Administration
## Priority         P1
## Complexity       L
## Depends On       179-fund-portfolio-answers; changes `multi-sheet-import` (BUG-110), `unlisted-funds` — released (v1.61.0)
## References       `design-proposal.md` (Gate A approved 2026-12-07); `MonthlyDisclosureWorkbookReader`, `XlsxWorkbookPackage`,
                    `CodalFundDisclosureClient` / `CodalAttachmentPageParser`, `PreviewFundPortfolioImportUseCase`,
                    `CodalFetchUseCases`, `RebuildStoredFundReportsUseCase`, `ReprocessStoredFundReportsUseCase`,
                    `FundPortfolioPersistenceServices`; `src/frontend/src/components/admin/fund-portfolio-admin-page.tsx`;
                    `docs/domain-glossary.md`; `docs/fund-portfolio-source-policy.md`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As Sapio's owner importing Codal monthly portfolio reports,
I want the workbooks of commodity, gold, silver, fixed-income, project and real-estate funds, including old `.xls`
files, to preview without a blocking error and with the right period,
so that these funds get portfolio cards like equity funds, and no report is stored under a wrong month.

## Business Context

34 Codal funds of Aban 1405 are refused or misread today (see the cause table in `design-proposal.md`). One of them
(فرا الگوریتم) previews without an error but with the period of a hidden 1403 sheet, which is worse than a refusal.

## Scope

- Reader: header without data rows, «طی {month}» titles, period from every visible portfolio sheet and every date
  form listed in the design, hidden sheets skipped, majority date, end-date-only date row, per-sheet limit failures,
  non-blocking missing equity sheet, normalized sheet names.
- Workbook format detection by content; `.xls` (BIFF8) through ExcelDataReader into the same cell grid.
- Manual upload, «دریافت از کدال», «بازخوانی کامل از فایل ذخیره‌شده» and «بازپردازش» accept and re-read `.xls`.
- `CodalAttachmentPageParser` accepts HTML-encoded quotes.
- Fixtures and tests (OQ-418).

## Out Of Scope

- New card sections for real-estate or project assets; sheets the reader does not classify stay unread (Info).
- The v1 workbook parser (`XlsxFundPortfolioWorkbookParser`, legacy admin manual run) — `.xlsx` only, unchanged.
- بنکر، امگا، یاس files (OQ-421) — added as fixtures later if the owner sends them.
- Re-importing production reports; the owner runs «دریافت از کدال» / upload after release.

## Functional Requirements

1. **Format.** `WorkbookFormat.Detect(bytes)`: `50 4B 03 04` → Xlsx, `D0 CF 11 E0 A1 B1 1A E1` → Xls, else refused
   with «فایل اکسل (‎.xlsx‎ یا ‎.xls‎) نیست.». The file extension is not checked. 10 MB limit unchanged.
2. **Xls.** An `.xls` is read with ExcelDataReader into the reader's cell model (cached values, sheet names, visibility;
   formula text null). A compound file containing `_VBA_PROJECT_CUR` / `VBA` storage is refused like an `.xlsm`.
   `ExcelDataReader` exceptions become `InvalidDataException` with a Persian message.
3. **Real-cell limits.** Cells with neither a value nor a formula are not counted against `MaxRowsPerSheet`,
   `MaxColumnsPerSheet` or `MaxParsedCells`. A sheet that still exceeds a limit gets `SHEET_SKIPPED_LIMIT` (Error,
   «شیت «X» بیش از حد مجاز ردیف/ستون دارد و خوانده نشد.») and the other sheets are read. A raw English
   `InvalidDataException` never reaches the preview.
4. **Hidden sheets.** Sheets with `state="hidden"|"veryHidden"` (xlsx) or a hidden visible-state (xls) are listed with
   role `Hidden`, not read for period or holdings, and one Info `HIDDEN_SHEETS_IGNORED` names them.
5. **Sheet names.** Names are trimmed and normalized (ي→ی، ك→ک، ZWNJ and U+200E/U+200F/U+202A–U+202E removed) for
   matching and in messages; the raw name is kept in `FundDisclosureSheet`.
6. **Block titles.** «طی دوره» and «طی {Jalali month name} (ماه)» (with or without «تغییرات»/«خرید»/«فروش») are
   change-block titles for classification and header reading.
7. **Header without data.** The header ends at the column-number row (a row of consecutive integers 1..n) or, when
   absent, at the last row with header text before the first data row or the sheet's end. An equity / holdings
   table with a header and no line gets Warning `HOLDINGS_TABLE_EMPTY` «جدول شیت «X» خالی است.».
8. **Period.** Candidates are read from the top 8 rows of every visible sheet that is a portfolio sheet (Cover,
   holdings, Deposits): texts containing «منتهی به» or «به تاریخ», numeric (`1405/08/30`, `1405-8-30`, Persian or
   Latin digits, extra spaces) or written («۳۰ آبان ۱۴۰۵», «30 آبان ماه 1405»). A holdings or deposits sheet without a
   title date contributes the last date of its date row. A day beyond the month's length is clamped (Warning
   `PERIOD_DAY_CLAMPED`). The period is the date given by most visible holdings/deposits sheets (ties: the date of the
   first holdings sheet); any disagreement among visible sheets, or with the cover, is a Warning `PERIOD_CONFLICT` /
   `COVER_PERIOD_CONFLICT` naming both dates. No candidate → Blocking `PERIOD_NOT_FOUND` (unchanged).
9. **Date row.** A date row with one Jalali date is accepted: it is the end date, the start date stays null.
10. **Blocking rule.** `EQUITY_SHEET_NOT_FOUND` is a Warning whenever at least one other holdings section or the
    deposits section was read; Blocking only when nothing was read. `HOLDINGS_HEADER_LAYOUT` for an equity sheet is
    an Error (not Blocking) when another section was read.
11. **Consistency checks** (row reconciliation, carry chain, section totals, weights scale) unchanged for every
    section read.
12. **Equity regression.** For دریا، رخش، سلام and the existing Ahrom, Atlas, Ebtekar, Tekpad fixtures the reader's
    output (period, lines with all amounts, deposits, total assets, issue codes) equals the snapshot taken on develop
    before this change.
13. **Upload.** `PreviewFundPortfolioImportUseCase` and the admin upload accept `.xls` and `.xlsx` by content; the file
    input accepts `.xls,.xlsx`; the drop-zone text says «فایل ‎.xlsx‎ یا ‎.xls‎».
14. **Codal fetch.** `CodalFundDisclosureClient.DownloadAsync` accepts both signatures (verification-page check
    unchanged); the stored file name keeps the detected extension.
15. **Storage and re-read.** The stored file name uses the detected extension; rebuild and reprocess call the reader
    with the stored bytes and the reader decides the format by content.
16. **Codal attachments page.** `CodalAttachmentPageParser` HTML-decodes `onclick` before matching, so `&#39;` and `'`
    both work; tested with a saved real page of 2026-12-06.

## Data / Schema

No schema change. `FundDisclosureSheet.Role` may be `Hidden` or `Skipped` (string in the payload JSON).

## API

No new endpoint. Upload endpoints accept `application/vnd.ms-excel` besides the current MIME types.

## UI

`/admin/fund-portfolio` upload: accepts `.xls`; text «فایل ‎.xlsx‎ یا ‎.xls‎ را اینجا رها کنید یا کلیک کنید». Issue
texts appear in the existing preview list.

## Non-Functional Requirements

- Reading stays bounded: 10 MB file, 100 MB uncompressed, 60 sheets, real-cell limits; `.xls` reading uses the same limits.
- No behavior change for equity funds (FR-12).

## Acceptance Criteria

- [x] AC-01 Each committed fixture of the 7 categories (A empty equity, A «طی آبان ماه», B no equity sheet, C date
      forms, C hidden stale sheet, D oversized sheet, E `.xls`) previews with no Blocking issue, period 1405/08/30.
- [x] AC-02 The opt-in test over all 36 local files: no Blocking issue and period in Aban 1405 for every file.
- [x] AC-03 فرا الگوریتم and ریتون get period 1405/08/30 and `HIDDEN_SHEETS_IGNORED`.
- [x] AC-04 Dara Yekom: period 1405/08/30 from the portfolio sheets; Warning for the helper sheet's 1404/03/31.
- [x] AC-05 صدف and جهش: no raw English message; sheets read; a skipped sheet (if any) named in Persian.
- [x] AC-06 هورسان and زرگر `.xls`: lines and period equal to the same workbook re-saved as `.xlsx` (test-only conversion).
- [x] AC-07 Equity regression (FR-12) green for 7 equity fixtures.
- [x] AC-08 Consistency checks still fire: a fixture row edited in a test copy raises `ROW_NOT_RECONCILED` / `SECTION_TOTAL_MISMATCH`.
- [x] AC-09 Codal fetch accepts an `.xls` download; attachment parser reads the saved 2026-12-06 page.
- [x] AC-10 Rebuild of a stored `.xls` report re-reads it.

## Assumptions

- The 36 Codal files of 2026-12-06 represent the 34 failing funds (OQ-421 for the three missing).
- Real-estate and project assets on sheets the reader does not classify remain outside the card (Info), as today.
