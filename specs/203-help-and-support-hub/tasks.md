# Tasks: «راهنما و پشتیبانی» hub in the account menus

Status: Gate B: Approved by Kamran on 2026-12-11

## Feature Folder

`203-help-and-support-hub`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On: none.
- [x] Read `user-story.md` and the referenced code.
- [x] No open question blocks this spec.

## Implementation Tasks

### 1. List owner
- [x] `src/frontend/src/lib/help-hub/entries.ts`: groups «شروع کار», «آموزش بازار», «پشتیبانی»; entries with title, hint, icon key, phone/desktop link, `requires` (`practice` | `assistant` | none).
- [x] Phone icon exports for compass, book-open-text, chart-line-up, umbrella, chart-pie-slice, headset, lifebuoy in `components/mobile/icons.ts`; desktop uses lucide equivalents.

### 2. Help assistant opening from outside its button
- [x] Split `HelpAssistantAppBarButton` / `HelpAssistantLauncher` into a controlled sheet (`HelpAssistantSheet` phone + desktop) plus their buttons, no behaviour change.

### 3. Phone
- [x] New route `routes/m.account.help.tsx` (FR-2) and regenerate `routeTree.gen.ts`.
- [x] `routes/m.account.index.tsx`: three cards + one hub row (FR-1); telegram row untouched.

### 4. Desktop
- [x] `components/app/account-menu.tsx`: replace guide/support/practice rows with `DropdownMenuSub` (FR-3); assistant item opens the desktop sheet.

### 5. Rename
- [x] `MARKET_GUIDE_TITLE` → «نمونه پرسش‌ها و پاسخ‌ها»; check SEO/crawler output and scripts (`scripts/market-guide.browser.mjs`, `scripts/options-guide.browser.mjs`).
- [x] Backend: `ProductGuideContent.cs` place label, `ProductGuideHelpCorpus.cs` label; regenerate `frontend-guides.generated.md` with its script.

### 6. BUG-146
- [x] `components/app/guide-back-link.tsx` (FR-6) used in `/market-guide`, `/guide`, `/support`. `/options-guide`, `/hedge-guide`, `/funds-guide` already went back through history (verified), so they keep their own links (they share their click helper with in-page anchors).
- [x] `specs/bugs.md` BUG-146 row (steps, expected, actual, status).

## Tests
- [x] Vitest: phone account page (AC-1), hub page with practice/assistant on and off (AC-2), desktop sub-menu (AC-3/AC-4), GuideBackLink back vs replace (AC-6).
- [x] Update `account-menu`, `support-channels`, `option-practice-entry-points`, `product-guide-page`, `help-assistant`, `seo`, `auth-closed-registration` tests for the new structure/title.
- [~] Backend unit tests touching the renamed label: none asserts these labels (`HelpAssistant194Tests` checks route keys only). Backend not built here (no .NET SDK in the cloud container); the change is two string literals plus the regenerated corpus file.
- [x] Screenshots light/dark (AC-7) attached to the PR thread.

## Definition Of Done
- [x] Frontend (`src/frontend`): `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no error beyond `specs/test-baseline.md`.
- [~] Backend build + affected unit tests green (run on the owner's PC via Remote Control; no .NET SDK in the cloud container).
- [x] Acceptance criteria checked.
- [x] `specs/README.md` index entry; `specs/bugs.md` BUG-146.
- [x] CHANGELOG `[Unreleased]`: Changed line (help hub + new guide links + renamed title) and Fixed line (BUG-146), in Persian.
- [x] Follow-up noted: messenger row rename after F202 PR 5.

## Verification notes (2026-12-11)

- Vitest: 1660 passed, 4 failed; the same 4 fail on unmodified develop (`markdown-message`, `monthly-product-trend-chart`, `fa-terminology`, CHANGELOG glossary on an older line), plus the 3 quarterly browser scripts (BUG-027). New `help-hub.test.tsx` (5 tests) proves the loop is gone.
- ESLint/Prettier clean on changed files; `tsc --noEmit` 37 errors = baseline; `npm run build` green.
- Real dev server + mock API (Playwright): guide → «بازگشت به ساپیو» → `/m/account/help` → back → `/m/account` → back → `/m`. Screenshots in `screens/`.
- `scripts/market-guide.browser.mjs` now reaches the guide through the hub row.
- Follow-up: messenger row → «اتصال به پیام‌رسان‌ها» `/messengers` after Feature 202 PR 5.

## Follow-up: messenger row (2026-12-12)

- [x] Feature 202 PR 138 merged (`/messengers`, `/telegram-link` redirects). Account-menu row on phone and desktop renamed «اتصال تلگرام» → «اتصال به پیام‌رسان‌ها», target `/messengers`, no switch; neutral messengers icon (phone ChatsCircle, desktop MessagesSquare).
- [x] `MESSENGERS_TITLE` moved to `src/frontend/src/lib/messengers/wording.ts` (one owner for the page and the menu row).
- [x] No CHANGELOG line here: it belongs to Feature 202's held Bale line, shipped when Bale is switched on.
- [x] Vitest 1681 passed; same 4 baseline failures; tsc 37 = baseline.
