# Tasks: Active Subscription Count Reconciliation (BUG-111)

Status: Gate B: Approved by Kamran on 2026-12-05

## Feature Folder

`146-unified-user-management-and-customer-360/changes/active-subscription-count-reconciliation`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done.
- [x] Read `user-story.md`, `design-proposal.md` and Feature 139 Design §11.
- [x] No open question in `specs/open-questions.md` blocks this spec.

## Implementation Tasks

### 1. Free identity revalidation (Infrastructure, TahlilApp)

- [x] `TahlilAppRevalidationOptions`: add `IncludeFree` (default true) and `FreeStatusTtlHours` (default 6); validate 1–24.
- [x] `TahlilAppSyncStateStore.ClaimDueAsync`: after paid due identities, fill the remaining batch with Free/never-synced Active identities whose `LastEntitlementSyncAtUtc` (or last failure time) is null or older than the Free TTL, oldest first, same lease rules. Pass the Free cut-off from the worker.
- [x] Refresher: unchanged decision path; confirm a Free identity past the 15-min status TTL is due (it is: `IsDue` uses last sync + TTL).
- [x] Ops: `docker-compose.yml` API service gets `Authentication__TahlilApp__Revalidation__Enabled: ${TAHLILAPP_REVALIDATION_ENABLED:-true}`; document the switches in `docs/` (operations) and Feature 139 Design §11 note ("Free users: background cadence `FreeStatusTtlHours`").

### 2. One plan rule (Infrastructure, Administration)

- [x] Extract the directory's effective-plan SQL into one private query `QueryEffectivePlans(tenantId, asOfUtc)` returning `(UserId, CustomerAccountId, PlanCode, Source, EffectiveFromUtc, EffectiveToUtc, LastExternalSyncAtUtc)`; Source = `tahlilapp` when `ExternalSubscriptionManaged`, else `manual` for paid plans.
- [x] Use it in `QueryDirectoryUsage`, `GetAnalyticsAsync` and `GetSubscriptionUsersAsync` (keyset cursor on the resolved `EffectiveFromUtc`, `CustomerAccountId`).

### 3. Source split (Application contracts, API, frontend)

- [x] `AdminUserAnalyticsCube`: add `ActivePlanSources` = list of `(PlanCode, Source, Users)`; `AdminSubscriptionUserItem`: add `Source` and `LastExternalSyncAtUtc` (additive, nullable).
- [x] Frontend `user-analytics-panel.tsx`: the plan button shows «N کاربر» plus «تحلیل اپ x · دستی y»; the list adds «منبع» and «آخرین همگام‌سازی» columns. Update `admin-client.ts` types and the mock API.

## Tests

- [x] Unit: options validation and plan/source aggregation. Claim selection (paid first, Free past TTL, Free within TTL excluded, failing/suspended/leased excluded, IncludeFree=false) is covered against PostgreSQL.
- [x] PostgreSQL integration (`Feature146PostgreSqlIntegrationTests`): stale snapshot vs active external window → same plan in card, list and directory; manual open-ended Pro counted as `manual`; lapsed manual window → Free; paging unchanged. Claim query against PostgreSQL.
- [x] Frontend Vitest for the split label and new columns.

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release`: architecture 45/45; unit 4 and integration 38 failures, all identical on a clean `origin/develop` worktree in this container (environment-only, see project cloud-test notes); BUG-111 PostgreSQL tests 2/2 and Feature 146 PostgreSQL tests pass.
- [x] No EF model change expected; `has-pending-model-changes` clean for touched contexts.
- [x] `src/frontend`: touched files lint clean (the repository-wide lint already reports prettier errors elsewhere); `npm run test` 3 failures identical on clean develop; `npm run build` green; typecheck 37 errors before and after.
- [x] Acceptance criteria 1–7 checked by tests.
- [ ] AC 8 checked by the owner after release.
- [x] `specs/bugs.md` BUG-111 updated; Feature 139 Design §11 note; ops doc for the new switches.
- [x] Persian line under `## [Unreleased]` in `CHANGELOG.md`.
