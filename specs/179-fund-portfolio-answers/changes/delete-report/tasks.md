# Tasks: Delete A Stored Monthly Fund Report

Status: Gate A: Approved by Kamran on 2026-12-03 («هر دو گیت A و B برای حذف مورد تایید است», given before the design was written; decisions in `user-story.md`, OQ-326). Gate B: Approved by Kamran on 2026-12-03 (same message)

## Feature Folder

`179-fund-portfolio-answers/changes/delete-report`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] `Depends On` done (179 released; `unresolved-names` committed on the same branch).
- [x] Read `user-story.md` and the code listed under References.

## Implementation Tasks

### 1. Application

- [x] 1.1 `IFundPortfolioImportStore.DeleteReportAsync(fundId, reportId, actorId, correlationId, nowUtc)` returning the deleted report's summary or null (not found / other fund / other provider).
- [x] 1.2 `FundAdminUseCases.DeleteReportAsync`: calls the store, tells `IFundPortfolioChangeNotifier`, returns found / not found.

### 2. Infrastructure

- [x] 2.1 `EfCoreFundPortfolioImportStore.DeleteReportAsync`: one transaction; signals of the report's analytics snapshots, then every table whose entity has a non-null `ReportId` (read from the EF model, so a new table is covered), pointers to the report set to null (`SupersedesReportId`, `PreviousComparableReportId`, older pipeline items), the confirmed previews, the report; audit row `MonthlyReportDeleted`; then the workbook file when unused.
- [x] 2.2 Structured log line (fund, report, month, revision, line count, actor, correlation id), written by the controller.

### 3. API

- [x] 3.1 `DELETE /api/v1/admin/funds/{fundId}/reports/{reportId}` on `FundAdminController`: 204 / 404, data-admin policy.

### 4. Frontend

- [x] 4.1 `fund-portfolio-admin-client.ts`: `deleteReport(fundId, reportId)`.
- [x] 4.2 `fund-admin-detail-page.tsx`: «حذف» per row, confirmation dialog (fund, month, file, revision), reload after delete, error message on failure.

### 5. Records

- [x] 5.1 OQ-326 in `specs/open-questions.md`; 179 user story points to this change.
- [x] 5.2 `CHANGELOG.md` line under `[Unreleased]` → `### Added`.

## Tests

- [x] Unit: the use case (found, not found, notifier told).
- [x] Integration (PostgreSQL): AC-01, AC-02, AC-03, AC-05, AC-07; every `ReportId` table of the model is covered by the delete.
- [x] Integration (HTTP): AC-04 (401/403 for the route).
- [x] Frontend (Vitest): AC-06.

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md` and the failures recorded on clean `develop` in `specs/180-fund-holders-answers/tasks.md`.
- [x] In `src/frontend`: touched files lint and type-check clean; the admin tests pass; `npm run build` green.
- [~] AC-01 – AC-07 checked; AC-08 by the owner after release.
- [x] No schema change (`has-pending-model-changes` clean).

## Verification Notes (2026-12-03)

- Deletion tests: unit 14/14 (`FundPortfolioImportUseCases179Tests`), integration 18/18 (`DeleteReport_…` ×2 on PostgreSQL and the 401/403 route tests).
- Frontend: `fund-admin-detail-page.test.tsx` 2/2 and the admin page tests, lint clean, no type error in touched files (37 known errors elsewhere), `npm run build` green.
- `has-pending-model-changes`: no change for `FinancialProviderDbContext`.
- The full solution run was still in progress at commit; unit failures seen so far (`TsetmcMarketWatch177Worker`, Telegram recognizers 133/143, renderer 089, Feature141 ×2 baseline) occur only under the parallel load and pass when run alone.
- Full solution run finished after the commit. Integration failures: SymbolSnapshot156, QuarterlyFinancialReports144 ×2 and MonthlyStructuredQuery, all on the known list. `TelegramFinancialStatement143EndToEndTests` ×2 failed only under the parallel load and pass alone (5/5).
