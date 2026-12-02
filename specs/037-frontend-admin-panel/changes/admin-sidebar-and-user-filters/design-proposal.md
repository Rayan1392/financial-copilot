# Design Proposal: Admin sidebar that fits the screen, collapsible user filters

Status: Gate A: Approved by Kamran on 2026-12-02

The owner approved the design and the plan in one reply on 2026-12-02 («با گیت B موافقم», answering the proposal
that asked for Gate A and, if the plan was accepted, Gate B at the same time).

## Problem

1. **BUG-092 — sidebar spills out on laptops.** In `src/frontend/src/components/admin/admin-page.tsx` the desktop
   sidebar is `lg:sticky lg:h-screen` and its menus are `lg:overflow-visible`. Since BUG-091 the sidebar holds up to
   8 tabs and 3 data links, each two lines high (about 64 px). On a laptop (about 768 px high) the list is taller
   than the sidebar: the dark background stops part way, and the lower items fall on the light page, where their
   light text is almost invisible (owner screenshot, 2026-12-02).
2. **User filters are hard to use.** The «مدیریت یکپارچه کاربران» form shows 13+ controls at once in a three-column
   grid, the «اعمال فیلترها» button sits in the middle of the grid, most fields have only a placeholder, and once
   applied there is no summary of which filters are active.

## Design

### Sidebar (desktop, `lg` and up)

- Three parts: brand header and account card stay fixed; only the menu between them scrolls (thin dark
  scrollbar). The dark background always covers the full height.
- One-line items (about 40 px); the description moves to the item's `title` tooltip (the welcome card already
  shows the active tab's description). Eleven items fit a 768 px screen without scrolling.
  *Implementation note (2026-12-02):* the app header above the panel takes 64 px, so on a 768 px screen the menu
  scrolls; items ended at 36 px and the panel became a one-screen layout with an inner-scrolling content column — see
  `tasks.md`, "Deviations From The Plan".
- Groups with readable headings: «کاربران و پشتیبانی» (users, user analytics, question log, user messages),
  «دسترسی و سازمان» (roles, tenants), «مالی و ممیزی» (billing, audits), «مدیریت داده» (the three data links,
  marked with an outward arrow because they open another page). Empty groups are not shown.
- Distinct icons: question log `History` (was the same as user messages), monthly production/sales `Factory`
  (was a magnifier).
- Active item: a start-side bar and a tinted background instead of the small dot; visible keyboard focus ring.
- Below `lg` the menu stays the horizontal scrolling row it is today (tabs row, then data links row).

### User filters

- An always-visible toolbar: the search field (Enter searches), a «فیلترها» button with the number of applied
  filters and a chevron (`aria-expanded`, `aria-controls`), and a «جست‌وجو» button.
- The filter panel is closed by default and opens/closes with that button. It has three labelled groups:
  «حساب» (status, acquisition source, linked account, TahlilApp external id), «تاریخ‌ها» (registered from/to,
  last login from/to) and «پرسش‌ها» (the existing usage switch and, when on, its fields). Its footer holds
  «پاک کردن فیلترها» and «اعمال فیلترها». Applying from the panel closes it.
- Applied filters show as removable chips under the toolbar, also while the panel is closed; removing one reloads
  the list from page 1. «پاک کردن همه» clears every panel filter (the search text stays).
- No change to the API request: the same query fields are sent as today.

## Not changed

- Date fields stay the browser's Gregorian date-time inputs (OQ-317 asks whether to use the Jalali day picker).
- The welcome card above every admin tab is unchanged (backlog).
- Backend, API, permissions.

## Risks

Low: frontend only, one component file and its tests. The usage-filter test opens the panel first (intended).
