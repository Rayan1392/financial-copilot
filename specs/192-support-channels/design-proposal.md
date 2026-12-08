# Design proposal — Feature 192: Sapio support channels

Status: Approved (Gate A) by Kamran on 2026-12-08, as proposed with the default answers to OQ-a..c

## Feature Folder   `192-support-channels`
## Layers / Area    frontend, backend · Conversations (support messages), Telegram, cross-cutting
## Priority         P1
## Complexity       M
## Depends On       186-sapio-product-guide (done)
## References       src/frontend/src/components/app/in-app-messages.tsx, components/app/account-menu.tsx,
                    routes/m.account.index.tsx, routes/auth.tsx, components/app/product-guide/product-guide-page.tsx,
                    src/backend/FinancialCopilot.Application/AI/ProductGuide/ProductGuideContent.cs,
                    src/backend/FinancialCopilot.Infrastructure/Authentication/TelegramAiAssistantAdapter.cs

## Owner request (2026-12-08)

Users can ask questions and get help through three channels: the in-app messages section, the Telegram support
account `@SapioAI_Support`, and the Instagram page `@sapioai.ir` (Direct). Add these to Sapio with professional UI/UX.

## Discovery

- In-app support already exists: `/messages` (desktop) and `/m/account/messages` (phone), with «درخواست جدید»
  (subject + body → support conversation, staff answers, unread badge). It is reachable only from the account menu.
- No page, menu entry or footer mentions Telegram support or Instagram. `TelegramIcon` (Phosphor) exists;
  `InstagramLogo` and `ChatsCircle`, `Lifebuoy` are in the installed `@phosphor-icons/react`.
- The guide (F186) has a «پیام‌ها و پشتیبانی» section (backend `ProductGuideContent.cs`) that names only `/messages`;
  the LLM guide answer and Telegram `/start` `/help` read the same content.
- The sign-in page has no help path for people who cannot sign in (they cannot use in-app messages).

## Proposed design

One owner for the channel facts: `src/frontend/src/lib/support/channels.ts` (handle, URL, labels) on the web and one
`SupportChannels` constant beside `ProductGuideContent` on the backend (guide page text, LLM guide answer, Telegram
`/help`). Both are pinned by a test asserting the two handles, so a typo fails CI.

1. **New public page `/support` «پشتیبانی و ارتباط با ما»** (works signed out, like `/guide`; `?source=mobile|desktop`
   for the back link). Three channel cards:
   - «پیام در ساپیو» — badge «پیشنهاد ما», emerald; CTA «ثبت درخواست» opens messages with the new-request dialog open
     (signed out → sign-in first, then back).
   - «تلگرام پشتیبانی» — `@SapioAI_Support` with copy button; CTA «پیام در تلگرام» → `https://t.me/SapioAI_Support`.
   - «دایرکت اینستاگرام» — `@sapioai.ir` with copy button; CTA «ارسال دایرکت» → `https://ig.me/m/sapioai.ir`
     (opens the DM thread), secondary link «دیدن صفحه» → `https://instagram.com/sapioai.ir`.
   Below: a «شاید پاسختان در راهنمای ساپیو باشد» link to `/guide`, and a safety note: only these three are official;
   Sapio support never asks for password, verification code or card details (anti-impersonation).
   Three columns on desktop, stacked on phone; brand colours only on the badge and CTA so both themes stay calm.
2. **Messages page** (desktop + phone): under the list a quiet strip «یا در شبکه‌های اجتماعی بپرسید:» with the two
   handle chips; the empty state becomes a headset illustration, «از تیم پشتیبانی ساپیو بپرسید», and the chips.
3. **Desktop account menu**: new item «پشتیبانی و ارتباط با ما» (headset icon) after «راهنمای ساپیو».
4. **Phone account list**: new row «پشتیبانی و ارتباط با ما» (lifebuoy tile) after «راهنمای ساپیو».
5. **Sign-in page**: under «گذرواژه را فراموش کرده‌اید؟», «مشکل ورود دارید؟ به پشتیبانی پیام بدهید:» with Telegram and
   Instagram chips (in-app messages need a signed-in user).
6. **Guide**: the «پیام‌ها و پشتیبانی» section links `/support` and lists the two handles; a closing card on `/guide`
   «پاسخ‌تان را پیدا نکردید؟» → `/support`. The LLM guide answer then answers «چطور با پشتیبانی تماس بگیرم؟» correctly.
7. **Telegram bot**: one line in `/start` and `/help`: «پشتیبانی: @SapioAI_Support · اینستاگرام: @sapioai.ir».
   This is in the API (`TelegramAiAssistantAdapter`), so no gateway redeploy.

External links open in a new tab with `rel="noopener noreferrer"`; handles are shown `dir="ltr"`; all targets ≥44px;
copy button announces «شناسه رونوشت شد» via the existing toast. No backend storage, no migration, no switch needed
(static links); rollback is a revert.

## Mockups (prototype with the real theme tokens and fonts)

`/mnt/project-files/support-channels/`: support-{dark,light}-{desktop,mobile}.png, messages-light-desktop.png,
messages-empty-dark-mobile.png, menu-{dark,light}-desktop.png, m-account-{light,dark}-mobile.png, auth-light-mobile.png.

## Alternatives considered

- Floating help button on every screen: rejected — competes with the chat composer and the phone tab bar.
- Only a dialog from the account menu: rejected — not shareable, not reachable signed out, not linkable from Telegram.

## Open questions for the owner

- OQ-a: Should the page state a response time or working hours (e.g. «پاسخ معمولاً تا چند ساعت»)? Default: none.
- OQ-b: Should the Telegram/Instagram cards note they may need a VPN in Iran, steering people to in-app first? Default:
  no mention; in-app is marked «پیشنهاد ما».
- OQ-c: Footer of the sign-in page also on the landing intro (`/`)? Default: yes, same card.

## Risks

- `ig.me/m/<user>` opens the DM on phones with the app; on desktop it lands on the profile/sign-in. Verified at
  implementation; fallback is the profile URL.
- CHANGELOG: one Persian Added line under [Unreleased].
