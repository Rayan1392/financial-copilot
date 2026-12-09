# User stats: credit report by plan + last login, and tabbed redesign (design proposal)

Status: Gate A: Approved by Kamran on 2026-12-09 (Q1–Q3 recommended options: show last login + last question, Max shown as «نامحدود», remaining = spendable now). Requested by Kamran on 2026-12-09.
Spec home (after Gate A): `specs/146-unified-user-management-and-customer-360/changes/user-stats-credit-report/`.
Layers / Area: backend · frontend — Administration, Billing (read only).

## Goal
In «مدیریت / آمار کاربران» show how much credit users have left, broken down by subscription type, and each user's
last login. Keep every current feature of the page, but split it into tabs so it is compact and easy to filter
(owner's admin UI rule: no long page of stacked sections).

## What exists today (discovery)
- Page `user-analytics-panel.tsx` (1,367 lines), one long page: filter bar, 4 KPIs, 4 slicer cards (source, plan, status,
  activity), «کاربران دارای اشتراک فعال» plan buttons with a paged user list (activation, source, last sync), drill-down
  tree, pivot table (CSV), sign-up trend. Data: `GET admin/user-analytics` (PII-free cube) + `GET admin/subscriptions/{plan}/users`.
- **Last login is recorded**: `UserOperationalMetadata.LastSuccessfulLoginAtUtc` + provider, set on password/OTP login
  and TahlilApp launch. **Caveat:** a silent token refresh does not update it, and a refresh token lives 30 days and is
  renewed on use, so an active user can show an old «آخرین ورود». We also have «آخرین پرسش» (last question time from the
  AI logs), which reflects real activity. Proposal: show both.
- **Remaining credit** per user is already computed for the «کاربران» directory: wallet balance − reserved − expired but
  unheld credits (+ approved credit line). Today that runs per user (one extra query each), fine for 50 rows but not for
  a whole-population report, so the report needs a set-based query.
- Plans: Free (250), Plus (260), Pro (2,600) are finite; **Max is Unlimited**, so its remaining credit is shown as
  «نامحدود» and left out of sums, averages and the «بدون اعتبار» count.

## New layout: 4 tabs (tab kept in the URL `?tab=`)
Mockups (project files): `/mnt/project-files/user-stats-credit-report/screens/desktop-overview.png`, `screens/desktop-credits.png`, `screens/desktop-analysis.png`,
`/mnt/project-files/user-stats-credit-report/screens/phone-overview.png`, `screens/phone-credits.png`. The admin panel is light-only, so there is no dark mockup.

1. **نمای کلی** — sticky filter bar (sign-up range + active filter chips + clear), 4 KPIs, the 4 slicer cards in a
   2×2 grid (4 in a row on wide screens). Clicking a row filters every tab, as today.
2. **اشتراک و اعتبار** (new) — replaces the «کاربران دارای اشتراک فعال» block and adds the requested report:
   - Filter row: plan (همه/Free/Plus/Pro/Max/بدون اشتراک), source (تحلیل‌اپ/دستی), credit bucket (صفر, ۱–۲۰, ۲۱–۱۰۰,
     بیش از ۱۰۰), last login (۷/۳۰/۹۰ روز، بیش از ۹۰، هرگز), search (name, mobile, email), CSV export.
   - KPIs: total remaining credit, users with no credit, credit expiring in the next 7 days, logins in the last 30 days.
   - **Per-plan table**: users, TahlilApp/manual split (kept from today), total remaining, average, median, users with
     zero credit, expiring in 7 days, logged in within 30 days, a small stacked bar of the credit buckets; total row.
     Clicking a row filters the user list below.
   - **User list** (paged 20/50/100, sortable by credit, last login, last question, activation): user, plan · source,
     remaining credit, plan credit / top-up credit, nearest expiry, last login (+ how: TahlilApp, password, code),
     last question, activation date and last TahlilApp sync (today's columns kept). Row opens the existing customer view.
3. **تحلیل چندبعدی** — drill-down tree and pivot table side by side (unchanged features, CSV kept).
4. **روند** — sign-up trend (unchanged).

Phone: tabs scroll sideways, tables become card lists, KPIs 2 per row.

## API (admin, read only; same permissions as today: users.read + subscriptions/credits read)
- `GET api/v1/admin/user-analytics/credits` → per-plan summary + KPIs + bucket counts, one set-based SQL over wallet
  projections, active credit periods, top-up sources and holds (same rule as the directory: one owner for "remaining
  credit"; the per-user code moves to a shared set-based query so both use it).
- `GET api/v1/admin/user-analytics/credits/users?plan&source&creditBucket&lastLogin&search&sort&cursor&pageSize`
  → keyset-paged list (max 100 per page), and `…/users.csv` capped at 10,000 rows.
- No migration, no new data, no feature switch (admin-only, read-only). Index check on `UserOperationalMetadata.LastSuccessfulLoginAtUtc`.

## Out of scope (backlog)
Credit history over time (needs daily snapshots), "last seen" from token refresh, Telegram-only activity separately.

## Open questions (my recommendation first)
- Q1 Last login: show both «آخرین ورود» and «آخرین پرسش» (recommended), or also start recording the last token refresh as
  «آخرین بازدید» (small change in the auth path + migration).
- Q2 Max (unlimited): show «نامحدود» and leave out of totals (recommended).
- Q3 Remaining credit = spendable now (balance − reserved − expired) (recommended), not the raw wallet balance.

## Delivery
One PR into develop: backend query + 2 endpoints + tests, frontend split into tab files (the 1,367-line panel is broken
into `user-analytics/overview|credits|analysis|trend`), vitest + screenshots, CHANGELOG line as BUG-111 did.
