# Design Proposal: Read Monthly Portfolio Workbooks of Non-Equity Funds (BUG-116)

Status: Gate A: Approved by Kamran on 2026-12-07 (thread message «Gate A مورد تایید است»; OQ-418–OQ-420 as recommended)

## Feature Folder   `179-fund-portfolio-answers/changes/nonequity-workbooks`
## Layers / Area    backend · frontend · FinancialData · Administration
## Priority         P1 (Data Completeness)
## Complexity       L
## Depends On       179-fund-portfolio-answers; change `multi-sheet-import` (BUG-110, v1.61.0); `unlisted-funds` (v1.61.0)
## References       `MonthlyDisclosureWorkbookReader.cs`, `XlsxWorkbookPackage.cs`, `CodalFundDisclosureClient.cs`
                    (`CodalAttachmentPageParser`), `PreviewFundPortfolioImportUseCase` (`MonthlyPortfolioImportUseCases.cs`),
                    `CodalFetchUseCases.cs`, `RebuildStoredFundReportsUseCase.cs`, `ReprocessStoredFundReportsUseCase.cs`,
                    `FundPortfolioPersistenceServices.cs`; `src/frontend/src/components/admin/fund-portfolio-admin-page.tsx`

## Problem

The owner uploaded the Codal workbooks «صورت وضعیت پورتفوی … منتهی به ۱۴۰۵/۰۸/۳۰» of 34 funds (commodity, gold,
silver, fixed income, project, real estate). Most are blocked in the preview or not read. Equity funds are read
correctly and must stay so.

## Discovery (2026-12-06, real Codal files, develop reader)

36 of 39 requested files were downloaded from Codal on the owner's PC (`.tmp\codal-portfolio-1405-08\`, manifest.csv),
all «منتهی به ۱۴۰۵/۰۸/۳۰». هورسان and زرگر are BIFF8 `.xls`. بنکر and امگا have no Codal letter under that symbol; the
search for یاس hit another fund (OQ-421).

| Cause | Funds | Current effect |
|---|---|---|
| Equity table with a header but no data row; the header is found only above a data row | سیلور، سودبان (also fixed-income / commodity sheets elsewhere) | `HOLDINGS_HEADER_LAYOUT` Blocking |
| Block title «تغییرات/خرید/فروش طی آبان ماه» instead of «طی دوره» | وبازار، زرفام | sheet classified Derivatives, not read |
| Date forms not read: «به تاریخ 30 آبان 1405», «به تاریخ 1405/08/30», «منتهی به 30 آبان ماه 1405», invalid 1405/08/31, date row with only the end date (new fund), date only on deposits / cover sheet | گارانتی، پتروما، صنوین، رایکا، نارین، نورا، اندوخته | `PERIOD_NOT_FOUND` Blocking |
| Hidden stale sheets set the period | ریتون (hidden equity 1404/11/30), فرا الگوریتم (1403/12/30: previews **without error but with the wrong period**), مالک آتیه (1405/05/31) | wrong or conflicting period |
| Sheet with thousands of formatted empty cells (dimension to column XEO) | صدف، جهش | raw `Sheet '…' exceeds the column limit`, whole file refused |
| No equity sheet (commodity, deposits, real estate only) | اندوخته، سولار، دفینه، ناب، زرفام، مالک آتیه | `EQUITY_SHEET_NOT_FOUND` Blocking |
| `.xls` (BIFF8) | هورسان، زرگر | refused by extension in upload and Codal fetch |
| Codal attachments page now writes `'` as `&#39;` in `onclick` | every Codal fetch | `CodalAttachmentPageParser` finds no attachment |

## Approved Design

1. The header of a holdings table is found from the date row down to the column-number row («1, 2, 3 …») or the last
   text row; a data row is no longer required. An empty table gives a Warning «جدول … خالی است».
2. «طی {month name}» («طی آبان ماه») is a block title like «طی دوره».
3. Blocking only when no section at all (holdings or deposits) was read. A missing or empty equity sheet is a Warning.
4. The period is read from the titles of every portfolio sheet (deposits, cover and holdings): «منتهی به» and «به
   تاریخ», numeric or «۳۰ آبان (ماه) ۱۴۰۵», Persian or Latin digits, extra spaces. When no title has it, the end date of
   the table's date row is used. A day past the month's length (۱۴۰۵/۰۸/۳۱) is clamped to the month's last day with a Warning.
5. Hidden sheets are not read (neither period nor holdings); an Info issue names them. When visible portfolio sheets
   disagree, the majority date wins with a Warning. Dara Yekom: the portfolio sheets' date wins over helper sheet «0».
6. A date row holding only the end date is accepted (new fund; start date null).
7. Row and column limits count real cells (with a value or formula), not the sheet's recorded size. A sheet over a
   limit is skipped with a Persian Error naming it; the other sheets are read.
8. `.xls` support: format detected from the first bytes (`D0 CF 11 E0` → xls, `PK` → xlsx), not the extension;
   ExcelDataReader turns an `.xls` into the same cell grid. Used by manual upload, «دریافت از کدال» and «بازخوانی کامل».
   10 MB limit unchanged.
9. `CodalAttachmentPageParser` accepts `&#39;` (HTML-decoded `onclick`), tested on today's real page.
10. Sheet names are trimmed and normalized (ي/ك, ZWNJ, direction marks) for matching and messages.
11. Existing consistency checks (begin + buy − sell = end, total rows, weights) run unchanged for every section that
    exists. Regression fixtures دریا، رخش، سلام keep exactly today's output.

## Decisions (open-questions.md)

- OQ-418 fixtures: commit about 12 files (at least one per category + دریا، رخش، سلام) plus an opt-in test over all 36
  from a local folder. **Answered 2026-12-07 (Gate A): as recommended.**
- OQ-419 dependency: ExcelDataReader 3.9.0 (MIT). On net10.0 `CodePagesEncodingProvider` is in-box, so no extra
  package. **Answered 2026-12-07 (Gate A): yes.**
- OQ-420 Codal attachments page fix in this change. **Answered 2026-12-07 (Gate A): yes.**
- OQ-421 بنکر، امگا، یاس: full Codal name or file from the owner. **Open**; not blocking.

## Risks

- `.xls` has no formula text through ExcelDataReader, so the weight-denominator source of total assets falls back to
  value ÷ weight (already supported). A BIFF file with a VBA storage is refused (macro guard like `.xlsx`).
- Majority-date rule can hide a wrong single sheet; it always raises a Warning.
- Relaxed header detection could misread an equity sheet; the regression fixtures and the 4 existing equity fixtures
  (Ahrom, Atlas, Ebtekar, Tekpad) guard it.
