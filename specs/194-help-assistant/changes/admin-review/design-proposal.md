# Feature 194 phase 2: admin review page for help-assistant questions (design proposal)

Status: Approved at Gate A by Kamran on 2026-12-08 (card «تأیید با پیشنهادهای پیش‌فرض»: Q1 store UserId, Q2 /admin sidebar, Q3 no «fixed» mark). Requested by the owner on 2026-12-08.

## Goal
Let an admin see what people ask the help assistant («دستیار راهنما»), how it answered, what they disliked, and what the guides are
missing. The page must be compact and easy to use: good filters, and **sections split into tabs, not stacked on one long page**.

## Placement
- A new item «دستیار راهنما» in the /admin sidebar, group «کاربران و پشتیبانی», right after «تاریخچه پرسش و پاسخ کاربران».
- The open tab is kept in the URL (`?tab=overview|questions|gaps|settings`), so a link opens the same view.
- Permission: the same as the chat history (users.read), because rows hold users' own words. The settings tab is read-only.

## Tabs (mockups: `/mnt/project-files/help-chatbot/admin-review/tab-*.png`)
1. **نمای کلی** (`tab-overview.png`): range chips (today, 7, 30, 90 days); cards for questions, distinct users, answered %,
   👍 share of feedback, median/p95 response time, tokens; a daily stacked bar chart by result; results table; most-cited guide
   pages; model/provider counts, fallback count, region-403 retries.
2. **پرسش‌ها** (`tab-questions.png`): one compact filter row (search in question and answer, Tehran date range, result,
   feedback, channel, user by phone/email) and quick chips (👎, not in guide, errors and limits, slow > 10 s) with counts.
   Table: time, user, one-line question, result badge, feedback, response time; 20/50/100 per page. A row opens a side drawer:
   full question and answer, cited pages, result, feedback, provider/model/fallback, tokens (cached), time, earlier messages
   count, guide version, link to the customer view, and the same user's other questions in the last 7 days.
3. **کمبودهای راهنما** (`tab-gaps.png`): questions answered «در راهنما نبود» or rated 👎, identical questions grouped
   (normalized text), with count, distinct users, reason and last time. This is the to-do list for improving the guides.
   The tab badge shows how many groups appeared in the last 7 days.
4. **وضعیت و تنظیمات** (`tab-settings.png`): read-only config (switch, provider, host, model, fallback, F186 uses the help
   engine, limits, retention, guide version and size), today's usage against the global limit, users who hit their daily limit,
   circuit breaker state. Settings still change in the server .env.

Phone: tabs scroll sideways, the table becomes a card list, the drawer becomes a bottom sheet. Light theme like the rest of /admin.

## Data changes (one migration, new columns nullable, old rows show «—»)
Today's row has no user id (only a salted hash), no cited pages and no retry count, so three columns are added:
- `UserId` (nullable): lets the page show who asked and link to the customer view. The hash stays for feedback checks.
- `PagePaths` (text): pages the answer linked to (for «most-cited pages» and the drawer).
- `Attempts` (int): model calls made, so region-403 retries are visible.
Index `(UserId, CreatedAt)`; existing `CreatedAt` index serves the range filters. Rows stay 90 days.

## API (admin, read-only)
- `GET api/admin/help-assistant/interactions` (paged, filters above, newest first, max 100 per page)
- `GET api/admin/help-assistant/interactions/{id}`
- `GET api/admin/help-assistant/summary?fromUtc&toUtc` (cards, daily series, results, pages, models)
- `GET api/admin/help-assistant/gaps?fromUtc&toUtc` (grouped, top 100)
- existing `GET api/admin/help-assistant/provider` gains today's usage and breaker state.
Queries run on at most 90 days of rows; search is a bounded `ILIKE` on question/answer.

## Out of scope (backlog)
Marking a gap as fixed, editing settings from the page, exporting to Excel, cost in Toman (tokens only for now), Telegram channel.

## Open questions (defaults recommended)
- Q1 Who asked: store `UserId` from now on and show the user (recommended), or keep only the hash (no names, filter by user still works).
- Q2 Placement: /admin sidebar item (recommended) or the «عملیات داده» console.
- Q3 Gaps tab without a «fixed» mark in v1 (recommended), or add a reviewed/fixed state now (needs another table).

## Delivery
One PR (backend + frontend + tests + screenshots light/phone), no switch needed: the page is admin-only and read-only.
