# Tasks: Sapio on Bale (bot @SapioBot + Mini App)

Status: Gate A: Approved by Kamran on 2026-12-11 (decision card «Approve with recommendations», 21:03 UTC) — plan proposed, Gate B not approved

## Feature Folder

`202-bale-bot-and-mini-app`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On features done (088, 183, 191, 200 are on develop/released).
- [ ] Read `user-story.md`, the design proposal and the references.
- [ ] OQ-502 (channel username) blocks only the gift rollout, not code.

## Implementation Tasks

### 0. Probes (no production change)

- [ ] 0.1 With the owner's Bale token on the owner's PC (Remote Control, token never in chat): `getMe`, `getUpdates`, `sendMessage` with ` *bold* `, `_x_`, `[l](u)` and a symbol with `_`; record how Bale renders them.
- [ ] 0.2 Deep link: owner opens `https://ble.ir/SapioBot?start=link_probe`; record whether the bot receives `/start link_probe`.
- [ ] 0.3 From the Iran prod server: `curl -sS -m 10 https://tapi.bale.ai/` reachability (owner or RC).

### 1. PR 1 — Platform model, migration, gateway, Bale text format (switches off)

- [ ] 1.1 Domain `MessengerPlatform` value object; Application contracts carry it (`TelegramAssistantUpdate`, link, membership, gift, notification recipient). Missing = Telegram.
- [ ] 1.2 Migrations `Feature202MessengerPlatform` (Auth) and `Feature202GiftPlatform` (Billing): column + index changes per user-story "Data / Schema"; `has-pending-model-changes` clean.
- [ ] 1.3 Repositories/queries filter by platform (links, tokens, bindings, processed updates, membership, gift grants).
- [ ] 1.4 Gateway: `Platform` + `BotApiBaseUrl` settings and validation; Bale skips `allowed_updates`/`parse_mode`; tolerant `deleteWebhook`; `platform` in API posts; HttpClient name per platform with logging off.
- [ ] 1.5 API: `IMessengerGatewayClientFactory`, `Bale:Gateway` options (BaseUrl, ServiceId/Secret, timeout), `Bale:Enabled` switch.
- [ ] 1.6 `MessengerTextFormat` strategy (`TelegramMarkdownV2` = today, `BaleMarkdown`), used by the assistant renderer, picture captions and notification texts; Telegram output byte-identical (golden test).
- [ ] 1.7 `docker-compose.yml` service `bale-gateway` + `.env.example` (`BALE_*`); `prod-deploy.sh` optional service gated by `BALE_GATEWAY_ENABLED=true`.

### 2. PR 2 — Bale bot behaviour

- [ ] 2.1 Commands `/ask`, `/credits`, `/help`, `/start` on Bale (`setMyCommands` on start).
- [ ] 2.2 Linking per platform: challenge with code (+ deep link if 0.2 passed), bot accepts `/start <code>` and bare code, web confirm, unlink, audit.
- [ ] 2.3 `/credits` + daily free allowance + channel gift per account across messengers (`Bale:Membership:RequiredChannelId`), membership revalidation per platform.
- [ ] 2.4 Answer pictures (photo/document) through the Bale gateway; caption limits.

### 3. PR 3 — Notifications per messenger

- [ ] 3.1 Per-messenger notification preference (table or link column, see user-story) + defaults (first linked on, second off).
- [ ] 3.2 Dispatcher sends to each enabled linked messenger through its transport; suppression reasons per platform; tests for both, one, none.
- [ ] 3.3 `GET api/v1/messengers/me`, `PUT api/v1/messengers/{platform}/notifications`.

### 4. PR 4 — Bale Mini App

- [ ] 4.1 `BaleInitDataValidator` (HMAC-SHA256, constant time, age/length limits) behind the renamed `IMiniAppInitDataValidator`; options `Authentication:BaleMiniApp` (`Enabled`, bot token from `BALE_BOT_TOKEN`, max age 60).
- [ ] 4.2 Mini App controller parameterised by platform → `api/auth/v1/bale-mini-app/*`; amr `bale-mini-app` drops admin roles (login + refresh).
- [ ] 4.3 Frontend `lib/messenger-mini-app/` adapter for `Bale.WebApp` beside Telegram; `/bale` route (noindex) sharing `/tg` screens; purchase buttons hidden; outdated-client notice.

### 5. PR 5 — UI, guide, help, docs

- [ ] 5.1 `/messengers` page with Telegram and Bale cards + toggles; `/telegram-link` redirect; account menu, `/m/account`, alert hints.
- [ ] 5.2 `/guide` section «اتصال به پیام‌رسان‌ها» (Telegram + Bale), `/support`, `SupportChannels`, bot `/help`, help corpus + fixed answers; regenerate `frontend-guides.generated.md`.
- [ ] 5.3 Docs: `docs/deployment/bale.md` (BotFather on Bale: Mini App URL `https://sapioai.ir/bale`, menu «باز کردن ساپیو», bot admin in the channel, `.env`, rollback), `docs/handoff.md` switches table, `specs/README.md` index.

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
