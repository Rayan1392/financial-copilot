# User Story: Sapio support channels

## Feature Folder

`192-support-channels`

## Layers / Area

Layers: frontend | backend
Area: Conversations | Telegram | cross-cutting

## Priority

P1

## Complexity

M

## Depends On

186-sapio-product-guide

## References

- `specs/192-support-channels/design-proposal.md` (approved at Gate A on 2026-12-08)
- Web: `src/frontend/src/components/app/in-app-messages.tsx`, `components/app/account-menu.tsx`,
  `routes/m.account.index.tsx`, `routes/auth.tsx`, `components/app/product-guide/product-guide-page.tsx`,
  `routes/_app.messages.tsx`, `routes/m.account.messages.tsx`
- Backend: `FinancialCopilot.Application/AI/ProductGuide/ProductGuideContent.cs`, `ProductGuideContracts.cs`
  (`ProductGuideRoutes`), `FinancialCopilot.Application/Telegram/TelegramAskableQuestions.cs` (`Catalog`)
- Related specs: `specs/186-sapio-product-guide/`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user (signed in or not, web or phone or Telegram),
I want to see every official way to reach Sapio support (in-app messages, Telegram `@SapioAI_Support`, Instagram
Direct `@sapioai.ir`) wherever I look for help,
so that I can ask a question or get help on the channel I prefer, and can tell official channels from impostors.

## Business Context

In-app support exists but is only reachable from the account menu and only when signed in. The Telegram support
account and Instagram page are not mentioned anywhere in the product, and people who cannot sign in have no path.

## Scope

- Public page `/support` «پشتیبانی و ارتباط با ما» with three channel cards, a guide link and a safety note.
- Messages page (desktop and phone): channel strip under the list; new empty state.
- Desktop account menu item and phone account row «پشتیبانی و ارتباط با ما».
- Sign-in page and landing intro (`/`): «مشکل ورود دارید؟» with Telegram and Instagram chips.
- `/guide`: support section links `/support` and names both handles; closing card «پاسخ‌تان را پیدا نکردید؟».
- Telegram `/start`, `/help`, `/ask`: one support line.
- CHANGELOG `[Unreleased]` Persian Added line.

## Out Of Scope

- Response time / working hours text (owner default: none).
- Any VPN/filtering note (owner default: none).
- Floating help button; support links inside chat answers or error cards (→ `specs/backlog.md` if wanted).
- Changes to the in-app support conversation model or staff tools.

## Functional Requirements

1. One web module `src/frontend/src/lib/support/channels.ts` owns titles, handles and URLs:
   Telegram `SapioAI_Support` → `https://t.me/SapioAI_Support`; Instagram `sapioai.ir` → DM
   `https://ig.me/m/sapioai.ir`, page `https://instagram.com/sapioai.ir`. Every surface reads it.
2. One backend constant `SupportChannels` (Application, ProductGuide) owns the same two handles for the guide
   content and the Telegram line. A unit test pins both handles and URLs.
3. `/support` works signed out. `?source=desktop|mobile` sets the back link (`/chat`, `/m/account`, else `/`).
4. «ثبت درخواست» on `/support` opens the messages page with the new-request dialog open (`?new=1` on `/messages` and
   `/m/account/messages`; the phone target is chosen like the guide does). Signed out: sign-in first with a redirect
   back to that target.
5. External links open in a new tab with `rel="noopener noreferrer"`; handles are rendered `dir="ltr"`.
6. Copy button copies `@handle` and shows a short confirmation; when the clipboard API is missing the button is hidden.
7. Messages page: the strip shows under a non-empty list; the empty «همه» state shows the headset card with the two
   chips. Staff inbox is unchanged.
8. Account menu: item after «راهنمای ساپیو» → `/support?source=desktop`. Phone account: row after «راهنمای ساپیو»
   → `/support?source=mobile`.
9. Sign-in card (both `/auth` and `/` intro): under «گذرواژه را فراموش کرده‌اید؟», «مشکل ورود دارید؟ به پشتیبانی پیام
   بدهید:» with Telegram and Instagram chips.
10. Guide: `support` section of `ProductGuideContent` links `/support` (added to `ProductGuideRoutes.Known`) and its
    steps name `@SapioAI_Support` and `@sapioai.ir`; `Version` bumped. Guide page ends with a card linking `/support`.
11. Telegram catalog message (`/start`, `/help`, `/ask`) ends with «پشتیبانی: @SapioAI_Support · اینستاگرام:
    @sapioai.ir». Runs in the API, no gateway change.

## Data / Schema

None.

## API (if any)

No new endpoint. `GET /api/ai/v1/guide` returns the updated support section text (content change only).

## AI Query Path (if any)

None new. The LLM guide answer reads the updated guide document, so «چطور با پشتیبانی تماس بگیرم؟» can name the
channels.

## UI (if any)

As in the design proposal mockups (`/mnt/project-files/support-channels/`): light and dark, desktop and phone, RTL,
targets ≥44px, brand colours only on the channel badges and buttons.

## Non-Functional Requirements

Static links only: no new outbound call, storage, switch or migration. Rollback is a revert.

## Acceptance Criteria

- [x] `/support` renders signed out with three cards, the guide link and the safety note; back link follows `source`.
- [x] Telegram, Instagram DM and Instagram page links have the exact URLs from FR-1, new tab, `noopener noreferrer`.
- [x] «ثبت درخواست» opens the new-request dialog on desktop and phone; signed out goes through sign-in first.
- [x] Messages page shows the strip (non-empty) or the new empty card; staff inbox unchanged.
- [x] Desktop account menu and phone account list show «پشتیبانی و ارتباط با ما» linking `/support`.
- [x] `/auth` and `/` sign-in card show the «مشکل ورود دارید؟» chips.
- [x] `/guide` support section links `/support` and names both handles; closing card links `/support`.
- [x] Telegram `/help` text ends with the support line (unit test).
- [x] Light and dark screenshots on desktop and phone match the approved mockups.
- [x] CHANGELOG `[Unreleased]` has a Persian Added line.

## Assumptions

- Owner approved defaults 2026-12-08: no response time, no VPN note, sign-in chips also on `/`.
- `ig.me/m/sapioai.ir` opens the Instagram Direct thread on phones; on desktop it may land on the profile. Checked
  during implementation; fallback is the page URL.
