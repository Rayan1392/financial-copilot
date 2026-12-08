# Tasks: Sapio support channels

Status: Gate A: Approved by Kamran on 2026-12-08 — plan proposed, Gate B not approved

## Feature Folder

`192-support-channels`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done (186 released in v1.66.0).
- [ ] Read `user-story.md`, the references it lists.
- [x] No open question in `specs/open-questions.md` blocks this spec.

## Implementation Tasks

### 1. Channel facts (one owner per layer)

- [ ] `src/frontend/src/lib/support/channels.ts`: handles, URLs, titles, `SUPPORT_TITLE`.
- [ ] Backend `SupportChannels` constant beside `ProductGuideContent`; unit test pinning handles and URLs.

### 2. Shared web components (`src/frontend/src/components/app/support/`)

- [ ] `ChannelBadge` (in-app / Telegram / Instagram, sizes), `HandleCopy`, `ChannelChip`.
- [ ] `SupportChannelCards` (three cards), `SupportSafetyNote`, `SupportGuideHint`.

### 3. `/support` page

- [ ] Route `routes/support.tsx` (public, `source` search param, head title), page component like the guide page.
- [ ] «ثبت درخواست» target: `/messages?new=1` or `/m/account/messages?new=1`; sign-in redirect when signed out.

### 4. Messages page

- [ ] `new` search param on both message routes opens `SupportRequestForm` (controlled `open`), then cleared.
- [ ] Channel strip under the list; new empty state for the user inbox (staff unchanged).

### 5. Entry points

- [ ] Account menu item; phone account row (Lifebuoy tile, icon exported from `components/mobile/icons.ts`).
- [ ] Sign-in card chips in `routes/auth.tsx` (covers `/auth` and `/`).
- [ ] Guide page closing card → `/support`.

### 6. Backend text

- [ ] `ProductGuideRoutes.Known` + `/support`; `support` section links and steps name both handles; bump `Version`.
- [ ] `TelegramAskableQuestionMessages.Catalog` support line; update its tests.

### 7. Release note

- [ ] CHANGELOG `[Unreleased]` Added: «راه‌های ارتباط با پشتیبانی ساپیو (پیام در ساپیو، تلگرام و دایرکت اینستاگرام)
  در صفحهٔ تازهٔ «پشتیبانی و ارتباط با ما»، منوی حساب، صفحهٔ پیام‌ها، صفحهٔ ورود و راهنما».

## Tests

- [ ] Vitest: channel links/attributes, `/support` signed-out render and back link, messages `?new=1` opens the dialog,
  empty state and strip, account menu and phone row, sign-in chips, guide closing card.
- [ ] Unit: `SupportChannels` pins, guide document contains `/support` and both handles, Telegram catalog line.
- [ ] Browser screenshots light/dark × desktop/phone of `/support`, messages, menu, sign-in (posted for review).

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] In `src/frontend`: `npm run lint`, `npm run test` and `npm run build` green; `npm run typecheck` adds no new error.
- [ ] Acceptance criteria in `user-story.md` all checked.
- [ ] `specs/README.md` index entry for 192.
- [ ] CHANGELOG `[Unreleased]` Persian line.
- [ ] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`.
