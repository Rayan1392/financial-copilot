# Feature 146 Change — Active Subscription Count Reconciliation (BUG-111)

## Feature Folder   `146-unified-user-management-and-customer-360/changes/active-subscription-count-reconciliation`
## Layers / Area    backend, frontend, ops · Administration, Billing, Authentication (TahlilApp)
## Priority         P1
## Complexity       M
## Depends On       146 change `subscription-user-directory` (done), 139 (done), 152 (done)
## References       `design-proposal.md` (this folder), `specs/139-tahlilapp-session-exchange/Design.md` §11, `specs/146-unified-user-management-and-customer-360/changes/subscription-user-directory/user-story.md`, `src/backend/FinancialCopilot.Infrastructure/Administration/EfCoreAdminUserQueries.cs`, `src/backend/FinancialCopilot.Infrastructure/Authentication/TahlilApp/TahlilAppSyncStateStore.cs`, `src/backend/FinancialCopilot.Domain/Identity/TahlilApp/TahlilAppSubscriptionPolicy.cs`

## User Story

As the owner, I want «کاربران دارای اشتراک فعال» in «آمار کاربران» to agree with TahlilApp's sales report, and to show which plans come from TahlilApp and which were granted by hand, so I can reconcile Sapio with partner sales.

## Context

Production on 2026-12-05: TahlilApp sold Plus ×6 and Pro ×1; Sapio showed Plus 4, Pro 3, Max 1. Two Plus buyers bought after their last Sapio visit and are still Free in Sapio because Free TahlilApp identities are only synchronised on launch/login. Two Pro accounts are manual grants. In addition the background revalidation worker is not enabled in production (`Authentication:TahlilApp:Revalidation:Enabled` is unset in the API container; the worker container has TahlilApp disabled), so even paid identities refresh only on use.

## Scope

1. Background revalidation also claims Free, Active TahlilApp identities whose last successful or failed sync is older than `Revalidation:FreeStatusTtlHours` (default 6, valid 1–24), oldest first, through the existing lease/batch worker and refresher. Switch `Revalidation:IncludeFree` (default true). Production enables revalidation in the API container.
2. The plan of an account is resolved by one rule for the analytics card, the per-plan user list and the user directory: a TahlilApp-managed account takes its plan from active external windows (Max first, then latest expiry, Pro over Plus on a tie) or Free; any other account takes its stored plan within its effective window.
3. Each active-plan count in the card shows its split into «تحلیل اپ» and «دستی». The per-plan user list shows the source and, for TahlilApp users, the last synchronisation time.

## Out Of Scope

- A manual "sync now" button (option D, not approved).
- A TahlilApp purchase webhook or batch status endpoint (backlog).
- Changing who has which plan; the MILAD MAROOF Max window is TahlilApp data.

## Acceptance Criteria

1. With revalidation enabled, a Free TahlilApp identity whose last sync is older than `FreeStatusTtlHours` is claimed by the worker and refreshed; a paid purchase observed in the status response is applied exactly as on launch.
2. A Free identity synced within `FreeStatusTtlHours`, a suspended/revoked identity, or one under another lease is not claimed. Paid identities keep their current due-time behaviour and are claimed before Free ones.
3. `IncludeFree = false` restores the paid-only claim. Invalid `FreeStatusTtlHours` fails options validation at start-up.
4. For a TahlilApp-managed account whose stored snapshot disagrees with its active external windows, the card count, the per-plan list and the directory all report the plan from the windows.
5. A non-TahlilApp account with an open-ended or in-window plan is counted under that plan as «دستی»; a lapsed window counts as Free, consistently in all three views.
6. The card shows, per plan, total = «تحلیل اپ» + «دستی»; the per-plan list shows a source column and «آخرین همگام‌سازی» for TahlilApp rows.
7. Permissions, tenant scope, pagination and cursor behaviour of the existing endpoints are unchanged.
8. After deployment, the owner's production check matches TahlilApp's report for Plus and Pro sold within the period, once each buyer's identity has been revalidated (≤ 6 h).

## Assumptions

- TahlilApp's partner status limit (Design §11: below 60/minute per process, 1.1 s pace) is respected: ~660 Free identities / 6 h ≈ 2 calls/minute.
- One API process runs the worker in production.
