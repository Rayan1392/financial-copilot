# Design Proposal: «عملیات داده» console redesign (menu and pages, fund portfolio excluded)

Status: Gate A: Approved by Kamran on 2026-12-02

Requested by the owner on 2026-12-02 with screenshots of the «عملیات داده» menu, «رابط فعلی نواوران» and the
CyclicalWaves v2 «اجراهای اخیر» table: redesign the menu and every page in it except «پرتفوی صندوق‌ها».

## Discovery

Shell: `src/frontend/src/components/admin/data-management-shell.tsx` (wrapped by `data-management-guard.tsx`, routes
`src/frontend/src/routes/admin_.data.*.tsx`). Pages:

| Menu item | Component | State today |
|---|---|---|
| نمای کلی | `data-management-overview-page.tsx` | Source cards with raw codes (`NoavaranCurrentApi`, `ArchiveOneTime`…); also an embedded «ورود اطلاعات پرتفوی صندوق» upload/review block (fund data) using `window.prompt` for a JSON decision. |
| ورود آرشیو | `archive-import-page.tsx` | All English (Frozen, Actions, Dry-run/Import/Validate/Freeze/Re-import, Coverage, Run History). |
| رابط فعلی نواوران | `noavaran-current-api-page.tsx` | All English; five stacked sections (API Health, Scheduled Sync, Dataset Watermarks, Monthly Activity Backfill, Fundamental Index Catch-up); table headers not aligned with their cells in RTL; Gregorian dates in Persian digits (`۰۱/۱۲/۲۰۲۶`). |
| پل StockMarketDB | `stock-market-db-page.tsx` | English (Transitional Bridge Source, Datasets, Freshness, TSETMC Direct Feed). |
| CyclicalWaves v2 | `cyclicalwaves-v2-page.tsx` | Persian labels, but run table shows raw codes (TickerGaugeEquilibrium, CodalAnnouncement, CompletedWithErrors), UTC Gregorian dates wrapped on two lines, counts as one long dotted string, «نمایش خطا» expands inline and breaks the row. |
| پایش زنده | `data-sync-monitor-page.tsx` | All English (Data Sync Monitor, Active/Recent Runs, Run Detail). |
| تطبیق داده‌ها | `reconciliation-page.tsx` | English placeholder «Coming in a future release». |

Shell problems: light, ungrouped menu unrelated to the redesigned admin panel (change 037
`admin-sidebar-and-user-filters`); `border-r` puts the divider on the screen edge in RTL; «دریافت تولید و فروش ماهانه»
(`/admin/getCompanyId`) is reachable from the admin sidebar but not from this menu; the guard's denial text is English.

## Design

### 1. One admin console look

- The data menu uses the same dark grouped sidebar as `/admin` (change 037). The sidebar pieces (frame with brand
  header, scrolling menu, account card; group heading; item) move from `admin-page.tsx` into a shared
  `admin-sidebar.tsx`, used by both shells. One owner for the console navigation look.
- Menu groups: a «بازگشت به پنل مدیریت» item on top, then
  «نمای کلی»; «منابع داده» (ورود آرشیو نواوران، رابط فعلی نواوران، پل StockMarketDB با برچسب «موقت»، CyclicalWaves v2);
  «ورود دستی» (پرتفوی صندوق‌ها — link only, page unchanged; دریافت تولید و فروش ماهانه); «پایش» (پایش زنده،
  تطبیق داده‌ها با برچسب «به‌زودی»).
- Content header: breadcrumb «مدیریت / عملیات داده / <صفحه>», page title, one-line purpose, page actions (refresh,
  run) on the left. Same one-screen desktop layout as `/admin`: sidebar full height, content scrolls.

### 2. Shared building blocks (`data-ops-ui.tsx`, `data-ops-labels.ts`)

- `PageHeader`, `SectionCard` (title, help text, actions), `StatTile`, `EmptyState`, `ErrorBanner` with «تلاش دوباره».
- `RunStatusBadge`: Persian label + icon + colour for every run status (موفق، ناموفق، با خطا تمام شد، در حال اجرا، در
  صف، در انتظار، قابل تکرار، لغوشده); the raw code stays in the tooltip for log searches.
- One label table for triggers (زمان‌بندی‌شده، دستی، اطلاعیهٔ کدال، جبران پس از راه‌اندازی، خودکار…), data sources and
  modes, and run domains (OQ-319). Unknown codes fall back to the code itself, never a blank.
- One date formatter: Jalali Tehran time on one line («۱۴۰۵/۰۹/۱۱ ۱۵:۴۳»), UTC ISO in the tooltip (OQ-318).
  Durations in Persian («۲ دقیقه و ۱۰ ثانیه»).
- Tables: header alignment equals cell alignment (text start, numbers end, tabular digits), no wrapping of dates or
  badges, horizontal scroll inside the card on narrow screens, row click opens a detail drawer (Sheet) instead of
  expanding inline. Counts shown as small columns («کل / به‌روز / بی‌تغییر / خطا») with errors in red only when > 0.
- Risky actions (Import, Freeze, Re-import, «اجرای اکنون» of a full sync, full comprehensive-analysis sync) ask in an
  `AlertDialog` saying what will happen; buttons show a spinner and stay disabled while running; the result appears as
  a success/error message next to the section.

### 3. Pages

- **نمای کلی**: health tiles on top (اجراها، در صف، قابل تکرار، بازبینی معوق، وضعیت منبع); source cards with Persian
  title, one-line purpose, status dot and «ورود به صفحه»; codes as small muted chips. The embedded fund-portfolio
  block: see OQ-320.
- **ورود آرشیو نواوران**: status card «قفل‌شده / باز» with what it means; actions as a list of labelled buttons with
  one-line descriptions (اجرای آزمایشی، ورود، اعتبارسنجی، قفل کردن، ورود دوباره); coverage tiles; run history table.
- **رابط فعلی نواوران**: status strip (اتصال API، آخرین همگام‌سازی، اجرای اکنون) and tabs «همگام‌سازی زمان‌بندی‌شده»،
  «پیشرفت داده‌ها»، «تکمیل فعالیت ماهانه»، «شاخص‌های بنیادی» instead of five stacked sections.
- **پل StockMarketDB**: banner explaining it is a temporary bridge until the direct TSETMC feed takes over; datasets
  table with freshness badge (تازه، کهنه، هرگز همگام نشده) and per-row actions; TSETMC direct feed card.
- **CyclicalWaves v2**: status as a definition grid (فعال/غیرفعال with icons); operations split into «همگام‌سازی»،
  «یک نماد» and «کاتالوگ‌ها»؛ the recent runs table as in §2 with a detail drawer for errors.
- **پایش زنده**: Persian; stream state badge (زنده، در حال اتصال، نظرسنجی دوره‌ای، خطا); stat tiles; filter field
  with label; run detail in a drawer.
- **تطبیق داده‌ها**: Persian «به‌زودی» empty state explaining what it will show.
- Guard: Persian loading and denial text.

## Not changed

Backend, API calls and their parameters, permissions, polling/stream logic, the «پرتفوی صندوق‌ها» pages
(`/admin/fund-portfolio`), `/admin/getCompanyId` page content.

## Risks

Medium: frontend only, about 2,000 lines across 9 components. Tests that query English labels
(`cyclicalwaves-v2-page.test.tsx` and others) change with the wording. Persian names for technical codes need the
owner's check (OQ-319) to avoid wrong meanings.

## Plan (for Gate B, after Gate A)

1. Shared `admin-sidebar.tsx` (extract from change 037, no visual change on `/admin`), data shell on top of it.
2. `data-ops-labels.ts` + `data-ops-ui.tsx` + date formatter, with unit tests.
3. Pages in this order: CyclicalWaves v2, رابط فعلی نواوران, پایش زنده, ورود آرشیو, پل StockMarketDB, نمای کلی,
   تطبیق داده‌ها, guard.
4. Update and add Vitest tests; browser screenshots at 1366×768, 1920×1080 and phone (mocked API).
5. BUG/OQ records, `specs/README.md`, CHANGELOG line.

Work continues in worktree `C:/Source/fc-admin-ui` on top of change 037 (it reuses its sidebar).

## Owner Decisions (2026-12-02)

The owner approved Gate A and Gate B in one reply («با پیشنهادها موافقم، گیت A و B تایید / ظاهر پرتفو هماهنگ شود»):
OQ-318 and OQ-319 as proposed; OQ-320: restyle the fund-portfolio block on «نمای کلی» to match, behaviour unchanged.

## Open Questions (answered)

- OQ-318: dates in these pages as Jalali Tehran time with UTC in the tooltip (proposal), or keep UTC?
- OQ-319: Persian names for run domains/triggers/sources (table to be confirmed by the owner); unknown codes keep the code.
- OQ-320: the «ورود اطلاعات پرتفوی صندوق» block on «نمای کلی» — leave it as it is (proposal, since fund portfolio is
  out of scope), restyle it only, or replace it with a link card to «پرتفوی صندوق‌ها»?

## Implementation

Implemented 2026-12-03 in worktree `C:/Source/fc-admin-ui` (uncommitted). Verification and deviations:
[tasks.md](tasks.md).
