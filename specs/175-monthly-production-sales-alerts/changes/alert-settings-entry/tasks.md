# Tasks: Alert settings reachable without Telegram (BUG-081)

Status: Gate A: Approved by the owner on 2026-12-02 — Gate B: Approved by the owner on 2026-12-02 («Gate B تأیید، شروع کن»)

## Feature Folder

`175-monthly-production-sales-alerts/changes/alert-settings-entry`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On: slice 2 `alerts-in-messages` is released (1.45.1, deployed with 1.46.0); its open ACs do not
  block a frontend entry point.
- [x] Read `user-story.md`, the design proposal and `docs/monthly-activity-alerts.md`.
- [x] OQ-286, OQ-287, OQ-288 answered.

## Implementation Tasks

### 1. Shared query and page body

- [x] 1.1 Export the settings query (key `monthly-activity-alert`, `retry: false`) as a hook from
  `monthly-activity-alert-settings.tsx` (or a small `monthly-activity-alert-queries.ts`), used by the block, the
  menus and the Telegram page, so there is one owner of the key.
- [x] 1.2 `AlertsPageBody`: heading «هشدارها», the block, and «این بخش فعلاً در دسترس نیست.» on 404.
- [x] 1.3 In the block, the «ابتدا حساب تلگرام خود را وصل کنید.» note links to `/telegram-link`.

### 2. Routes

- [x] 2.1 `src/frontend/src/routes/_app.alerts.tsx` (`/alerts`, frame of `/messages`).
- [x] 2.2 `src/frontend/src/routes/m.account.alerts.tsx` (`MobileScreen`, title «هشدارها», back `/m/account`,
  `showTabBar={false}`, `hideNewChat`).
- [x] 2.3 Regenerate `routeTree.gen.ts` with the project's router plugin (build), not by hand.
- [x] 2.4 `path-map.ts`: `/alerts` → `/m/account/alerts` (auto and manual), `/m/account/alerts` → `/alerts`.

### 3. Entry points

- [x] 3.1 Desktop `account-menu.tsx`: item «هشدارها» with `Bell` after «پیام‌ها», only when the query has data.
- [x] 3.2 Mobile `m.account.index.tsx`: row «هشدارها» after «پیام‌ها», same condition; bell icon in the existing
  icon set (add one to the mobile icon module if none exists).
- [x] 3.3 `_app.telegram-link.tsx`: remove `<MonthlyActivityAlertSettings />`; while the query has data, one line
  «تنظیم هشدار گزارش تولید و فروش ماهانه در صفحهٔ «هشدارها» است.» linking to `/alerts`, outside the
  `link ? … : …` branch. Codal settings unchanged.

## Tests

- [x] T1 Desktop menu: «هشدارها» shown with settings data, hidden on 404 (in `alerts-entry-points.test.tsx`, with
  T2 to T4, rather than `account-menu.test.tsx`).
- [x] T2 New test for the mobile account page row (shown / hidden).
- [x] T3 New test for `/alerts` and `/m/account/alerts` bodies: block shown without a Telegram link
  (`telegramLinked: false`, `inAppDelivery: true`); «این بخش فعلاً در دسترس نیست.» on 404.
- [x] T4 Telegram page: no block, link line shown when on and hidden on 404, Codal settings still rendered.
- [x] T5 `monthly-activity-alert-settings.test.tsx`: the note links to `/telegram-link` when inbox delivery is off.
- [x] T6 `path-map` tests for the new pair.

## Definition Of Done

- [x] In `src/frontend` (worktree of `3d039ec5`, 2026-12-02): lint of the touched files clean; `npm run test` 1,039
  passed, 6 files failed, the known six (3 browser files that cannot load, `markdown-message`,
  `monthly-product-trend-chart`, `fa-terminology` on `profile-editor.tsx` and a fixture); `npm run build` green;
  `npm run typecheck` 37 errors, the baseline count, none in a touched file.
- [x] No backend change, so `dotnet test` was not run.
- [~] AC-01 to AC-06: tests T1–T6 (the new `alerts-entry-points.test.tsx` covers both menus, both pages and the
  Telegram page, on and off) and `npm run test:alerts-page-browser` (page body, light/dark, 1280/360/320 px, with and
  without Telegram, 12/12; screenshots in `evidence/browser`). The phone check draws the page body with the phone
  page's padding, not `MobileScreen`; the full app was not run. AC-07 stays with the owner.
- [x] `docs/monthly-activity-alerts.md` says where the settings live; `specs/README.md` 175 entry mentions the change.
- [x] CHANGELOG `## [Unreleased]` `### Fixed` line added; «هشدارها» checked against `ALERTS_TITLE`.
- [x] BUG-081 status updated in `specs/bugs.md`.
