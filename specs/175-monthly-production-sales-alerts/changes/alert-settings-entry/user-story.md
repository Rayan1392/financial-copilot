# User Story: Alert settings reachable without Telegram (BUG-081)

## Feature Folder

`175-monthly-production-sales-alerts/changes/alert-settings-entry`

## Layers / Area

Layers: frontend
Area: Notifications, FinancialData (monthly activity alerts)

## Priority

P1

## Complexity

S

## Depends On

175-monthly-production-sales-alerts, 175 change `alerts-in-messages` (released in 1.45.1)

## References

- `specs/175-monthly-production-sales-alerts/changes/alert-settings-entry/design-proposal.md` (approved at Gate A, 2026-12-02)
- `specs/bugs.md` BUG-081; `specs/open-questions.md` OQ-286, OQ-287, OQ-288 (all answered (A))
- `specs/175-monthly-production-sales-alerts/changes/alerts-in-messages/user-story.md` (item 12, AC-16)
- `docs/monthly-activity-alerts.md` (switches)
- Code: `src/frontend/src/components/app/monthly-activity-alert-settings.tsx`, `src/frontend/src/routes/_app.telegram-link.tsx`, `src/frontend/src/components/app/account-menu.tsx`, `src/frontend/src/routes/m.account.index.tsx`, `src/frontend/src/lib/experience/path-map.ts`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a signed-in user without a linked Telegram account,
I want to find the monthly production and sales alert in my account menu,
so that I can turn it on for my followed symbols or for all companies and receive it in «پیام‌ها».

## Business Context

Slice 2 of Feature 175 made the alert work without Telegram, but its settings are shown only on «اتصال تلگرام»
and only after a link. Users without Telegram cannot subscribe, and the 1.46.0 release note says they can.

## Scope

- A page «هشدارها»: desktop `/alerts`, mobile `/m/account/alerts`, holding `MonthlyActivityAlertSettings`.
- An item «هشدارها» after «پیام‌ها» in the desktop account menu and on the mobile account page, shown only while
  the alert settings API answers (feature on).
- On «اتصال تلگرام»: the monthly alert block is replaced by one line linking to «هشدارها» (OQ-288 = A). Codal alert
  settings stay there unchanged (OQ-287 = A).
- With inbox delivery off and no Telegram link, the note «… ابتدا حساب تلگرام خود را وصل کنید.» links to
  «اتصال تلگرام».
- Desktop/mobile switch mapping for the new page (`path-map.ts`).

## Out Of Scope

- Any backend, API, database, switch, price, rule or mode change.
- Moving the Codal alert settings; Web Push (slice 3).

## Functional Requirements

1. `/alerts` and `/m/account/alerts` render the heading «هشدارها» and `MonthlyActivityAlertSettings`.
2. When the settings API answers 404 (feature off), the page shows «این بخش فعلاً در دسترس نیست.» instead of an
   empty page; other errors keep the block's own retry.
3. The menu item uses the same query (`monthly-activity-alert` key) as the block, so it appears only after a
   successful answer and disappears on 404; it never blocks the menu while loading.
4. `/telegram-link`, linked or not, shows no monthly alert block; while the feature is on it shows one line
   «تنظیم هشدار گزارش تولید و فروش ماهانه در صفحهٔ «هشدارها» است.» with a link to `/alerts`.
5. `path-map.ts`: phones are sent from `/alerts` to `/m/account/alerts`; «نمایش نسخه دسکتاپ» from
   `/m/account/alerts` goes to `/alerts`.

## Data / Schema

None.

## API (if any)

None changed. Uses `GET/PUT api/v1/monthly-activity-alerts/me`.

## UI (if any)

Desktop page in the `/messages` frame (`max-w-3xl`, `text-xl` heading); mobile page in `MobileScreen` with back
to `/m/account`. Desktop menu icon `Bell` (lucide); mobile row with an `IconTile` bell in the style of the other
rows. RTL, Persian labels as above.

## Non-Functional Requirements

No new request on menu open beyond the shared, cached settings query (`retry: false`). No change to authorization:
the pages are under the signed-in app frames.

## Acceptance Criteria

- [ ] AC-01 A signed-in user without a Telegram link, `InAppEnabled` on, opens «هشدارها» from the desktop account
  menu and from the mobile account page, turns the alert on and chooses «همهٔ شرکت‌ها» or «نمادهای دنبال‌شدهٔ من».
- [ ] AC-02 With the feature off (404) neither menu shows «هشدارها», and the page shows «این بخش فعلاً در دسترس
  نیست.».
- [ ] AC-03 With `InAppEnabled` off and no link, the switch stays disabled and the note links to «اتصال تلگرام».
- [ ] AC-04 «اتصال تلگرام» shows no monthly alert block, shows the link line while the feature is on, and its Codal
  alert settings are unchanged.
- [ ] AC-05 The desktop/mobile switch maps `/alerts` ↔ `/m/account/alerts`.
- [ ] AC-06 Vitest covers both pages, both menus and the Telegram page (not only the block); build, typecheck and
  lint not worse than `specs/test-baseline.md`.
- [ ] AC-07 Owner check in production after release: a user without Telegram turns the alert on from the menu.

## Assumptions

- The 404 of the settings API is the only signal that the feature is off (as the block already assumes).
