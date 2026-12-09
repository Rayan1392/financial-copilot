# User Story: Remaining credit by plan and last login in «آمار کاربران», tabbed page

## Feature Folder

`146-unified-user-management-and-customer-360/changes/user-stats-credit-report`

## Layers / Area

Layers: backend | frontend
Area: Administration (reads Billing and Authentication data, no writes)

## Priority

P2

## Complexity

M

## Depends On

146-unified-user-management-and-customer-360 (`changes/subscription-user-directory`, `changes/active-subscription-count-reconciliation`)

## References

- `design-proposal.md` in this folder (approved at Gate A on 2026-12-09); mockups in project files
  `user-stats-credit-report/screens/`.
- `docs/billing-and-credits-domain.md` (wallet projection, subscription credit periods, top-up sources, holds).
- Code: `src/backend/FinancialCopilot.Infrastructure/Administration/EfCoreAdminUserQueries.cs` (`EffectivePlanSql`,
  directory credit summary, `GetAnalyticsAsync`, `GetSubscriptionUsersAsync`),
  `src/backend/FinancialCopilot.Infrastructure/Billing/Persistence/SubscriptionCreditLifecycleService.cs`
  (`GetExpiredUnheldCreditsAsync`), `AuthPersistenceModels.UserOperationalMetadataRow.LastSuccessfulLoginAtUtc`,
  `src/frontend/src/components/admin/user-analytics-panel.tsx`, `admin-page.tsx` (`?section=user-analytics&tab=`).
- Billing seed plans: Free 250, Plus 260, Pro 2,600 (Finite); Max Unlimited (`BillingEntityConfigurations`).

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As the Sapio owner (admin),
I want to see users' remaining credit broken down by subscription plan, and each user's last login and last question,
in a compact tabbed «آمار کاربران» page,
so that I can see who is running out of credit, who has unused credit, and who is no longer active.

## Business Context

Plans and top-ups are sold through TahlilApp. Knowing remaining credit per plan and recent activity helps decide
top-up offers, plan sizes and re-engagement. Today the page is one long stack of sections and has no credit view.

## Scope

- Split the page into four tabs kept in the URL (`?section=user-analytics&tab=overview|credits|analysis|trend`):
  «نمای کلی», «اشتراک و اعتبار», «تحلیل چندبعدی», «روند». Every current feature stays.
- New credit report (tab «اشتراک و اعتبار»): KPIs, per-plan summary table, paged user list, CSV export.
- The current «کاربران دارای اشتراک فعال» block (plan buttons, TahlilApp/manual split, user list with activation,
  source and last sync) moves into this tab: the split becomes a column of the plan table and the list columns become
  columns of the new user list.
- Set-based "remaining credit" query shared by the new report and the existing user directory (one owner of the rule).

## Out Of Scope

- Credit history over time (needs daily snapshots), a "last visit" timestamp from token refresh, Telegram-only activity
  split, dark theme for /admin (→ `specs/backlog.md`).

## Functional Requirements

1. **Remaining credit** of a customer account = wallet balance − reserved − expired-but-unheld credits (subscription
   periods and top-up sources whose expiry has passed, minus their holds) + approved credit line, i.e. the
   "spendable now" value the directory shows today. Plan credit = remaining in active subscription credit periods;
   top-up credit = remaining in active top-up sources; nearest expiry = earliest expiry among those with credit left.
2. A user's plan and source come from the existing effective-plan rule (`EffectivePlanSql`), the same as the cube and
   directory (highest plan wins; source `tahlilapp` / `manual`; no active plan = «بدون اشتراک»).
3. Unlimited plans (quota mode `Unlimited`, today Max) show «نامحدود»; they are excluded from totals, averages, medians,
   bucket counts and the «بدون اعتبار» count, and are labelled so in the KPI hint.
4. Credit buckets: صفر (≤ 0), ۱ تا ۲۰, ۲۱ تا ۱۰۰, بیش از ۱۰۰. Last-login buckets reuse `AdminUserAnalytics.ResolveActivity`
   (۷ روز، ۸–۳۰، ۳۱–۹۰، بیش از ۹۰، هرگز).
5. Summary (whole tenant, not paged): per plan → users, TahlilApp users, manual users, total remaining, average, median,
   users with zero credit, credit expiring within 7 days, users who logged in within 30 days, users per credit bucket;
   plus a total row and the four KPIs (total remaining, users without credit, expiring in 7 days, logins in 30 days).
6. User list: filters plan, source, credit bucket, last-login bucket, search (name, email, mobile/userId as the
   directory search does); sort by remaining credit (default ascending), last login, last question, activation date;
   keyset paging 20/50/100 (max 100). Columns: user (name + email/masked id), plan · source, remaining credit,
   plan / top-up credit, nearest expiry, last login + provider label, last question, activation date + last TahlilApp sync,
   account status. A row opens the existing customer view.
7. CSV export of the filtered list (same columns, Tehran times), at most 10,000 rows; when the cap is hit the file says so
   in its last line and the UI shows a note.
8. Filter clicks in the «نمای کلی» slicers keep filtering the overview, analysis and trend tabs as today; the credit tab
   has its own filters (it is server-side and per user). Clicking a plan row in the credit tab sets the plan filter.
9. A note under the list explains that «آخرین ورود» is the last password / code / TahlilApp sign-in and a silent session
   renewal does not update it, so «آخرین پرسش» shows real activity.

## Data / Schema

No migration. Reads: `UserOperationalMetadata` (`LastSuccessfulLoginAtUtc`, `LastLoginProviderCode`), Identity users
and tenant membership, Billing `CustomerAccounts`, `WalletProjections`, `SubscriptionCreditPeriods`, `UsageCreditHolds`,
`TopUpCreditSources`, `TopUpUsageCreditHolds`, `SubscriptionPlans` (quota mode), AI logs for last question (same source as
the directory's `recordedUsage`). Check the query plan on production-size data; add no index unless the plan needs it.

## API

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| GET | `api/v1/admin/users/analytics/credits` | — | `AdminCreditReport` (asOfUtc, KPIs, per-plan rows, buckets, unlimited plan codes) | users.read + subscriptions.read + usage-ledger.read |
| GET | `api/v1/admin/users/analytics/credits/users` | plan, source, creditBucket, lastLogin, search, sort, cursor, pageSize | `AdminCreditUsersPage` (items, nextCursor, hasMore, asOfUtc) | same permissions; 400 on unknown filter/sort |
| GET | `api/v1/admin/users/analytics/credits/users.csv` | same filters | `text/csv` UTF-8 with BOM | cap 10,000 rows |

All are read-only, tenant-scoped, cancellable, and run with a 30 s command timeout.

## UI

`src/frontend/src/components/admin/user-analytics/` (new folder): `user-analytics-page.tsx` (tabs, URL sync),
`overview-tab.tsx`, `credits-tab.tsx`, `analysis-tab.tsx`, `trend-tab.tsx`; `user-analytics-model.ts` stays the shared
model. Compact light-theme layout as in the mockups: sticky filter bar, KPI row, tables with total row; phone: tabs
scroll sideways, tables become card lists. Persian labels as in the design proposal. Without credit permission the
credit tab shows a short permission notice instead of numbers.

## Non-Functional Requirements

- One set-based query per summary request (no per-user round trips); list page ≤ 100 rows.
- Logging of failures without PII; numbers as decimals, shown with `fa-IR` formatting.
- Authorization enforced on the server (policies above), not only by hiding the tab.

## Acceptance Criteria

- [ ] AC-1 The page shows four tabs; the open tab is in the URL and survives reload; every current feature (KPIs,
  slicers, cross-filtering, plan TahlilApp/manual split, subscriber list columns, drill-down, pivot + CSV, trend) still works.
- [ ] AC-2 The per-plan table shows, for each plan and in total, users, TahlilApp/manual, total, average, median,
  zero-credit users, expiring in 7 days, logins in 30 days and bucket distribution; numbers match a PostgreSQL fixture.
- [ ] AC-3 Remaining credit for a user equals the value the «کاربران» directory shows for the same user (one rule).
- [ ] AC-4 Max/unlimited users show «نامحدود» and are left out of sums, averages, medians, buckets and zero counts.
- [ ] AC-5 The user list filters by plan, source, credit bucket, last-login bucket and search; sorts by credit, last
  login, last question, activation; pages without gaps or duplicates.
- [ ] AC-6 Each row shows last login with provider and last question; never-logged-in users show «هرگز».
- [ ] AC-7 CSV export returns the filtered rows (≤ 10,000) with Persian headers that open correctly in Excel.
- [ ] AC-8 Without usage-ledger or subscription read permission the endpoints return 403 and the tab shows a notice.
- [ ] AC-9 Phone width (390 px) shows the tab bar, KPIs and card lists without horizontal page scroll.

## Assumptions

- "Last login" means `LastSuccessfulLoginAtUtc`; "last question" uses the directory's recorded-usage source.
- Credit line is added to remaining credit as the directory does today (no account has one in production now).
