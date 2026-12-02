# Tasks: Admin sidebar that fits the screen, collapsible user filters

Status: Gate B: Approved by Kamran on 2026-12-02

## Feature Folder

`037-frontend-admin-panel/changes/admin-sidebar-and-user-filters`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done (none).
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-317 is out of scope).

## Implementation Tasks

### 0. Setup

- [x] 0.1 Work in a separate worktree on `origin/develop` (local `develop` has another session's uncommitted files
      that overlap the incoming commits). Branch `change/037-admin-sidebar-and-user-filters`.
- [x] 0.2 Record BUG-092 in `specs/bugs.md`, OQ-317 in `specs/open-questions.md`, the welcome card in
      `specs/backlog.md`.

### 1. Sidebar

- [x] 1.1 Three-part desktop sidebar: fixed header and account card, scrolling menu between them.
- [x] 1.2 Group the tabs and data links; one-line items with tooltips; active bar; focus ring; new icons.

### 2. User filters

- [x] 2.1 Toolbar: search field, «فیلترها» toggle with applied count, «جست‌وجو».
- [x] 2.2 Collapsible panel (closed by default) with labelled groups and footer actions; applying closes it.
- [x] 2.3 Active filter chips with remove and «پاک کردن همه»; request fields unchanged.

## Tests

- [x] 3.1 New `admin-sidebar-and-user-filters.test.tsx`: sidebar groups and scroll container; panel closed by
      default and toggles; chip count, chip removal and clear-all requests.
- [x] 3.2 Update the usage-filter test in `ai-conversation-logs-panel.test.tsx` to open the panel first.

## Definition Of Done

- [x] In `src/frontend`: `npm run build` green; `npm run typecheck` 37 errors (= `specs/test-baseline.md`, none in touched
      files); ESLint (Prettier `endOfLine: auto`) clean on every touched file. `npm run lint` over the whole tree fails
      in this CRLF worktree on line endings only (92,751 "Delete ␍"), as for any CRLF checkout.
- [x] `npm run test`: every admin test green (12 files, 71 tests incl. 7 new). Failures outside this change, all also
      failing on clean `origin/develop` 2026-12-02: `fa-terminology` (profile-editor «رمز عبور» ×2,
      grounded-answer fixture «جستجو»), `markdown-message` (16-row quarterly table), `monthly-product-trend-chart`
      (failed message once), and the three `scripts/quarterly-*.browser.test.mjs` suites that Vitest picks up.
- [x] Browser check (Vite dev server, mocked API) at 1366×768, 1280×600, 1920×1080 and 390×844: sidebar bottom = viewport
      bottom, no item outside the sidebar, page itself does not scroll on desktop, no page errors.
- [x] Acceptance criteria AC-01..AC-06 checked; AC-07 with the owner.
- [x] `specs/README.md` index entry; a Persian line under `## [Unreleased]` in `CHANGELOG.md`.

## Deviations From The Plan

- `src/frontend/src/routes/admin.tsx` also changed: the app header «ساپیو» (64 px, not sticky) sits above the admin
  panel and the route wrapper's `overflow-x-hidden` made the sidebar's `sticky` inert, so a one-viewport sidebar still
  ran 64 px off screen. On `lg` the route is now a one-screen column (header + panel); the sidebar fills the panel's
  height and the content column scrolls inside. Three old Prettier errors in that file were fixed while there.
- With the app header above it, eleven items do not all fit a 768 px screen: the sidebar menu scrolls on laptops
  (fits without scrolling at 1080 px). Items are 36 px, the sidebar 280 px wide (264 px cut off the longest data
  link next to its outward mark).
- «تحلیل‌اپ» instead of «TahlilApp» in the new filter chips and in the source/linked-account options
  (`docs/ui-copy-glossary-fa.md`; the terminology test requires it inside Persian text).
- The old usage-filter test block in `ai-conversation-logs-panel.test.tsx` was reformatted by Prettier.
