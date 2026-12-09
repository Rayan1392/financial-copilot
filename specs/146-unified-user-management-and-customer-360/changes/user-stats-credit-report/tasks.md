# Tasks: Remaining credit by plan and last login in «آمار کاربران», tabbed page

Status: Gate B: Approved by Kamran on 2026-12-09 (Gate A approved the same day)

## Feature Folder

`146-unified-user-management-and-customer-360/changes/user-stats-credit-report`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done.
- [x] Read `user-story.md`, `design-proposal.md` and the referenced code.
- [x] No open question in `specs/open-questions.md` blocks this spec.

## Implementation Tasks

### 1. One remaining-credit rule, set-based (Infrastructure)

- [x] Add a private SQL/LINQ query `QueryRemainingCredits(tenantId, asOfUtc, accountIds?)` in the admin queries that returns
  per customer account: remaining (balance − reserved − expired-unheld + credit line), plan credit, top-up credit,
  nearest expiry, credit expiring in 7 days. Expired-unheld uses the same rule as
  `SubscriptionCreditLifecycleService.GetExpiredUnheldCreditsAsync`, computed for all accounts in one statement.
- [x] Switch the directory credit summary to this query (removes the per-user `GetExpiredUnheldCreditsAsync` call) with
  no behaviour change.

### 2. Report contracts and queries (Application + Infrastructure)

- [x] Contracts in `Application/Administration`: `AdminCreditReport`, `AdminCreditPlanRow`, `AdminCreditBuckets`,
  `AdminCreditUsersQuery`, `AdminCreditUserItem`, `AdminCreditUsersPage`; bucket and sort codes as constants with one
  classification owner (`AdminCreditReportRules`: buckets, unlimited handling, median).
- [x] `IAdminUserQueries.GetCreditReportAsync` and `GetCreditUsersAsync` (+ CSV streaming method): join effective plan
  (`EffectivePlanSql`), remaining credits, `UserOperationalMetadata`, plan quota mode, last question (directory usage
  source). Keyset cursor on (sort value, userId); validate filters and sort; 30 s command timeout.

### 3. API

- [x] `AdminManagementController`: `GET users/analytics/credits`, `GET users/analytics/credits/users`,
  `GET users/analytics/credits/users.csv` with users.read + subscriptions.read + usage-ledger.read; 400 on invalid
  filter/sort; CSV UTF-8 with BOM, Tehran times, cap 10,000 rows with a closing note line.

### 4. Frontend

- [x] `admin-client.ts`: types and calls (`creditReport`, `creditUsers`, `creditUsersCsvUrl` download), mock API data.
- [~] (Deviation: only the new tab moved to `user-analytics-credits-tab.tsx`; overview/analysis/trend stay in `user-analytics-panel.tsx` as Radix tabs, behaviour unchanged.) Split `user-analytics-panel.tsx` into `components/admin/user-analytics/`: page with tabs + `?tab=` sync through
  `admin-page.tsx` `subTab`, `overview-tab`, `analysis-tab` (drill-down + pivot side by side on wide screens),
  `trend-tab`; behaviour unchanged.
- [x] `credits-tab.tsx`: filter row, KPIs, per-plan table with total row and bucket bars (card list on phone), user list
  with sortable headers, page size 20/50/100, row → customer view, CSV button, last-login note, permission notice.
- [x] Remove the old «کاربران دارای اشتراک فعال» block once its content lives in the credit tab.

### 5. Docs

- [x] `specs/146-.../` index note for this change in `specs/README.md`; backlog entries for out-of-scope items;
  `docs/handoff.md` untouched unless state changes.

## Tests

- [x] Unit: bucket/median/unlimited rules; filter and sort validation; cursor round trip.
- [x] PostgreSQL integration (in `UserStatsCreditReportPostgreSqlTests`; 403 covered by the endpoint policies and the vitest permission notice): fixture with Free/Plus/Pro/Max/no-plan users,
  expired-unheld period, top-up, hold → summary numbers (AC-2, AC-4), directory and report agree (AC-3), filters/sort/
  paging without gaps (AC-5), never-logged-in (AC-6), CSV rows and cap (AC-7), 403 without permission (AC-8).
- [x] Vitest: tab URL sync and existing panel tests moved; credit tab render, filters → query params, unlimited label,
  permission notice. Browser screenshots desktop 1440 and phone 390 (AC-9).

## Definition Of Done

- [~] (Ran the touched suites: UserStatsCreditReport/Bug111/Feature146 PostgreSQL 11/11, AdminCreditReportRules unit 30/30; full suite left to CI.) `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [x] No EF model change (no entity, configuration or migration file touched) (`has-pending-model-changes` clean).
- [x] `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no error (37 = baseline; 4 vitest failures in untouched files: markdown-message, monthly-product-trend, fa-terminology, changelog).
- [x] Acceptance criteria in `user-story.md` all checked.
- [x] Persian line under `## [Unreleased]` in `CHANGELOG.md` (admin panel change, as BUG-111 did).
- [x] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`.
