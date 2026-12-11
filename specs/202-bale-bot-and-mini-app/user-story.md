# User Story: Sapio on Bale (bot @SapioBot + Mini App)

## Feature Folder

`202-bale-bot-and-mini-app`

## Layers / Area

Layers: backend | database | frontend | telegram-gateway | ops
Area: Telegram (messengers) · Authentication · Notifications · Billing · cross-cutting

## Priority

P1

## Complexity

XL

## Depends On

088 (Telegram link, channel gift), 183 (/ask, /credits), 191 (answer pictures), 200 (Telegram Mini App)

## References

- `specs/202-bale-bot-and-mini-app/design-proposal.md` (approved at Gate A on 2026-12-11)
- Bale Bot API https://docs.bale.ai/ and Mini App https://docs.bale.ai/miniapp (read 2026-12-11)
- `specs/200-telegram-mini-app/` (sign-in rules reused), `docs/deployment/telegram-mini-app.md`
- Code: `FinancialCopilot.TelegramGateway/*`, `Infrastructure/Authentication/Telegram*`,
  `Infrastructure/Authentication/TelegramMiniApp/*`, `Infrastructure/Notifications/TelegramNotificationTransport.cs`,
  `Infrastructure/Billing/Persistence/BillingPersistenceModels.cs` (`TelegramChannelGiftGrantRow`),
  `AuthDbContext` (`telegram_*` tables), `src/frontend/src/routes/_app.telegram-link.tsx`, `src/frontend/src/routes/tg.tsx`,
  `src/frontend/src/lib/telegram-mini-app/`, `Application/AI/ProductGuide/*`, `Application/AI/HelpAssistant/*`
- `docker-compose.yml` (`telegram-gateway` service), `ops/deploy/prod-deploy.sh` (`OPTIONAL_SERVICES`)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user who uses Bale (often without a VPN),
I want the same Sapio bot and Mini App I would get in Telegram, inside Bale,
so that I can ask questions, get pictures and alerts, and open Sapio without leaving Bale.

## Business Context

Many Iranian investors use Bale; Telegram needs a VPN. Bale is reachable from the Iran server, so the Bale path
also avoids the Linode hop. The owner created bot **@SapioBot** («ساپیو دستیار هوشمند بازار سرمایه») and has a Sapio Bale
channel.

## Scope

- Bale bot with the Telegram bot's behaviour: free text, `/ask`, `/credits`, `/help`, `/start` (incl. link token),
  callback buttons, chat action, answer pictures (photo/document), multi-part replies.
- Account linking web ↔ Bale, unlink, relink, audit; one account may link Telegram and Bale at the same time.
- `/credits`, daily free messenger allowance and channel gift on Bale (Sapio Bale channel).
- Codal / monthly-activity / other notification deliveries to Bale, with a per-messenger on/off toggle.
- Bale Mini App at `/bale` with F200's three sign-in paths.
- UI: `/messengers` «اتصال به پیام‌رسان‌ها» with Telegram and Bale cards; renamed entry points; `/guide`, help corpus,
  bot `/help`, support texts.
- Ops: `bale-gateway` compose service on the Iran server, optional in `prod-deploy.sh`; rollout doc.

## Out Of Scope

- Bale wallet payments / invoices (purchases stay in TahlilApp).
- F197 support assistant on Bale; Noavaran channel-post ingestion from Bale.
- Guide pictures of the Bale steps (→ `specs/backlog.md`).
- Bale back button / settings button / haptics in the Mini App.

## Functional Requirements

1. **Messenger platform.** A value object `MessengerPlatform` (`Telegram`, `Bale`) travels with every update, link,
   token, audit, binding, processed update, membership row and gift grant. A missing platform from an old gateway
   means `Telegram`. Telegram behaviour does not change.
2. **Gateway.** The gateway binary gets `TelegramGateway:Platform` (`Telegram` | `Bale`) and `BotApiBaseUrl`
   (`https://api.telegram.org/` | `https://tapi.bale.ai/`). On Bale it sends no `allowed_updates`, no `parse_mode`, no
   `deleteWebhook` if the method is missing (log and continue), registers `/ask`, `/credits`, `/help` with
   `setMyCommands`, and posts updates to the API with `platform=Bale`. Support worker stays off for Bale.
3. **API routing.** `TelegramGatewayClient` becomes one client per platform, selected by `MessengerPlatform`
   (`IMessengerGatewayClientFactory`); config sections `Telegram:Gateway` (as today) and `Bale:Gateway`.
4. **Text format.** The renderer's final formatting is a `MessengerTextFormat` strategy: `TelegramMarkdownV2`
   (today's output, unchanged) and `BaleMarkdown`: bold as ` *x* ` with surrounding spaces, italics dropped to plain,
   links `[text](url)`, code/pre as plain lines, and the characters `*`, `_`, `` ` ``, `[`, `]` in data text replaced
   by safe look-alikes or removed so they never start formatting. Captions follow the same rule.
5. **Linking.** `POST api/v1/telegram/link-token` accepts `platform`; the Bale challenge returns the bot URL
   `https://ble.ir/SapioBot?start=link_<token>` **only if** the probe (task 0.2) shows the payload arrives, and always a
   short code (6 characters, same token lifetime) the user can send to the bot as `/start <code>` or the bare code.
   Bale→web confirm, unlink and audit work per platform with the existing conflict rules.
6. **Credits and gift.** `/credits` text names the platform's channel. Channel gift on Bale checks membership of
   `Bale:Membership:RequiredChannelId` via the Bale gateway. Gifts and the daily free allowance are **per Sapio account**
   (OQ-503): a period's gift or allowance already granted through either messenger is not granted again. Gift grants
   also stay unique per messenger user id, kind and period (no farming by relinking).
7. **Notifications.** The dispatcher resolves the actor's active messenger links, filtered by the per-messenger toggle,
   and sends through the platform's transport (rendered with that platform's text format). Plan permission
   `Notifications.Telegram` means messenger notifications. The first linked messenger is on by default; a messenger
   linked while another is already linked starts off (OQ-504).
8. **Mini App.** `/bale` loads `https://tapi.bale.ai/miniapp.js` (timeout, no blocking), calls `ready()` and `expand()`,
   follows `colorScheme`, shows «نسخهٔ بله را به‌روز کنید» when `isMiniAppSupported` is false, then signs in:
   (A) linked account → session from initData; (B) email/password; then one-tap «اتصال این حساب بله». Endpoints
   `GET status`, `POST session`, `POST link` under `api/auth/v1/bale-mini-app` (same controller code as Telegram,
   parameterised by platform). `BaleInitDataValidator`: `secret = HMAC_SHA256(key: "WebAppData", data: botToken)`,
   `hash == hex(HMAC_SHA256(key: secret, data: data_check_string))`, constant-time compare, max age 60 minutes,
   max length 4096. Sessions from initData only: amr `bale-mini-app`, no admin roles; purchase buttons hidden.
9. **UI.** `/messengers` titled «اتصال به پیام‌رسان‌ها» with two cards (Telegram, Bale; side by side ≥ md, stacked on
   phones); `/telegram-link` redirects to `/messengers`; the Bale card hides while `Bale:Enabled` is false (status
   endpoint). Account menu, `/m/account`, monthly-alert hint, `/support`, `/guide` (section «اتصال به پیام‌رسان‌ها»,
   anchor `#telegram` kept, new `#bale`), help corpus and fixed answers, bot `/help` and `SupportChannels` mention both.
10. **Ops.** Compose service `bale-gateway` (same image as `telegram-gateway`, own state path
    `/opt/sapio/financial-copilot/bale-gateway`, internal network only, `RequireHttps=false` inside the network);
    `prod-deploy.sh` treats it as optional and skips it while `BALE_GATEWAY_ENABLED` is not `true`.

## Data / Schema

Migration `Feature202MessengerPlatform` (AuthDbContext) and `Feature202GiftPlatform` (BillingDbContext):

- Add `platform text not null default 'Telegram'` to `telegram_account_links`, `telegram_link_tokens`,
  `telegram_link_audits`, `telegram_conversation_bindings`, `telegram_processed_updates`,
  `telegram_channel_membership_verifications`, `telegram_membership_revalidations`, `billing_telegram_channel_gift_grants`.
- Recreate every unique/lookup index keyed by a Telegram user/chat id with `platform` first (exact index list taken
  from the EF configurations in task 1.1). Active-link uniqueness becomes (actor, platform) and (platform, user id).
- New table `messenger_notification_preferences` (actor_id, tenant_id, platform, enabled, updated_at_utc; PK actor+platform)
  — or a column on `telegram_account_links` if the EF model shows that is simpler (decided in task 3.1, no behaviour
  difference).
- No data change: existing rows become `Telegram`.

## API (if any)

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| POST | `api/v1/telegram/assistant/updates` | + `platform` | unchanged | missing = Telegram |
| POST | `api/v1/telegram/link-token` | + `platform` | + `code`, `botUrl` | |
| GET / DELETE | `api/v1/telegram/link/me?platform=` | | per platform | no param = Telegram (old clients) |
| GET | `api/v1/messengers/me` | | both links, toggles, `baleEnabled` | for `/messengers` |
| PUT | `api/v1/messengers/{platform}/notifications` | `{ enabled }` | 204 | |
| GET/POST | `api/auth/v1/bale-mini-app/{status,session,link}` | `{ initData }` | like F200 | rate-limited, no-store |

## UI (if any)

Persian labels: «اتصال به پیام‌رسان‌ها», «تلگرام», «بله», «اتصال به بله», «کد اتصال: X — این کد را برای بازوی ساپیو در بله
بفرستید», «باز کردن بازو در بله», «باز کردن ساپیو در بله», «اعلان‌ها در این پیام‌رسان», «ورود به ساپیو در بله»,
«اتصال این حساب بله». RTL, dark/light, phone and desktop.

## Non-Functional Requirements

- Bale token only in the Iran `.env` (`BALE_BOT_TOKEN`), never logged (HttpClient request logging off for the Bale
  client; URLs carry the token). Telegram token stays on Linode.
- Outbound Bale calls: explicit timeouts (gateway `RequestTimeoutSeconds`), `retry_after`/429 back-off as Telegram,
  no retry on 4xx validation errors.
- Gateway-to-API and API-to-gateway calls keep HMAC signing, replay nonce and idempotency files (own state path).
- Logs carry `platform` on every messenger log line; outcome counters per platform.
- `ArchitectureTests`: Domain/Application do not reference gateway or Bale HTTP types.

## Acceptance Criteria

- [ ] AC-1 With all Bale switches off, Telegram bot, link, gift, alerts and Mini App behave exactly as before (existing tests green; Telegram rows read back as `Telegram`).
- [ ] AC-2 On Bale, a free-text question and `/ask X` get the same answer content as on Telegram, readable in Bale Markdown (golden tests per answer card for `BaleMarkdown`), split into parts ≤ 4096.
- [ ] AC-3 Statement / gauge / answer-card pictures arrive on Bale as photo (document when too large), caption ≤ 1024.
- [ ] AC-4 `/credits` and `/help` on Bale show plan, remaining credit, Bale channel and support line.
- [ ] AC-5 Linking from `/messengers` works by deep link (if the probe passes) and by code; unlink works; Telegram link of the same account is untouched.
- [ ] AC-6 Joining the Sapio Bale channel gives the welcome gift once per account; an account already gifted via Telegram gets none for the same period; `/credits` says why.
- [ ] AC-7 A Codal alert reaches Bale when the Bale toggle is on and does not when off; nobody gets duplicates by default.
- [ ] AC-8 `/bale` in the Bale app signs a linked user in automatically; an unlinked user signs in with email/password and links in one tap; a tampered or 61-minute-old initData is refused; no admin role from initData.
- [ ] AC-9 `/messengers` shows both cards (Bale hidden while off), `/telegram-link` redirects, guide/help/bot texts mention Bale.
- [ ] AC-10 A deploy with `BALE_GATEWAY_ENABLED` unset skips `bale-gateway`; with it set, a broken Bale gateway does not fail the deploy.
- [ ] AC-11 Owner checks in the real Bale app: bot answer, picture, link, `/credits`, one alert, Mini App sign-in.

## Assumptions

- Bale user ids fit in `long` (docs: 64-bit integers).
- Bale sends `callback_query` with `id` and `data` like Telegram; `answerCallbackQuery` exists (docs).
- If the probe shows Bale does not deliver the `start` payload, linking uses the code only (no change to scope).
- The Sapio Bale channel id/username comes from the owner before rollout (OQ-502); @SapioBot is admin there.
