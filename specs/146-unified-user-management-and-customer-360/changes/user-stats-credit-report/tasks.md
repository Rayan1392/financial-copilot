# Tasks: Remaining credit by plan and last login in «آمار کاربران», tabbed page

Status: Gate A: Approved by Kamran on 2026-12-09 — plan proposed, Gate B not approved

## Feature Folder

`146-unified-user-management-and-customer-360/changes/user-stats-credit-report`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [ ] The features in `Depends On` are done.
- [ ] Read `user-story.md`, `design-proposal.md` and the referenced code.
- [ ] No open question in `specs/open-questions.md` blocks this spec.

## Implementation Tasks

### 1. One remaining-credit rule, set-based (Infrastructure)

- [ ] Add a private SQL/LINQ query `QueryRemainingCredits(tenantId, asOfUtc, accountIds?)` in the admin queries that returns
  per customer account: remaining (balance − reserved − expired-unheld + credit line), plan credit, top-up credit,
  nearest expiry, credit expiring in 7 days. Expired-unheld uses the same rule as
  `SubscriptionCreditLifecycleService.GetExpiredUnheldCreditsAsync`, computed for all accounts in one statement.
- [ ] Switch the directory credit summary to this query (removes the per-user `GetExpiredUnheldCreditsAsync` call) with
  no behaviour change.

### 2. Report contracts and queries (Application + Infrastructure)

- [ ] Contracts in `Application/Administration`: `AdminCreditReport`, `AdminCreditPlanRow`, `AdminCreditBuckets`,
  `AdminCreditUsersQuery`, `AdminCreditUserItem`, `AdminCreditUsersPage`; bucket and sort codes as constants with one
  classification owner (`AdminCreditReportRules`: buckets, unlimited handling, median).
- [ ] `IAdminUserQueries.GetCreditReportAsync` and `GetCreditUsersAsync` (+ CSV streaming method): join effective plan
  (`EffectivePlanSql`), remaining credits, `UserOperationalMetadata`, plan quota mode, last question (directory usage
  source). Keyset cursor on (sort value, userId); validate filters and sort; 30 s command timeout.

### 3. API

- [ ] `AdminManagementController`: `GET users/analytics/credits`, `GET users/analytics/credits/users`,
  `GET users/analytics/credits/users.csv` with users.read + subscriptions.read + usage-ledger.read; 400 on invalid
  filter/sort; CSV UTF-8 with BOM, Tehran times, cap 10,000 rows with a closing note line.

### 4. Frontend

- [ ] `admin-client.ts`: types and calls (`creditReport`, `creditUsers`, `creditUsersCsvUrl` download), mock API data.
- [ ] Split `user-analytics-panel.tsx` into `components/admin/user-analytics/`: page with tabs + `?tab=` sync through
  `admin-page.tsx` `subTab`, `overview-tab`, `analysis-tab` (drill-down + pivot side by side on wide screens),
  `trend-tab`; behaviour unchanged.
- [ ] `credits-tab.tsx`: filter row, KPIs, per-plan table with total row and bucket bars (card list on phone), user list
  with sortable headers, page size 20/50/100, row → customer view, CSV button, last-login note, permission notice.
- [ ] Remove the old «کاربران دارای اشتراک فعال» block once its content lives in the credit tab.

### 5. Docs

- [ ] `specs/146-.../` index note for this change in `specs/README.md`; backlog entries for out-of-scope items;
  `docs/handoff.md` untouched unless state changes.

## Tests

- [ ] Unit: bucket/median/unlimited rules; filter and sort validation; cursor round trip.
- [ ] PostgreSQL integration (`Feature146PostgreSqlIntegrationTests`): fixture with Free/Plus/Pro/Max/no-plan users,
  expired-unheld period, top-up, hold → summary numbers (AC-2, AC-4), directory and report agree (AC-3), filters/sort/
  paging without gaps (AC-5), never-logged-in (AC-6), CSV rows and cap (AC-7), 403 without permission (AC-8).
- [ ] Vitest: tab URL sync and existing panel tests moved; credit tab render, filters → query params, unlimited label,
  permission notice. Browser screenshots desktop 1440 and phone 390 (AC-9).

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] No EF model change (`has-pending-model-changes` clean).
- [ ] `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no error.
- [ ] Acceptance criteria in `user-story.md` all checked.
- [ ] Persian line under `## [Unreleased]` in `CHANGELOG.md` (admin panel change, as BUG-111 did).
- [ ] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`.
