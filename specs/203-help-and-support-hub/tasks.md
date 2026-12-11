# Tasks: «راهنما و پشتیبانی» hub in the account menus

Status: Gate A: Approved by Kamran on 2026-12-11 — plan proposed, Gate B not approved

## Feature Folder

`203-help-and-support-hub`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [ ] Depends On: none.
- [ ] Read `user-story.md` and the referenced code.
- [ ] No open question blocks this spec.

## Implementation Tasks

### 1. List owner
- [ ] `src/frontend/src/lib/help-hub/entries.ts`: groups «شروع کار», «آموزش بازار», «پشتیبانی»; entries with title, hint, icon key, phone/desktop link, `requires` (`practice` | `assistant` | none).
- [ ] Phone icon exports for compass, book-open-text, chart-line-up, umbrella, chart-pie-slice, headset, lifebuoy in `components/mobile/icons.ts`; desktop uses lucide equivalents.

### 2. Help assistant opening from outside its button
- [ ] Split `HelpAssistantAppBarButton` / `HelpAssistantLauncher` into a controlled sheet (`HelpAssistantSheet` phone + desktop) plus their buttons, no behaviour change.

### 3. Phone
- [ ] New route `routes/m.account.help.tsx` (FR-2) and regenerate `routeTree.gen.ts`.
- [ ] `routes/m.account.index.tsx`: three cards + one hub row (FR-1); telegram row untouched.

### 4. Desktop
- [ ] `components/app/account-menu.tsx`: replace guide/support/practice rows with `DropdownMenuSub` (FR-3); assistant item opens the desktop sheet.

### 5. Rename
- [ ] `MARKET_GUIDE_TITLE` → «نمونه پرسش‌ها و پاسخ‌ها»; check SEO/crawler output and scripts (`scripts/market-guide.browser.mjs`, `scripts/options-guide.browser.mjs`).
- [ ] Backend: `ProductGuideContent.cs` place label, `ProductGuideHelpCorpus.cs` label; regenerate `frontend-guides.generated.md` with its script.

### 6. BUG-146
- [ ] `components/app/guide-back-link.tsx` (FR-6) and use it in `/market-guide`, `/guide`, `/support`, `/options-guide`, `/hedge-guide`, `/funds-guide`.
- [ ] `specs/bugs.md` BUG-146 row (steps, expected, actual, status).

## Tests
- [ ] Vitest: phone account page (AC-1), hub page with practice/assistant on and off (AC-2), desktop sub-menu (AC-3/AC-4), GuideBackLink back vs replace (AC-6).
- [ ] Update `account-menu`, `support-channels`, `option-practice-entry-points`, `product-guide-page`, `help-assistant`, `seo`, `auth-closed-registration` tests for the new structure/title.
- [ ] Backend unit tests touching the renamed label.
- [ ] Screenshots light/dark (AC-7) attached to the PR thread.

## Definition Of Done
- [ ] Frontend (`src/frontend`): `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no error beyond `specs/test-baseline.md`.
- [ ] Backend build + affected unit tests green (run on the owner's PC via Remote Control; no .NET SDK in the cloud container).
- [ ] Acceptance criteria checked.
- [ ] `specs/README.md` index entry; `specs/bugs.md` BUG-146.
- [ ] CHANGELOG `[Unreleased]`: Changed line (help hub + new guide links + renamed title) and Fixed line (BUG-146), in Persian.
- [ ] Follow-up noted: messenger row rename after F202 PR 5.
