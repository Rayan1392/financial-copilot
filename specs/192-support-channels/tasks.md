# Tasks: Sapio support channels

Status: Gate A: Approved by Kamran on 2026-12-08 — Gate B: Approved by Kamran on 2026-12-08

## Feature Folder

`192-support-channels`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done (186 released in v1.66.0).
- [x] Read `user-story.md`, the references it lists.
- [x] No open question in `specs/open-questions.md` blocks this spec.

## Implementation Tasks

### 1. Channel facts (one owner per layer)

- [x] `src/frontend/src/lib/support/channels.ts`: handles, URLs, titles, `SUPPORT_TITLE`.
- [x] Backend `SupportChannels` constant beside `ProductGuideContent`; unit test pinning handles and URLs.

### 2. Shared web components (`src/frontend/src/components/app/support/`)

- [x] `ChannelBadge` (in-app / Telegram / Instagram, sizes), `HandleCopy`, `ChannelChip`.
- [x] `SupportChannelCards` (three cards), `SupportSafetyNote`, `SupportGuideHint`.

### 3. `/support` page

- [x] Route `routes/support.tsx` (public, `source` search param, head title), page component like the guide page.
- [x] «ثبت درخواست» target: `/messages?new=1` or `/m/account/messages?new=1`; sign-in redirect when signed out.

### 4. Messages page

- [x] `new` search param on both message routes opens `SupportRequestForm` (controlled `open`), then cleared.
- [x] Channel strip under the list; new empty state for the user inbox (staff unchanged).

### 5. Entry points

- [x] Account menu item; phone account row (Lifebuoy tile, icon exported from `components/mobile/icons.ts`).
- [x] Sign-in card chips in `routes/auth.tsx` (covers `/auth` and `/`).
- [x] Guide page closing card → `/support`.

### 6. Backend text

- [x] `ProductGuideRoutes.Known` + `/support`; `support` section links and steps name both handles; bump `Version`.
- [x] `TelegramAskableQuestionMessages.Catalog` support line; update its tests.

### 7. Release note

- [x] CHANGELOG `[Unreleased]` Added: «راه‌های ارتباط با پشتیبانی ساپیو (پیام در ساپیو، تلگرام و دایرکت اینستاگرام)
  در صفحهٔ تازهٔ «پشتیبانی و ارتباط با ما»، منوی حساب، صفحهٔ پیام‌ها، صفحهٔ ورود و راهنما».

## Tests

- [x] Vitest: channel links/attributes, `/support` signed-out render and back link, messages `?new=1` opens the dialog,
  empty state and strip, account menu and phone row, sign-in chips, guide closing card.
- [x] Unit: `SupportChannels` pins, guide document contains `/support` and both handles, Telegram catalog line.
- [x] Browser screenshots light/dark × desktop/phone of `/support`, messages, menu, sign-in (posted for review).

## Definition Of Done

- [~] `dotnet test` — UnitTests project run (7,403 tests): 4 failures, all also failing on clean develop 9299e64 (Feature141DeveloperUat ×2, TelegramAssistantResponseRenderer089 ×2, env-only). Integration tests not run here (no backend change touches them beyond guide text).
- [x] In `src/frontend`: `npm run lint`, `npm run test` and `npm run build` green; `npm run typecheck` adds no new error.
- [x] Acceptance criteria in `user-story.md` all checked.
- [x] `specs/README.md` index entry for 192.
- [x] CHANGELOG `[Unreleased]` Persian line.
- [x] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`.
