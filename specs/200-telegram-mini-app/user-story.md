# User Story: Sapio as a Telegram Mini App

## Feature Folder

`200-telegram-mini-app`

## Layers / Area

Layers: backend | frontend | telegram-gateway | ops
Area: Authentication | Telegram | cross-cutting

## Priority

P1

## Complexity

L

## Depends On

087-telegram-account-linking-and-channel-identity, 153-mobile-pwa-workspace, 176-native-android-app (owned identity, email/password enrollment), 186-sapio-product-guide, 194-help-assistant

## References

- `specs/200-telegram-mini-app/design-proposal.md` (approved at Gate A, 2026-12-11)
- Telegram Mini Apps: https://core.telegram.org/bots/webapps (initData, third-party Ed25519 validation, theme, viewport, BackButton, openLink)
- Code: `OwnedIdentityService` (`CreateSessionAsync`, `amr` claim, refresh keeps `AuthenticationMethod`), `AuthController`, `TelegramLinkService` (`ResolveActorAsync`, link conflict rules), `AuthDbContext.TelegramAccountLinks`, `ProductGuideContent.cs`, `HelpFixedAnswers.cs`, `profile-panel.tsx`, `routes/auth.tsx`, `routes/_app.telegram-link.tsx`, `lib/pwa/*`
- Ops: `docs/deployment/deploy-develop-to-vps.md` (gateway), `docker-compose.yml`, `.env.example`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user who lives in Telegram,
I want to open Sapio inside Telegram from the bot and be signed in,
so that I can use the whole app without TahlilApp or a separate browser.

## Business Context

Sessions come from TahlilApp launch today, which cannot run in Telegram. Many users already linked their Telegram
account to Sapio for the bot. The mini app reuses that link for sign-in, and email + password (already in the
product) covers everyone else.

## Scope

- Telegram initData validation (Ed25519 third-party signature, no bot token on the Iran host).
- Sign-in from initData for linked accounts; one-tap link from the mini app after an email/password sign-in.
- `/tg` entry route; Telegram adapter (theme, viewport, safe areas, back button, links, no PWA install prompt).
- Hiding purchase/top-up buttons inside the mini app (plain text instead).
- Onboarding/guide/help/bot texts; BotFather + `.env` ops doc.
- Reachability probe from foreign exits before any production rollout.

## Out Of Scope

- Telegram Stars payments; Telegram-only account creation; mobile-number sign-in (OQ-496: not now);
  mini-app push notifications; a separate mini-app design.

## Functional Requirements

1. `POST /api/auth/v1/telegram-mini-app/session` validates initData and, when the Telegram user has an active link,
   issues the normal owned-identity session (access token + `financial_copilot_refresh` cookie) with
   `amr = telegram-mini-app`.
2. Validation: Ed25519 `signature` against `Authentication:TelegramMiniApp:PublicKeyHex` over
   `"{BotId}:WebAppData\n"` + alphabetically sorted `key=value` lines without `hash` and `signature`; `auth_date`
   within `MaxInitDataAgeMinutes` (60, OQ-499) and not more than 2 min in the future; input ≤ 4096 bytes; duplicate
   keys, missing `user.id` or bad base64url → invalid.
3. Outcomes: ok → 200 session; not linked → 404 `telegram-not-linked`; invalid/expired → 401 `telegram-init-data-invalid`;
   switch off → 404; disabled/locked account → same problem as password sign-in.
4. Sessions with `amr = telegram-mini-app` carry no admin roles/permissions, also after refresh (OQ-497). Password
   sign-in inside the mini app keeps normal roles.
5. `POST /api/auth/v1/telegram-mini-app/link` (signed-in, `TelegramLinkManageSelf`) links the initData Telegram user
   to the current account with the existing conflict rules (Telegram id linked elsewhere → `telegram-already-linked`;
   account linked to another Telegram id → `account-already-linked`; same pair → ok, idempotent). Chat id = user id
   (private chat). An audit row is written as for other links.
6. `/tg`: in Telegram, signed in → `/m` or the allow-listed `start_param` target; not signed in → try (1); not linked →
   «ورود به ساپیو در تلگرام» screen (email/password form + how to prepare an account); after a password sign-in →
   «این تلگرام را به حساب ساپیو وصل کنم؟» card.
7. Telegram adapter active only inside Telegram: script `telegram-web-app.js` loaded only then (4 s timeout; hash
   initData fallback); `ready()`, `expand()`, `disableVerticalSwipes()`; Sapio light/dark from `colorScheme`; header and
   background colors from Sapio tokens; safe-area insets on the `/m` shell; composer pinned to the stable viewport
   height; `BackButton` follows router history; external links via `openLink`, `t.me` via `openTelegramLink`; PWA
   install prompt and update toast hidden.
8. Inside the mini app every purchase/top-up button/link is replaced by «خرید اشتراک و اعتبار از طریق تحلیل‌اپ
   انجام می‌شود» (plain text, OQ-498).
9. Guide/help/bot texts per design §5.4 and §5.3, including the bot menu button «باز کردن ساپیو» (OQ-501).
10. Outside Telegram the site behaves exactly as today.

## Data / Schema

No migration. `RefreshTokenRow.AuthenticationMethod` (existing string) holds `telegram-mini-app`;
`TelegramAccountLinkRow` and its audit rows are reused.

## API

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| POST | `/api/auth/v1/telegram-mini-app/session` | `{ initData }` | session (as `/login`) + refresh cookie | anonymous, `PublicAuthentication` rate limit, no-store |
| POST | `/api/auth/v1/telegram-mini-app/link` | `{ initData }` | `{ telegramUsername, linkedAt }` | signed-in, `TelegramLinkManageSelf` |

## AI Query Path

None.

## UI

- `/tg` (noindex, not in sitemap) and «ورود به ساپیو در تلگرام» screen; link card.
- Guide section `telegram-mini-app` «ساپیو داخل تلگرام (مینی‌اپ)» with light/dark pictures; one line in `telegram`,
  `credit`; email/password step.
- Hints in «پروفایل حساب», `/telegram-link` (after linking), `/auth`.
- Bot: `/start`, `/help`, unlinked reply mention the mini app; menu button set by the gateway on start when
  `TELEGRAM_MINI_APP_URL` is configured.

## Non-Functional Requirements

- No bot token on the Iran host; Telegram public key and bot id in config, validated at startup when the switch is on
  (fail fast with a clear log line).
- Raw initData never logged; Telegram user id hashed in logs; outcome counter per result.
- Constant-time signature check (library Ed25519 verify); validator is pure and unit-tested.
- The Telegram script never blocks the normal web app.

## Acceptance Criteria

- [ ] AC-1 Valid initData of a linked user → session; `/api/auth/v1/me` shows that user; `amr` = `telegram-mini-app`.
- [ ] AC-2 Tampered field, wrong bot id, wrong key, expired `auth_date`, oversize input → 401, no session.
- [ ] AC-3 Unlinked Telegram user → 404 `telegram-not-linked`, no user data in the response.
- [ ] AC-4 Admin account via initData → no admin permissions in the token, also after refresh; same account via password → admin.
- [ ] AC-5 Link endpoint: new link ok; conflicts as FR-5; repeat is idempotent; audit row written.
- [ ] AC-6 Switch off → both endpoints 404; `/tg` shows the password screen.
- [ ] AC-7 In a fake `Telegram.WebApp` (Playwright): `/tg` signs in and lands on `/m`; dark scheme follows Telegram; back button works; no install prompt; purchase buttons replaced by the text.
- [ ] AC-8 Outside Telegram: `telegram-web-app.js` is never requested; existing browser checks still pass.
- [ ] AC-9 `/guide` shows the new section with pictures; help corpus regenerated and its staleness test green.
- [ ] AC-10 Reachability probe result reported to the owner before rollout (OQ-495).
- [ ] AC-11 Owner check in real Telegram (Android, iOS or Desktop): linked account signs in with no input.

## Assumptions

- The production bot id is 8405781191 (`@financialcopilot_bot`); confirmed at rollout from BotFather.
- For a private chat the chat id equals the user id; alerts still need the user to have started the bot
  (`allows_write_to_pm`); the link card says so when Telegram reports it false.
- Telegram's documented Ed25519 public key (production) stays as published; it is config, not code.
