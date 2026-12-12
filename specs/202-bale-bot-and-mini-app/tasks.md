# Tasks: Sapio on Bale (bot @SapioBot + Mini App)

Status: Gate A: Approved by Kamran on 2026-12-11 (decision card «Approve with recommendations», 21:03 UTC) — Gate B: Approved by Kamran on 2026-12-11 (decision card «Approve plan», 21:09 UTC; five PRs)

## Feature Folder

`202-bale-bot-and-mini-app`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On features done (088, 183, 191, 200 are on develop/released).
- [x] Read `user-story.md`, the design proposal and the references.
- [x] OQ-502 (channel username) blocks only the gift rollout, not code.

## Implementation Tasks

### 0. Probes (no production change)

- [ ] 0.1 (Moved to rollout: run with the deployed gateway and its logs, so the token never leaves the server.) With the owner's Bale token on the owner's PC (Remote Control, token never in chat): `getMe`, `getUpdates`, `sendMessage` with ` *bold* `, `_x_`, `[l](u)` and a symbol with `_`; record how Bale renders them.
- [ ] 0.2 (Moved to rollout; the deep link is shown only behind `Bale:AccountLinking:DeepLinkEnabled`, code always.) Deep link: owner opens `https://ble.ir/SapioBot?start=link_probe`; record whether the bot receives `/start link_probe`.
- [ ] 0.3 From the Iran prod server: `curl -sS -m 10 https://tapi.bale.ai/` reachability (owner or RC).

### 1. PR 1 — Platform model, migration, gateway, Bale text format (switches off)

- [x] 1.1 (PR 1: Domain `MessengerPlatform` + storage/key/Persian name. PR 2: each messenger has its own service instance (Telegram = ordinary registration, Bale = keyed), reached through `IMessengerServices<T>`, so contracts did not need a platform field; notification recipient → PR 3.) Domain `MessengerPlatform` value object; Application contracts carry it (`TelegramAssistantUpdate`, link, membership, gift, notification recipient). Missing = Telegram.
- [x] 1.2 Migrations `Feature202MessengerPlatform` (Auth) and `Feature202GiftPlatform` (Billing): column + index changes per user-story "Data / Schema"; `has-pending-model-changes` clean.
- [x] 1.3 (Done in PR 2; admin user filter/links also tell `bale` from `telegram`. Moved to PR 2: the API routes Bale updates only from PR 2, so no Bale row exists before.) Repositories/queries filter by platform (links, tokens, bindings, processed updates, membership, gift grants).
- [x] 1.4 (Also: Bale channel posts ignored; fixed gateway texts name «بله»/«بازو»; API route segment `api/v1/{telegram|bale}`, so each gateway's API key is limited to its own segment; plain HTTP allowed to a single-label compose host.) Gateway: `Platform` + `BotApiBaseUrl` settings and validation; Bale skips `allowed_updates`/`parse_mode`; tolerant `deleteWebhook`; `platform` in API posts; HttpClient name per platform with logging off.
- [x] 1.5 (PR 2: keyed Bale `ITelegramGatewayClient` built from `Bale:Gateway` instead of a factory type; `MessengerAvailability` from `Bale:Enabled`; compose `BALE_*` API env.) API: `IMessengerGatewayClientFactory`, `Bale:Gateway` options (BaseUrl, ServiceId/Secret, timeout), `Bale:Enabled` switch.
- [~] 1.6 (PR 1: pure `BaleMarkdown` converter + tests. PR 2: the Bale assistant converts every reply and caption after rendering, so Telegram output is untouched. Notifications → PR 3.) `MessengerTextFormat` strategy (`TelegramMarkdownV2` = today, `BaleMarkdown`), used by the assistant renderer, picture captions and notification texts; Telegram output byte-identical (golden test).
- [x] 1.7 (Own image name `financial-copilot-bale-gateway`, state `/opt/sapio/financial-copilot/bale-gateway`.) `docker-compose.yml` service `bale-gateway` + `.env.example` (`BALE_*`); `prod-deploy.sh` optional service gated by `BALE_GATEWAY_ENABLED=true`.

### 2. PR 2 — Bale bot behaviour

- [x] 2.1 (Same adapter and gateway `setMyCommands` menu; fixed texts name «بله»/«بازو»; the Telegram Mini App line is not shown on Bale.) Commands `/ask`, `/credits`, `/help`, `/start` on Bale (`setMyCommands` on start).
- [x] 2.2 (8-character code from `ABCDEFGHJKLMNPQRSTUVWXYZ23456789`, case-insensitive, letters + digits; web page shows it, button opens https://ble.ir/SapioBot; Bale-first link page gets `&messenger=bale`.) Linking per platform: challenge with code (+ deep link if 0.2 passed), bot accepts `/start <code>` and bare code, web confirm, unlink, audit.
- [x] 2.3 (Gift history = this account on any messenger or this messenger user on any account; Bale ledger key `bale-channel-gift:…`; Bale revalidation rows wait while Bale is off. The AI-billing gift hook stays Telegram's; Bale members get the gift through `/credits` and revalidation.) `/credits` + daily free allowance + channel gift per account across messengers (`Bale:Membership:RequiredChannelId`), membership revalidation per platform.
- [x] 2.4 (Pictures go through the same gateway `sendPhoto`; their captions are converted like texts. Caption length on Bale is checked in the rollout probe.) Answer pictures (photo/document) through the Bale gateway; caption limits.

### 3. PR 3 — Notifications per messenger

- [x] 3.1 (Column `NotificationsEnabled` on `auth_telegram_account_links`, migration `Feature202MessengerNotifications`, existing rows on. Also: unlinking one messenger turns alerts on for the remaining one when none is on, so unlinking never silently stops all alerts.) Per-messenger notification preference (table or link column, see user-story) + defaults (first linked on, second off).
- [x] 3.2 (Part keys `NOTIFY:<id>:PART:<n>` unchanged for Telegram, `NOTIFY:<id>:BALE:PART:<n>` for Bale; a transient failure retries the intent and skips parts already delivered; a permanent failure dead-letters only when no messenger received it; Bale texts through `BaleMarkdown.FromPlain`; monthly-alert audience "linked" = any messenger with alerts on.) Dispatcher sends to each enabled linked messenger through its transport; suppression reasons per platform; tests for both, one, none.
- [x] 3.3 (`MessengersController`; Bale listed only while on; PUT answers 404 for a messenger that is not linked or is off.) `GET api/v1/messengers/me`, `PUT api/v1/messengers/{platform}/notifications`.

### 4. PR 4 — Bale Mini App

- [x] 4.1 (Kept the interface name `ITelegramInitDataValidator`; Bale's validator is a keyed instance like the other Bale services, so no rename. Switch `BALE_MINI_APP_ENABLED` and `Bale:Enabled` both needed.) `BaleInitDataValidator` (HMAC-SHA256, constant time, age/length limits) behind the renamed `IMiniAppInitDataValidator`; options `Authentication:BaleMiniApp` (`Enabled`, bot token from `BALE_BOT_TOKEN`, max age 60).
- [x] 4.2 (Route `api/auth/v1/{telegram|bale}-mini-app`; error types `bale-not-linked`, `bale-init-data-invalid`, `bale-link-conflict`; login provider code `bale-mini-app`.) Mini App controller parameterised by platform → `api/auth/v1/bale-mini-app/*`; amr `bale-mini-app` drops admin roles (login + refresh).
- [x] 4.3 (`lib/messenger-mini-app/bale-mini-app.ts` + `messenger-mini-app.ts`; shared screens in `components/app/messenger-mini-app-entry.tsx`; Bale's script loads only on `/bale` or after a Bale launch; the Telegram bridge also serves Bale.) Frontend `lib/messenger-mini-app/` adapter for `Bale.WebApp` beside Telegram; `/bale` route (noindex) sharing `/tg` screens; purchase buttons hidden; outdated-client notice.

### 5. PR 5 — UI, guide, help, docs

- [x] 5.1 (Account menu rows and `/m/account` are the F203 menu thread's files: it renames «اتصال تلگرام» → «اتصال به پیام‌رسان‌ها» → `/messengers` after this PR merges. Alerts switch per messenger shown when both are linked; the Bale-first confirmation page `/telegram/link/confirm?messenger=bale` uses Bale's routes.) `/messengers` page with Telegram and Bale cards + toggles; `/telegram-link` redirect; account menu, `/m/account`, alert hints.
- [x] 5.2 (Guide sections `bale` and `bale-mini-app` behind the Bale switches; Telegram section points at `/messengers`; fixed help answer updated; `SupportChannels` unchanged because Sapio has no Bale support account; the Bale bot `/help` already names «بله» since PR 2; the generated corpus had no change.) `/guide` section «اتصال به پیام‌رسان‌ها» (Telegram + Bale), `/support`, `SupportChannels`, bot `/help`, help corpus + fixed answers; regenerate `frontend-guides.generated.md`.
- [x] 5.3 Docs: `docs/deployment/bale.md` (BotFather on Bale: Mini App URL `https://sapioai.ir/bale`, menu «باز کردن ساپیو», bot admin in the channel, `.env`, rollback), `docs/handoff.md` switches table, `specs/README.md` index.

## Tests

- [ ] Unit: `BaleMarkdown` (golden per answer card, dangerous characters), `BaleInitDataValidator` (valid vector, tampered, expired, future, oversized), gateway settings validation, platform defaulting, gift-per-account policy, notification fan-out.
- [ ] Integration (PostgreSQL): migration on existing Telegram rows; link/unlink for both platforms on one account; same numeric user id on both platforms does not collide; processed-update idempotency per platform.
- [ ] Architecture tests unchanged and green.
- [ ] Frontend (Vitest): `/messengers` cards and toggles, redirect, Bale adapter detection/timeout, `/bale` sign-in states.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] `dotnet ef migrations has-pending-model-changes` clean for AuthDbContext and BillingDbContext.
- [ ] In `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no error beyond the baseline.
- [ ] Acceptance criteria AC-1..AC-10 checked; AC-11 by the owner after rollout.
- [ ] Docs updated (`specs/README.md`, `docs/deployment/bale.md`, `docs/handoff.md`).
- [ ] CHANGELOG `[Unreleased]` Added line only after the owner turns Bale on (switch rule).
- [ ] New questions → `specs/open-questions.md`; deferred work (Bale guide pictures, support bot on Bale, Bale payments) → `specs/backlog.md`.
