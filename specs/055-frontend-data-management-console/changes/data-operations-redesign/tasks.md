# Tasks: «عملیات داده» console redesign (menu and pages, fund portfolio excluded)

Status: Gate B: Approved by Kamran on 2026-12-02

## Feature Folder

`055-frontend-data-management-console/changes/data-operations-redesign`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends on change 037 `admin-sidebar-and-user-filters` (same worktree, implemented, uncommitted).
- [x] OQ-318, OQ-319, OQ-320 answered by the owner (2026-12-02).

## Implementation Tasks

### 1. Navigation

- [x] 1.1 Shared `admin-sidebar.tsx` (frame, group heading, item classes, external mark) extracted from
      `admin-page.tsx`; `/admin` looks the same.
- [x] 1.2 `DataManagementShell` on the shared sidebar: back item, groups «منابع داده»، «ورود دستی»، «پایش», tags «موقت»
      and «به‌زودی», link to `/admin/getCompanyId`; breadcrumb bar; one-screen desktop layout; guard text in Persian.

### 2. Shared building blocks

- [x] 2.1 `data-ops-labels.ts`: run statuses, triggers, CyclicalWaves v2 scopes, sources and modes (OQ-319); Jalali
      Tehran date with UTC title (OQ-318); duration; Persian numbers.
- [x] 2.2 `data-ops-ui.tsx`: `PageHeader`, `SectionCard`, `StatTile`, `RunStatusBadge`, `DateTimeText`, `Notice`,
      `EmptyState`, `ConfirmActionButton`, `DetailSheet`.

### 3. Pages

- [x] 3.1 CyclicalWaves v2.
- [x] 3.2 رابط فعلی نواوران (tabs).
- [x] 3.3 پایش زنده.
- [x] 3.4 ورود آرشیو نواوران.
- [x] 3.5 پل StockMarketDB.
- [x] 3.6 نمای کلی, including the restyled fund-portfolio block (OQ-320, behaviour unchanged).
- [x] 3.7 تطبیق داده‌ها.

## Tests

- [x] 4.1 Unit tests for `data-ops-labels.ts`.
- [x] 4.2 Shell test (groups, active item, back link, getCompanyId link) and page tests updated for Persian labels.
- [x] 4.3 Browser screenshots (mocked API) at 1366×768, 1920×1080 and 390×844.

## Definition Of Done

- [x] In `src/frontend`: build green; typecheck adds no error beyond `specs/test-baseline.md`; ESLint clean on touched
      files; no admin/data test failure.
- [~] Acceptance criteria in `user-story.md` checked (AC-08 with the owner).
- [x] `specs/README.md` index entry; Persian line under `## [Unreleased]` in `CHANGELOG.md`.

## Verification (2026-12-03)

- Vitest `src/components/admin src/lib/copy src/routes`: 81 passed, 1 failed — `fa-terminology` with its three old
  hits in `profile-editor.tsx` and a browser fixture, the same as on clean `origin/develop`. New tests:
  `data-ops-labels.test.ts` (5), `data-management-shell.test.tsx` (3); `cyclicalwaves-v2-page.test.tsx` now has 6
  tests (Persian row, side panel, confirmation dialog).
- `tsc --noEmit`: 37 errors, equal to `specs/test-baseline.md` (the one in `data-management-guard.tsx` is listed there).
- `vite build`: green. ESLint (prettier with `endOfLine: auto`) clean on touched files; the one
  `react-refresh/only-export-components` warning in `cyclicalwaves-v2-page.tsx` was there before
  (`describeCyclicalWavesV2Error`).
- Browser (mocked API, Chrome): every page at 1366×768, 1920×1080 and 390×844 — no page errors, no sideways scroll,
  the sidebar ends at the screen bottom and the page itself does not scroll on desktop, all table headers align
  (`start`/`end`), no English heading, header or button. `/admin` rechecked: unchanged from change 037.

## Deviations

- `sidebarItemClass` lives in `admin-sidebar-styles.ts` so `admin-sidebar.tsx` exports only components (no new
  react-refresh warning).
- The confirmation component is `ActionButton` with a `confirm` option (one button type for all actions) instead of a
  separate `ConfirmActionButton`; extra shared pieces: `ToneBadge`, `OpsHead`, `DetailList`, `ErrorText`,
  `FlagValue`, `LoadingBlocks`, tab classes.
- CyclicalWaves v2 run table: the ticker sits under the scope name (one column «بخش / نماد») so the table fits a
  1366 px laptop without sideways scroll.
- Labels added beyond the first table (OQ-319): Noavaran backfill statuses (`Publishing`, `PublishFailed`,
  `NothingToEnqueue`, `CompletedWithRetryables`, …), `HungRecovered`, triggers `MissedRecovery`, `DataAdmin`,
  `Worker`, fund-portfolio parse/review statuses, triggers and mapping types, archive actions and datasets, and the
  StockMarketDB dataset names (page-local).
- Dates: the shared formatter joins date and time with a Latin comma, which bidi glued to the digits; the label
  helper isolates both parts and joins them with «،».
- Overview: the fund block's `window.prompt` for the decision JSON became a dialog with a prefilled text box and
  `window.confirm` for reprocessing became the confirm dialog — same calls, same cancel behaviour; the native file
  input is replaced by a Persian «انتخاب فایل» label; the separate amber StockMarketDB notice is folded into its
  source card («موقت»).
- `use-data-sync-activity-stream.ts`: its one English fallback error («Refresh failed.») is now Persian.
