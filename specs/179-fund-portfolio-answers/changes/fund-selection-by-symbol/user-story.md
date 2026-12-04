# User Story: Choose the Fund by Symbol on the Import Page

## Feature Folder

`179-fund-portfolio-answers/changes/fund-selection-by-symbol`

## Layers / Area

Layers: backend · frontend
Area: FinancialData · Administration

## Priority

P1

## Complexity

S

## Depends On

179-fund-portfolio-answers (released in v1.48.0).

## References

- `specs/179-fund-portfolio-answers/user-story.md` — fund identification in the preview.
- `specs/bugs.md` — BUG-101.
- Code: `PreviewFundPortfolioImportUseCase`, `FundMatching`, `ConfirmFundPortfolioImportUseCase.ResolveFundAsync` in `src/backend/FinancialCopilot.Application/FinancialData/FundPortfolio/MonthlyImport/MonthlyPortfolioImportUseCases.cs`; `FundPortfolioImportController`; `src/frontend/src/components/admin/fund-portfolio-admin-page.tsx`.

## Story

As a data admin importing a fund's monthly portfolio, I choose the fund by its symbol, and the report is stored for
that fund, so funds of one family whose reports carry the same name (سورنا ۱–۳, داریوش ۱–۵, ویستا ۱–۲, بازده صنایع
۱–۲, کهکشان فیروزه) are not taken for one another.

## Discovery (2026-12-04)

- The preview proposed the **first** fund whose report name, official name or alias equals the name in the report
  (`FundMatching.FindByReportName`). Funds of one family write the same name, so every sibling's file pointed to the
  first fund registered.
- The «replace» offer (`existingMonth`) and the previous-month comparison were computed for that proposed fund only.
  When the admin picked another fund, the page kept the «جایگزینی گزارش …» button and the stale checks of the other
  fund, and suggested replacing that fund's report.
- The confirm step already honours the fund the admin sends (`FundId`); it refuses with `MONTH_EXISTS` only when the
  chosen fund itself has the month.

## Scope

1. The preview proposes a fund only when exactly one fund matches the report name. With several matches it proposes
   none and lists them (`FundCandidates`); the page asks the admin to choose by symbol and keeps «ثبت» disabled until
   they do.
2. New read-only route `GET /api/v1/admin/fund-portfolio-imports/{previewId}/fund-context?fundId=` returns the
   same-month report and the previous-month checks for the chosen fund (no `fundId`: a new fund). One builder
   (`FundImportContextBuilder`) serves both the preview and this route.
3. When the admin changes the fund, the page reloads that context: the «replace» offer and the previous-month checks
   belong to the chosen fund only. A fund chosen by hand is marked «انتخاب دستی: گزارش برای همین صندوق ثبت می‌شود.»
4. The fund list is sorted by symbol.

## Out of Scope

- Matching the fund from the file name or from Codal metadata (stage 2, Codal fetch).
- Changes to fund aliases or to how chat answers resolve a fund name.

## Acceptance Criteria

- AC-01: With two funds whose report names are equal, the preview proposes no fund, lists both, and offers no «replace».
- AC-02: After choosing a fund by hand, the «replace» offer and the previous-month check are those of the chosen fund.
- AC-03: Confirm stores the report for the chosen fund; another fund's report of the same month stays active.
- AC-04: The fund-context route refuses an unknown fund, another admin's preview and an expired preview.
- AC-05 (owner, after release): import the reports of two funds of one family (for example سورنا ۲ and سورنا ۳) at
  `/admin/fund-portfolio`, choosing each fund by symbol; both are stored for their own fund.

## Assumptions

- No schema change: `InvestmentFunds` has no unique index on the report name.
