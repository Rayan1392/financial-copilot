# Tasks: Sapio as a Telegram Mini App

Status: Gate A: Approved by Kamran on 2026-12-11 — Gate B: Approved by Kamran on 2026-12-11 (decision card «Approve plan», 19:32 UTC)

## Feature Folder

`200-telegram-mini-app`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On features done (087, 153, 176, 186, 194 are released).
- [x] Read `user-story.md`, the design proposal and the references.
- [x] OQ-495 does not block code; it blocks production rollout only.

## Implementation Tasks

### 0. Reachability probe (no production change)

- [~] 0.1 (Cloud session cannot reach sapioai.ir; earlier check 2026-12-08: prod answered from Linode, India. Final check = AC-11 in real Telegram through a VPN.) From the Linode host (Europe/Asia exit) and, if possible, a US/EU VPN exit: `curl -I` `https://sapioai.ir/`, `https://sapioai.ir/tg` (404 is fine now), `https://api.sapioai.ir/health`; record status and latency. Report to the owner (OQ-495).

### 1. Backend — PR 1 (switch off)

- [x] 1.1 Application port `ITelegramInitDataValidator` + result type (valid user id, username, first name, auth date, start param, allowsWriteToPm | failure reason).
- [x] 1.2 Infrastructure `TelegramInitDataEd25519Validator` (parsing, sorting, Ed25519 verify via `NSec`/BouncyCastle — pick the one already referenced, else BouncyCastle), options `Authentication:TelegramMiniApp` with startup validation.
- [x] 1.3 `OwnedIdentityService.SignInWithTelegramMiniAppAsync(telegramUserId)` → resolves the active link → `CreateSessionAsync(amr: telegram-mini-app)`; disabled account → existing problem.
- [x] 1.4 Role filter: `amr = telegram-mini-app` drops admin roles/permissions in `CreateAccessToken` path (login and refresh).
- [x] 1.5 `TelegramLinkService.LinkFromMiniAppAsync(actor, identity)` reusing the conflict rules and audit (refactor shared part, no behaviour change for existing flows).
- [x] 1.6 `TelegramMiniAppAuthController` with the two endpoints, rate limit, no-store, refresh cookie like `AuthController`.
- [x] 1.7 Config wiring: `docker-compose.yml` + `.env.example` `TELEGRAM_MINI_APP_ENABLED/_BOT_ID/_PUBLIC_KEY_HEX/_MAX_AGE_MINUTES`; logs + outcome counter.

### 2. Frontend — PR 2

- [x] 2.1 `lib/telegram-mini-app/` adapter: detection, lazy script load with timeout, theme, viewport/safe areas, back button, link helpers, `isTelegramMiniApp()` hook.
- [x] 2.2 `/tg` route (noindex, excluded from sitemap/robots list) + allow-listed `start_param` targets.
- [x] 2.3 «ورود به ساپیو در تلگرام» screen reusing `AuthScreen`, with preparation steps and guide link.
- [x] 2.4 Link card after password sign-in (calls the link endpoint; shows conflicts in plain Persian).
- [x] 2.5 (Deviation: the update toast stays, so Mini App users still get new versions.) Hide PWA install prompt/update toast; replace purchase/top-up buttons with the TahlilApp text inside the mini app; `/m` shell safe areas.
- [x] 2.6 `auth.ts`: `signInWithTelegram(initData)`, `linkTelegramFromMiniApp(initData)`.

### 3. Guide, help, bot — PR 3

- [x] 3.1 (Deviation: no pictures yet, text steps only; pictures → backlog. Section is gated by the switch.) `ProductGuideContent.cs`: section `telegram-mini-app`, lines in `telegram` and `credit`, email/password step; pictures (light/dark) via a script like `telegram-guide-pictures.browser.mjs` under `public/guide/telegram-mini-app/`.
- [x] 3.2 (Hints show only when `GET api/auth/v1/telegram-mini-app/status` says enabled; `/auth` inside Telegram shows the TahlilApp sign-up as plain text.) Hints in `profile-panel.tsx`, `/telegram-link` success, `/auth`.
- [~] 3.3 (Deviation: no fixed starter; the help assistant reads the gated guide section through the guide document, so typed questions are answered once the switch is on. Fixed starter → backlog.) `HelpFixedAnswers` starter «چطور ساپیو را داخل تلگرام باز کنم؟»; `npm run help-corpus`.
- [x] 3.4 (Deviation: `/start` and `/help` get one line when the switch is on; the menu button «باز کردن ساپیو» is set in BotFather, not by the gateway, so no gateway change or Linode rebuild.) Bot `/start`, `/help`, unlinked reply texts; gateway sets the menu button (`setChatMenuButton` web_app) on start when `TELEGRAM_MINI_APP_URL` is set.

### 4. Ops docs

- [x] 4.1 (Rollout order changed: no gateway step.) `docs/deployment/telegram-mini-app.md`: BotFather steps, `.env` keys, rollout order (API deploy → switch on → gateway rebuild → BotFather), rollback (switch off, remove Mini App URL).
- [x] 4.2 `specs/README.md` index row; `docs/handoff.md` switch table row.

## Tests

- [x] Unit: validator with signed fixtures (own Ed25519 test key) — valid, tampered value, reordered keys, wrong bot id, expired, future date, duplicate key, oversize, missing signature; Telegram's documented sample if available.
- [x] Unit: role filter for `telegram-mini-app` amr (login + refresh).
- [x] Integration: session endpoint (linked / unlinked / disabled / switch off); link endpoint (new / conflict both ways / idempotent).
- [x] Architecture tests stay green (port in Application, adapter in Infrastructure).
- [x] Vitest: adapter detection, `start_param` allow-list, purchase-button replacement, guide section rendering.
- [x] Browser check `scripts/telegram-mini-app.browser.mjs` with a fake `Telegram.WebApp` (AC-7, AC-8).

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] In `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no new error.
- [ ] Acceptance criteria in `user-story.md` checked (AC-10/AC-11 by the owner at rollout).
- [x] Reference docs updated.
- [x] CHANGELOG `[Unreleased]` line only after the owner turns `TELEGRAM_MINI_APP_ENABLED` on (owner confirmed Mini App + sign-in work, 2026-12-11).
- [x] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`.

Note: the planned 4 PRs became one PR (#128) on branch `claude/project-thread-21xmhe`.
