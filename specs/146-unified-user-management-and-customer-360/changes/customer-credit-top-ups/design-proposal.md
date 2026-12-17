# Design Proposal: Purchased top-ups on the admin user credit card

Status: Gate A: Approved by Kamran on 2026-12-17

## Problem

On the admin user page (customer 360) the «اعتبارها» card shows «ظرفیت قابل‌مصرف» (wallet balance + approved credit line
− reserved − expired unheld credits) but only lists subscription credit periods. Credit bought as a TahlilApp top-up
(`billing_topup_credit_sources`, feature 151) is part of the spendable number but appears nowhere on the card, so a Plus
user with 260 plan credits can show 401 spendable credits with no visible reason. The «اعتبارها» tab of the user list
already shows «اشتراک X · شارژ Y» from the credit report SQL.

## Design (approved)

1. Credit card gets a field «مانده شارژ خریداری‌شده» beside «مانده دوره‌های اشتراک» (sum of active, unexpired top-up remainders).
2. Below the subscription period rows, one row per top-up, newest first: «شارژ TahlilApp: remaining از granted · خرید date ·
   انقضا date · فاکتور invoice · status». Used-up and expired top-ups are listed too (status shows it).
3. «نزدیک‌ترین انقضا» takes the earliest expiry of active periods and active top-ups (same rule as the credit report).
4. Backend only reads: customer-360 credit view gains `ActiveTopUpCredits` and `TopUps` (from `billing_topup_credit_sources`
   joined to `billing_tahlilapp_topup_purchases` for the invoice id). No migration, no write path, spendable formula unchanged.

## Alternatives rejected

- Showing only the sum (owner offered, chose the full list).
- A new tab: the card is short; the rows fit under the periods with the existing pagination pattern.
