# Alert settings reachable without Telegram (Feature 175, BUG-081)

Status: Gate A: Approved by the owner on 2026-12-02 («Gate A تأیید، با پیشنهادها موافقم»); OQ-286, OQ-287 and
OQ-288 = the agent's proposals (A).

## Feature Folder   `175-monthly-production-sales-alerts/changes/alert-settings-entry`
## Layers / Area    frontend · Notifications, FinancialData (monthly activity alerts)
## Priority         P1
## Complexity       S
## Depends On       175-monthly-production-sales-alerts, 175 change `alerts-in-messages` (released in 1.45.1)
## References       `specs/bugs.md` (BUG-081), 175 change `alerts-in-messages` (`user-story.md` item 12, AC-16), `docs/monthly-activity-alerts.md`, `src/frontend/src/routes/_app.telegram-link.tsx`, `src/frontend/src/components/app/monthly-activity-alert-settings.tsx`, `src/frontend/src/components/app/account-menu.tsx`, `src/frontend/src/routes/m.account.index.tsx`

## Request

The owner, 2026-12-02: where can a user set the monthly production and sales alert, for all companies or only the
followed symbols? After BUG-081 was found: record it and use option 2, an entry in the account menu.

## Discovery

- The settings block `MonthlyActivityAlertSettings` already has everything: on/off, «نمادهای دنبال‌شدهٔ من» or
  «همهٔ شرکت‌ها», «جهش‌ها و افت‌های بزرگ» or «همهٔ تغییرات مهم», monthly cap and price text. With
  `inAppDelivery` it enables the switch without Telegram and says the message comes only in «پیام‌ها». It hides
  itself when the API answers 404 (feature off on the server).
- Its only host is `/telegram-link`, which renders it inside `link ? … : …`, so a user without a link sees only
  «پس از اتصال تلگرام، تنظیم هشدار اطلاعیه‌های کدال در همین صفحه فعال می‌شود.».
- Desktop account menu (`account-menu.tsx`): «پروفایل حساب», «پیام‌ها», «اتصال تلگرام», then optional items.
  Mobile account page (`m.account.index.tsx`): «پروفایل و امنیت حساب», «پیام‌ها», «اتصال تلگرام», … Both link
  to the desktop `/telegram-link` page today; the inbox has a desktop route `/messages` and a mobile route
  `/m/account/messages` (`MobileScreen`).
- The backend needs no change: `GET/PUT api/v1/monthly-activity-alerts/me` work without a Telegram link when
  `InAppEnabled` is on (slice 2, AC-01).

## Proposed design

1. A new page holds the block: desktop `/alerts` (`_app.alerts.tsx`, same frame as `/messages`) and mobile
   `/m/account/alerts` (`MobileScreen`, back to `/m/account`). Title per OQ-286.
2. A menu item after «پیام‌ها» on the desktop account menu and on the mobile account page, with a bell icon. It is
   shown only while the settings API answers (the same query as the block, key `monthly-activity-alert`); a 404
   (feature off) hides it, so nothing appears before the owner switches the feature on.
3. With `InAppEnabled` off and no Telegram link, the existing note «… ابتدا حساب تلگرام خود را وصل کنید.» gets a
   link to «اتصال تلگرام».
4. On «اتصال تلگرام»: per OQ-288 (proposal: the block is replaced by one line linking to the new page). Codal alert
   settings per OQ-287 (proposal: unchanged).
5. No backend, database or API change; no new switch (the page follows `MonthlyActivityAlerts:Enabled`).

No change to the approved rules, scope options, modes, prices or cap of Feature 175: this restores the approved
slice 2 behaviour (a user without Telegram can turn the alert on), so it is a correction, not a new feature.

## Acceptance criteria (draft)

- AC-01 A signed-in user without a Telegram link, `InAppEnabled` on, opens the new page from the desktop menu and
  from the mobile account page, turns the alert on and chooses «همهٔ شرکت‌ها» or «نمادهای دنبال‌شدهٔ من».
- AC-02 With the feature off (API 404) neither menu item nor page content appears; opening the address directly
  shows a short "not available" line, not an error.
- AC-03 With `InAppEnabled` off and no link, the switch stays disabled and the note links to «اتصال تلگرام».
- AC-04 «اتصال تلگرام» behaves per OQ-287 and OQ-288; Codal alert settings unchanged.
- AC-05 Page and menu tests (not only the block): vitest for both routes and both menus; build, typecheck and lint
  not worse than `specs/test-baseline.md`.
- AC-06 Owner check on production after release: a user without Telegram turns the alert on from the menu.

## Risks

- Two places to change one setting if OQ-288 = (B); the shared query key keeps them in step.
- The 1.46.0 CHANGELOG line («دیگر لازم نیست حساب تلگرام وصل باشد») is wrong until this ships; the release that
  carries the fix gets a Fixed line.
