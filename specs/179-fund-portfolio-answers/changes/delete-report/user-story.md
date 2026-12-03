# User Story: Delete A Stored Monthly Fund Report

## Feature Folder

`179-fund-portfolio-answers/changes/delete-report`

## Layers / Area

Layers: backend · frontend
Area: FinancialData · Administration

## Priority

P1

## Complexity

M

## Depends On

179-fund-portfolio-answers (released in v1.48.0) and its change `unresolved-names` (BUG-095, same branch).

## References

- `specs/179-fund-portfolio-answers/user-story.md` — the monthly import, one active report per fund and month, replace.
- Code: `EfCoreFundPortfolioImportStore` (`CommitImportAsync`, `DeleteExpiredPreviewsAsync`, `ListReportsAsync`), `FundAdminUseCases`, `FundAdminController`, `IFundPortfolioChangeNotifier` (Application/Infrastructure/API); `fund-admin-detail-page.tsx`, `fund-portfolio-admin-client.ts` (frontend).
- Data: `FinancialProviderDbContext` — `FundPortfolioReports` and every table with a `ReportId` (no foreign key, no cascade), `FundPortfolioImportPreviews` (`ConfirmedReportId`, `FileSha256` → `FundPortfolioWorkbookFiles`, restrict), `FundPortfolioOperationAudits`. No schema change.

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a data admin of the fund portfolios,
I want to delete a report I imported (a wrong file, a wrong fund, or a month I want to import again from scratch),
so that its records no longer show in the fund answers and the file can be imported again.

## Business Context

The owner asked on 2026-12-03, after importing three funds: «امکان حذف فایلی که قبلا رکوردهاش ایمپورت شده وجود داشته باشد». Gate A and Gate B were approved in the same message («هر دو گیت A و B برای حذف مورد تایید است»), before a design was shown; the decisions below are the conservative defaults, and the one the owner may want otherwise is OQ-326.

## Discovery (2026-12-03)

1. A confirmed import writes one `FundPortfolioReports` row and rows in about twenty tables keyed by `ReportId` (positions, activities, sheets, totals, allocations, deposits, derivatives, commodity positions, income, valuation, analytics snapshots, signals, status history, extraction issues, source traces, mapping reviews). None has a foreign key to the report, so nothing cascades.
2. The workbook bytes are kept once per SHA-256 in `FundPortfolioWorkbookFiles`; previews point to them with a restricting foreign key. `DeleteExpiredPreviewsAsync` already removes a file that no report and no preview uses.
3. A replace marks the earlier report of the month inactive (`Superseded`) and keeps it.
4. Saved security mappings (`FundPortfolioGovernedMappings`) belong to names, not to reports.
5. The older provider pipeline (`FundPortfolioAdminController`, `/fund-portfolio-reports`) stores reports of another provider; it is not touched.

## Scope

- Deleting one stored monthly-import report (provider of `FundMonthlyDisclosureProfile`) from the fund's «گزارش‌های ثبت‌شده» table, active or replaced.

## Out Of Scope

- Deleting a fund, its aliases, or saved security mappings.
- Undo. A deleted report is imported again from its file.
- Reports of the older provider pipeline.

## Functional Requirements

1. **What is deleted.** In one transaction: the report row, every row with its `ReportId` in `FinancialProviderDbContext`, and the previews confirmed into it. After the commit, the workbook file is deleted when no report and no preview uses it.
2. **What stays.** The fund, its aliases and identity, saved security mappings, other reports of the fund (also older replaced revisions of the same month, which stay inactive; OQ-326).
3. **Afterwards.** The month is gone from the fund card, the month switch, Feature 180 answers and the admin counts until a file is imported again; the same file can be imported again (it is no longer «قبلاً ثبت شده»). A fund with no report left stays in the funds table with zero months.
4. **Confirmation.** The row's «حذف» button opens a dialog naming the fund, the month, the file name and the revision, and saying the records are removed for good; «حذف گزارش» deletes, «انصراف» closes. The fund page reloads after a delete; the funds table reads fresh data when it is opened.
5. **Access.** The same data-admin policy as the other fund admin routes. `DELETE /api/v1/admin/funds/{fundId}/reports/{reportId}`: 204 when deleted; 404 when the report does not exist, is not a monthly-import report, or belongs to another fund.
6. **Record.** A `FundPortfolioOperationAudits` row `MonthlyReportDeleted` with the actor, report id, correlation id and a summary (fund, month, file name, revision, active or not, line count), and a structured log line without file contents.
7. **Caches.** Fund caches are told (`IFundPortfolioChangeNotifier.FundsChanged`).

## Acceptance Criteria

- [x] AC-01: Deleting the only report of a fund removes it and every row keyed by its id; the fund stays with zero months; the saved mappings stay.
- [x] AC-02: The same workbook can then be previewed and confirmed as a new import.
- [x] AC-03: Deleting the active report of a month with a replaced revision leaves that revision inactive, and the month has no active report.
- [x] AC-04: Another fund's report id, an unknown id and a second delete return 404; a caller who is not a data admin gets 401/403.
- [x] AC-05: The workbook file is deleted when nothing uses it, and kept when another report uses the same bytes.
- [x] AC-06: The admin page asks for confirmation, sends the delete, and reloads the fund page (the funds table reads fresh data when opened); «انصراف» sends nothing.
- [x] AC-07: An audit row `MonthlyReportDeleted` is written with the actor.
- [ ] AC-08: On production the owner deletes a report and imports it again (owner's check).

## Assumptions

- A delete is rare and admin-only; the transaction deletes by `ReportId` with set-based deletes, which is cheap for one report (about 230 position rows).
- OQ-326: when the active report of a month is deleted, the replaced revision is not made active again. If the owner prefers that it is, the change is small (mark the latest replaced revision active in the same transaction).
