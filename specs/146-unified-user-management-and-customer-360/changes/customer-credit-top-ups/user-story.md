# User Story: Purchased top-ups on the admin user credit card

## Feature Folder

`146-unified-user-management-and-customer-360/changes/customer-credit-top-ups`

## Layers / Area

Layers: backend | frontend
Area: Administration | Billing

## Priority

P2

## Complexity

S

## Depends On

146-unified-user-management-and-customer-360, 151-tahlilapp-paid-credit-top-ups

## References

- `specs/146-unified-user-management-and-customer-360/changes/customer-credit-top-ups/design-proposal.md` (approved at Gate A)
- `specs/151-tahlilapp-paid-credit-top-ups/` (top-up sources, statuses, expiry)
- `specs/146-unified-user-management-and-customer-360/changes/user-stats-credit-report/` (same «شارژ» and next-expiry rules)
- Data model: `BillingDbContext.TopUpCreditSources` (`TopUpCreditSourceRow`), `TahlilAppTopUpPurchases` (`TahlilAppTopUpPurchaseRow.InvoiceId`)
- Code: `EfCoreAdminUserQueries.ReadCreditSectionAsync`, `AdminCustomerCreditView`, `src/frontend/src/components/admin/admin-page.tsx` («اعتبارها» section), `admin-client.ts` `AdminCustomerCredits`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As an admin,
I want the user page's credit card to list the credit top-ups the user bought,
so that I can see why spendable credit is higher than the plan's credits without querying the database.

## Business Context

2026-12-17: the owner saw a Plus user (260 plan credits) with 401 spendable credits. The difference was a 500-credit
TahlilApp top-up bought that morning; it was only visible through a production SQL query.

## Scope

- Customer-360 credit view returns active top-up remainder and a list of the account's top-ups.
- Credit card shows «مانده شارژ خریداری‌شده», one row per top-up, and next expiry over periods and top-ups.

## Out Of Scope

- Telegram/Bale channel gifts, manual adjustments and credit line as separate rows (manual adjustments already appear in
  «تاریخچه اعتبار»; credit line already has its own field).
- Any change to how spendable credit is computed or consumed.

## Functional Requirements

1. `AdminCustomerCreditView` gains `ActiveTopUpCredits` (sum of `RemainingCredits` of top-ups with status Active,
   `ExpiresAtUtc` > now, remaining > 0) and `TopUps` (at most 50, newest `CreatedAtUtc` first).
2. Each top-up item: id, granted credits, remaining credits, bought at (`CreatedAtUtc`), expires at, invoice id (nullable),
   status. A top-up whose `ExpiresAtUtc` ≤ now is reported with status `Expired` even if the row still says Active.
3. `NextExpiryUtc` = earliest expiry among active periods and active top-ups.
4. UI: field «مانده شارژ خریداری‌شده»; rows «شارژ تحلیل‌اپ: ۳۹۷ از ۵۰۰ · خرید … · انقضا … · فاکتور … · فعال/تمام‌شده/منقضی»,
   paged like the period rows; Persian status labels; no rows → nothing shown.

## Data / Schema

Read only: `billing_topup_credit_sources`, `billing_tahlilapp_topup_purchases`. No migration.

## API (if any)

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| GET | `/api/v1/admin/users/{userId}/customer-360` | — | `credits.activeTopUpCredits`, `credits.topUps[]` added | additive; same permissions |

## UI (if any)

Admin user page, «اعتبارها» card (light-only admin, RTL, compact). Numbers with `fa-IR`, dates with the page's `dateLabel`.

## Non-Functional Requirements

One extra set-based query per page load (no N+1), bounded to 50 rows; failure falls under the section's existing
`billing_read_failed` handling.

## Acceptance Criteria

- [x] For an account with an active top-up, customer-360 returns `activeTopUpCredits` equal to its remaining credits and the top-up in `topUps` with its invoice id.
- [x] A used-up and an expired top-up are listed with statuses that the UI shows as «تمام‌شده» and «منقضی», and are not in `activeTopUpCredits`.
- [x] `nextExpiryUtc` is the top-up expiry when it is earlier than every active period's expiry.
- [x] The credit card shows «مانده شارژ خریداری‌شده» and one row per top-up; with no top-ups it shows the field as ۰ and no rows.
- [x] «ظرفیت قابل‌مصرف» value is unchanged by this change.

## Assumptions

- Top-up rows that TahlilApp later revoked keep their stored status (shown as-is if not Active).
