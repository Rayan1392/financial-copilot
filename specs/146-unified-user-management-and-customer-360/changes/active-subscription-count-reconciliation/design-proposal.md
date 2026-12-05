# Admin «کاربران دارای اشتراک فعال» vs TahlilApp sales — design proposal

Status: Gate A: Approved by Kamran on 2026-12-05 (options A+B+C; D not approved)
Layers / Area: backend, frontend · Billing, Administration, TahlilApp integration (Feature 139 Design §11)

## Findings (production, 2026-12-05 ~15:40 UTC, read-only via admin API)

TahlilApp sales report (1405/8/17 – 1405/9/14): Plus ×6, Pro ×1. Sapio admin: Plus 4, Pro 3, Max 1.

| Buyer (TahlilApp) | Product | Purchase (UTC) | Sapio today | Why |
|---|---|---|---|---|
| حسین فراهانی (برزآبادی) | Plus | 12-05 08:51 | Plus ✓ | synced at launch |
| پژمان خلیلی | Plus | 12-03 05:36 | **Free** | last Sapio login/sync 12-03 05:14 — bought 21 min later, has not opened Sapio since |
| مقدمیان هاشم | Plus | 12-02 17:53 | **Free** (likely user «هاشم», b08b754d) | last sync 11-30; has not opened Sapio since purchase |
| کرمی فر مجید | Plus | 12-02 12:47 | Plus ✓ | |
| عدولی محمد باقر | Pro | 12-02 11:51 | Pro ✓ | |
| امین حاتمی نسب | Plus | 11-15 19:44 | Plus ✓ | |
| Miladfa | Plus | 11-08 15:39 | Plus ✓ | |

Extra in Sapio (not in the sales report):
- Pro: kamran.abdi@… and nimaazadiagah@… — manual/admin grants, no end date (not TahlilApp).
- Max: MILAD MAROOF — comes from TahlilApp itself (synced 12-05 11:01, window 12-01 → 03-01), but no Max sale exists in the report. Sapio reflects what TahlilApp returns; the grant was made on TahlilApp's side (promo/staff/test?) — to be confirmed with TahlilApp.

## Root causes

1. **Free TahlilApp users are never revalidated in the background** (`TahlilAppSyncStateStore.ClaimDueAsync`: "Paid, Active identities only: Free users are synchronised lazily on launch and login", Design §11). TahlilApp has no purchase webhook; Sapio only learns of a purchase when the buyer next opens Sapio. Buyers who buy and don't come back stay Free in every Sapio report. (Their access is fine: the next launch syncs them.)
2. **The analytics card counts every plan source together.** Manual admin grants (open-ended Pro) are mixed with TahlilApp-sold plans, so the card cannot be reconciled with the sales report.
3. Minor inconsistency: the analytics card and per-plan list read the account snapshot (`billing_customer_accounts.SubscriptionPlanCode`), while the user directory resolves the plan from `billing_external_plan_subscriptions`. Same answer today, but two rules for one fact.

## Proposed fix

A. **Background revalidation for Free TahlilApp identities** at a slow cadence: claim Free, Active identities whose last sync is older than `FreeStatusTtlHours` (proposed 6 h; config, validated 1–24), ordered oldest first, in the existing bounded batch/lease worker. ~660 identities → ~110 status calls/hour. Same refresher, same fail-closed policy, same timeouts. New config switch `Revalidation:IncludeFree` (default on in prod after release, off-able without deploy).

B. **Show the source in the card**: split each plan count into «تحلیل اپ» and «دستی» (manual/admin grant) and show the source column + «آخرین همگام‌سازی» in the per-plan user list, so the TahlilApp part is directly comparable to the sales report.

C. **One plan rule** for the card, the per-plan list and the directory (resolve TahlilApp-managed accounts from the external subscription windows, like the directory already does).

D. Optional: admin button «همگام‌سازی با تحلیل اپ» on a user's page to force a refresh (audited).

## Alternatives

- Ask TahlilApp for a purchase webhook / changed-since feed (best long-term, external dependency). Can follow A.
- Only B+C (no background calls): report becomes explainable but still undercounts buyers who haven't returned.

## Risks

- Extra load on the TahlilApp status API (bounded by batch size and TTL; check their rate limit).
- None for user access: refresh only ever applies the same decision launch would.
