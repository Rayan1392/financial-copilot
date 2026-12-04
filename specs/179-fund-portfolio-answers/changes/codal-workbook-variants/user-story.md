# User Story: Read Codal Portfolio Workbook Variants

## Feature Folder

`179-fund-portfolio-answers/changes/codal-workbook-variants`

## Layers / Area

Layers: backend
Area: FinancialData · Administration

## Priority

P1

## Complexity

S

## Depends On

179-fund-portfolio-answers (released in v1.48.0).

## References

- `specs/179-fund-portfolio-answers/user-story.md` — requirements 2 «Cover», 3 «Equity sheet» and 4 «Instrument kind».
- `specs/bugs.md` — BUG-099.
- Code: `MonthlyDisclosureWorkbookReader` (`Classify`, `ReadHoldings`, `SheetGrid.TryNumber`, the `EQUITY_SHEET_NOT_FOUND` check) in `src/backend/FinancialCopilot.Infrastructure/Financial/FundPortfolio/MonthlyDisclosure/`.
- Tests: `tests/FinancialCopilot.UnitTests/FundMonthlyDisclosureCodalVariants099Tests.cs` (new), `FundMonthlyDisclosureReader179Tests` (Ahrom and Atlas workbooks, unchanged).

## Story

As the admin importing fund portfolio reports from Codal, I want the reader to accept the common variants of the
monthly template, so that most funds' reports are not rejected with `EQUITY_SHEET_NOT_FOUND` or a header error.

## Context

The owner reported on 2026-12-04 that a large share of Codal portfolio workbooks are rejected. Causes found in the
reader:

1. Only «پرتفوی» was recognised; many files write «پورتفوی».
2. The section of a holdings sheet was guessed from all the top texts, including the fund name in row 1. In a
   fixed-income fund («صندوق درآمد ثابت برلیان شهر», «قابل معامله در اوراق بهادار با درآمد ثابت تصمیم») the equity
   sheet was read as FixedIncome, so no equity sheet was found.
3. Only «تغییرات طی دوره» was accepted above the purchase and sale blocks; some files write «طی دوره».
4. A fund of funds, or a fixed-income fund without shares, has no equity sheet and was always blocked.
5. Cells holding «-» (Tiam workbook) were text, so a row of dashes was taken for a header row and the column labels
   were lost.

No material design change: the reader still classifies sheets by content and reads the same columns.

## Scope

1. `IsPortfolioWord`: «پرتفو» or «پورتفو» marks a portfolio sheet and the cover.
2. The holdings section comes from the numbered section title (a row with numbering such as «1-1-», «۱-۲-» or «-2-1»
   and «سرمایه گذاری در …»): «واحدهای صندوق» → FundUnits; «درآمد ثابت» / «علی الحساب» → FixedIncome; «سهام» /
   «حق تقدم» → Equity. Without such a title (or when the title names none of them) the previous text rule applies, but
   without the sheet's first row and texts that start with «صندوق».
3. «طی دوره» alone is accepted like «تغییرات طی دوره».
4. `EQUITY_SHEET_NOT_FOUND` is a Warning when a FundUnits or FixedIncome sheet was read; Blocking only when no
   holdings sheet was read.
5. A cell that is only a dash («-», «−», «–», «—») is read as zero.

## Out Of Scope

- Reading the fund name when row 1 does not start with «صندوق» (still `FUND_NAME_NOT_FOUND`, a warning).
- Any change to storage, the preview page or the answer card.

## Acceptance Criteria

- [x] AC-01: A workbook whose cover and equity sheet say «پورتفوی» is read without a blocking issue.
- [x] AC-02: In a fixed-income fund, the sheet titled «1-1- سرمایه گذاری در سهام و حق تقدم سهام» is Equity and the sheet titled «… اوراق بهادار با درآمد ثابت …» is FixedIncome; without a numbered title the fund name in row 1 is ignored.
- [x] AC-03: A sheet whose block header is «طی دوره» is read, with the same quantities.
- [x] AC-04: A workbook with only a fund-units sheet is not blocked and has a Warning `EQUITY_SHEET_NOT_FOUND`; a workbook with no holdings sheet is still blocked.
- [x] AC-05: Data rows with «-» cells are read, the dashes as zero.
- [x] AC-06: The Ahrom and Atlas workbook tests (Feature 179) pass unchanged.
- [ ] AC-07: The owner re-imports the rejected Codal files after release.

## Assumptions

- A numbered title that names none of the three sections (for example a commodity certificate section) falls back to
  the previous text rule instead of returning Other.
