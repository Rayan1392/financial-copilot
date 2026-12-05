# Tasks: Active Subscription Count Reconciliation (BUG-111)

Status: Gate A: Approved by Kamran on 2026-12-05 — plan proposed, Gate B not approved

## Feature Folder

`146-unified-user-management-and-customer-360/changes/active-subscription-count-reconciliation`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [ ] The features in `Depends On` are done.
- [ ] Read `user-story.md`, `design-proposal.md` and Feature 139 Design §11.
- [ ] No open question in `specs/open-questions.md` blocks this spec.

## Implementation Tasks

### 1. Free identity revalidation (Infrastructure, TahlilApp)

- [ ] `TahlilAppRevalidationOptions`: add `IncludeFree` (default true) and `FreeStatusTtlHours` (default 6); validate 1–24.
- [ ] `TahlilAppSyncStateStore.ClaimDueAsync`: after paid due identities, fill the remaining batch with Free/never-synced Active identities whose `LastEntitlementSyncAtUtc` (or last failure time) is null or older than the Free TTL, oldest first, same lease rules. Pass the Free cut-off from the worker.
- [ ] Refresher: unchanged decision path; confirm a Free identity past the 15-min status TTL is due (it is: `IsDue` uses last sync + TTL).
- [ ] Ops: `docker-compose.yml` API service gets `Authentication__TahlilApp__Revalidation__Enabled: ${TAHLILAPP_REVALIDATION_ENABLED:-true}`; document the switches in `docs/` (operations) and Feature 139 Design §11 note ("Free users: background cadence `FreeStatusTtlHours`").

### 2. One plan rule (Infrastructure, Administration)

- [ ] Extract the directory's effective-plan SQL into one private query `QueryEffectivePlans(tenantId, asOfUtc)` returning `(UserId, CustomerAccountId, PlanCode, Source, EffectiveFromUtc, EffectiveToUtc, LastExternalSyncAtUtc)`; Source = `tahlilapp` when `ExternalSubscriptionManaged`, else `manual` for paid plans.
- [ ] Use it in `QueryDirectoryUsage`, `GetAnalyticsAsync` and `GetSubscriptionUsersAsync` (keyset cursor on the resolved `EffectiveFromUtc`, `CustomerAccountId`).

### 3. Source split (Application contracts, API, frontend)

- [ ] `AdminUserAnalyticsCube`: add `ActivePlanSources` = list of `(PlanCode, Source, Users)`; `AdminSubscriptionUserItem`: add `Source` and `LastExternalSyncAtUtc` (additive, nullable).
- [ ] Frontend `user-analytics-panel.tsx`: the plan button shows «N کاربر» plus «تحلیل اپ x · دستی y»; the list adds «منبع» and «آخرین همگام‌سازی» columns. Update `admin-client.ts` types and the mock API.

## Tests

- [ ] Unit: options validation; claim selection (paid first, Free past TTL, Free within TTL excluded, suspended excluded, IncludeFree=false).
- [ ] PostgreSQL integration (`Feature146PostgreSqlIntegrationTests`): stale snapshot vs active external window → same plan in card, list and directory; manual open-ended Pro counted as `manual`; lapsed manual window → Free; paging unchanged. Claim query against PostgreSQL.
- [ ] Frontend Vitest for the split label and new columns.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] No EF model change expected; `has-pending-model-changes` clean for touched contexts.
- [ ] `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; typecheck adds no new error.
- [ ] Acceptance criteria 1–7 checked; AC 8 checked by the owner after release.
- [ ] `specs/bugs.md` BUG-111 updated; Feature 139 Design §11 note; ops doc for the new switches.
- [ ] Persian line under `## [Unreleased]` in `CHANGELOG.md`.
