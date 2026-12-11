# Feature 202 — Sapio on Bale (bot @SapioBot + Mini App)

Status: **Gate A: Approved by Kamran on 2026-12-11** (decision card «Approve with recommendations», 21:03 UTC; OQ-503..507 as recommended, OQ-502: Sapio has a Bale channel)

| | |
|---|---|
| Layers | backend · database · frontend · telegram-gateway · ops |
| Area | Telegram (messengers) · Authentication · Notifications · Billing · cross-cutting |
| Priority | P1 |
| Complexity | XL |
| Depends On | 088 (Telegram link/channel gift), 183 (/ask, /credits), 191 (answer pictures), 200 (Telegram Mini App) |
| References | https://docs.bale.ai/ , https://docs.bale.ai/miniapp , `specs/200-telegram-mini-app/design-proposal.md`, `docs/deployment/telegram-mini-app.md`, `docs/deployment/deploy-develop-to-vps.md` |

## 1. Request

Owner (2026-12-11): replicate exactly what the Telegram bot (`@financialcopilot_bot`) and the Telegram Mini App (F200) do,
for the Bale bot **@SapioBot** («ساپیو دستیار هوشمند بازار سرمایه»). Put «connect to Bale» next to «connect to Telegram»
in Sapio and rename that section so it covers both. Update `/guide` and help texts.

## 2. What the Telegram side does today (inventory)

| Capability | Where |
|---|---|
| Free-text questions + `/ask`, `/credits`, `/help`, `/start <token>` | Gateway `TelegramGatewayPollingWorker` → API `api/v1/telegram/assistant` → `TelegramAiAssistantAdapter` |
| Reply text in **MarkdownV2**, split into parts, callback buttons, chat action | `TelegramAssistantResponseRenderer`, gateway `send-message`, `send-chat-action`, `answer-callback-query` |
| Answer pictures (statements, gauges, 7 answer cards) as `sendPhoto` / `sendDocument` | F191, `TelegramAnswerPictures`, gateway `send-photo` |
| Account link web↔Telegram (one-time token, `t.me/<bot>?start=`), unlink, audit | `TelegramLinkService`, tables `telegram_account_links`, `telegram_link_tokens`, `telegram_link_audits` |
| Channel gift (10 credits on joining @sapioai_ir + 5 monthly), membership revalidation | `TelegramMembershipService`, `TelegramChannelGiftPolicy`, gateway `get-chat-member` |
| Daily free Telegram allowance, `/credits` text | `TelegramCreditStatusText`, entitlement API |
| Codal and monthly-activity alerts, radar/trackers via the Telegram transport | `NotificationDispatcher` → `TelegramNotificationTransport` (plan permission "Telegram notifications") |
| Conversation binding per chat, processed-update idempotency | `telegram_conversation_bindings`, `telegram_processed_updates` |
| Mini App: `/tg` → `/m`, initData sign-in (Ed25519 third-party signature), email/password, one-tap link | F200 |
| Not part of this request: Noavaran channel-post ingestion (data source), F197 support bot | — |

## 3. What Bale offers (checked in docs.bale.ai on 2026-12-11)

| Topic | Bale | Effect on us |
|---|---|---|
| Base URL | `https://tapi.bale.ai/bot<token>/METHOD` (files: `/file/bot<token>/…`) | Configurable base URL in the existing client |
| Updates | `getUpdates` long poll or webhook (ports 443/88); kept 24 h / last 2000; types `message`, `edited_message`, `callback_query`, `pre_checkout_query` | Same polling worker; no `channel_post` needed |
| Methods we use | `sendMessage`, `sendPhoto`, `sendDocument`, `sendChatAction`, `answerCallbackQuery`, `getChatMember` (bot must be channel admin), `setMyCommands` (one global list, no scope/language) | All present |
| Formatting | **No `parse_mode`.** Every message is parsed as Bale's own Markdown: `*bold*` and `_italic_` need a space before/after, `[text](url)` links, no escaping rules documented | Needs a Bale text format; MarkdownV2 output cannot be sent as is |
| Limits | text 4096, caption 1024, photo 10 MB, file 50 MB | Same as Telegram for us |
| Edit | Messages with an inline keyboard cannot be edited (docs note) | We do not edit; no change |
| Deep links | `start` payload for bots is **not documented** | Must probe `ble.ir/<bot>?start=<token>`; fallback below |
| Mini App SDK | `<script src="https://tapi.bale.ai/miniapp.js">` → `window.Bale.WebApp` (`initData`, `ready()`, `expand()`, `close()`, `themeParams`, `colorScheme`, `isMiniAppSupported`, `requestContact`) | A second platform adapter beside `Telegram.WebApp` |
| initData check | **HMAC-SHA256**: `secret = HMAC_SHA256(key="WebAppData", bot_token)`, `hash = hex(HMAC_SHA256(secret, data_check_string))`; fields `query_id`, `user`, `auth_date`, `hash`. No Ed25519 third-party signature | The API needs the Bale **bot token** (not just the bot id as for Telegram) |
| Web client | Mini App opens in an iframe from `*.bale.ai`; no `X-Frame-Options` allowed | Same as F200 (we send none) |
| Back button | Needs in-memory routing on the web client | We do not use the Bale back button in v1 |
| Payments | Wallet invoices in Rial (`sendInvoice`, `createInvoiceLink`, `openInvoice`) | Out of scope (purchases stay in TahlilApp, as F200) |
| Reachability | Bale is an Iranian messenger: reachable from the Iran server, users need no VPN | The Bale gateway can run **in Iran**, next to the API |

## 4. Proposed design

### 4.1 One messenger model, two platforms (no duplicated pipeline)

Introduce the value object **`MessengerPlatform`** (`Telegram`, `Bale`) in the Identity/Telegram context and carry it
through the existing flow instead of copying it:

- **Database (one migration):** add `platform text not null default 'Telegram'` to `telegram_account_links`,
  `telegram_link_tokens`, `telegram_link_audits`, `telegram_conversation_bindings`, `telegram_processed_updates`,
  `telegram_channel_membership_verifications`, `telegram_membership_revalidations`; every unique index that has a
  Telegram user/chat id gets `platform` in front (Bale and Telegram ids are separate number spaces and can collide).
  Table names stay (renaming tables is risk without user value); the C# names move to "Messenger" where touched.
  Existing rows become `Telegram` by default, so Telegram behaviour does not change.
- **One account can link both** Telegram and Bale (one active link per platform).
- **API:** the gateway sends `platform` in every update (`api/v1/telegram/assistant` keeps its path; missing value =
  `Telegram` for the old Linode gateway). The adapter, link service, membership, credits and answer pictures take
  the platform from the update. Outbound calls go to the gateway of that platform (`IMessengerGatewayClient`
  resolved by platform).
- **Text format:** split the renderer's last step into a `MessengerTextFormat` strategy: `TelegramMarkdownV2`
  (today) and `BaleMarkdown` (bold/italic with the required spaces, links, characters `*` `_` `[` `` ` `` made
  harmless by spacing/replacing since Bale documents no escape). Answer composers stay unchanged.
- **Commands:** `/ask`, `/credits`, `/help`, `/start` registered with `setMyCommands` on Bale too.

### 4.2 Gateway: same binary, second container, in Iran

- `FinancialCopilot.TelegramGateway` gets a `Platform` setting and a configurable `BotApiBaseUrl`
  (`https://api.telegram.org/` default, `https://tapi.bale.ai/` for Bale). `allowed_updates` and the HTML/Markdown
  `parse_mode` field are sent only on Telegram. The F197 support worker stays Telegram-only (off for Bale).
- New compose service **`bale-gateway`** in the Iran prod compose (image built from the same Dockerfile by the tag
  deploy; own volume for offset/idempotency files; internal network only, no public port, no Caddy site). API →
  the internal `http://bale-gateway:<port>/` address with its own service id/secret (same HMAC request signing as Telegram).
- Optional service like `hedge-solver`: a failed Bale gateway never fails the deploy; health shown in logs.
- Linode keeps only the Telegram gateway; no Linode change for this feature.

### 4.3 Account linking

- Web → Bale: «اتصال به بله» creates the same one-time token (platform `Bale`) and opens
  `https://ble.ir/SapioBot?start=<token>` **if the probe shows Bale passes the start payload**. Fallback (always shown
  as well): a 6-character code and the text «این کد را برای بازوی ساپیو در بله بفرستید»; the bot accepts `/start <code>`
  or the bare code.
- Bale → web (the bot's «اتصال به حساب ساپیو» button) works as today with a URL button.
- Unlink, relink and audit are the same, per platform.

### 4.4 Credits, channel gift, daily allowance

- `/credits` text is shared; only the channel name/link differs.
- Channel gift on Bale needs a Sapio **Bale channel** with @SapioBot as admin (`getChatMember`). Proposed rule: the gift
  is **per Sapio account, not per messenger** — joining both channels does not give double credits (OQ-503).
- The daily free messenger allowance is **shared per account** across Telegram and Bale (OQ-503).

### 4.5 Alerts and notifications

- The notification transport becomes per platform (`TelegramNotificationTransport` → `MessengerNotificationTransport`
  that renders with the platform's text format and sends through its gateway). The plan permission
  "Telegram notifications" is read as "messenger notifications" (same plans).
- Destination when both are linked: each linked messenger has an on/off toggle in alert settings; default on for
  the messenger linked first, off for the second, so nobody suddenly gets every alert twice (OQ-504).

### 4.6 Bale Mini App

- Entry **`/bale`** → `/m` (shared code with `/tg`). The bridge loads `https://tapi.bale.ai/miniapp.js` only on
  `/bale`, calls `Bale.WebApp.ready()` / `expand()`, applies `colorScheme`, and warns when `isMiniAppSupported` is false
  («نسخهٔ بله را به‌روز کنید»).
- Sign-in paths exactly as F200: (A) auto sign-in for Bale-linked accounts from initData, (B) email/password, then
  one-tap link «اتصال این حساب بله». Sessions from initData only carry no admin roles (amr `bale-mini-app`), purchase
  buttons hidden, initData max age 60 minutes (the F200 answers, reused).
- New endpoint pair under `api/auth/v1/messenger-mini-app/{platform}` (or the F200 controller with a platform route
  value) and a **`BaleInitDataValidator`** (HMAC-SHA256 with the bot token, constant-time compare). The Telegram Ed25519
  validator stays. Both implement the existing `ITelegramInitDataValidator` port, renamed `IMiniAppInitDataValidator`.
- BotFather on Bale (owner): main Mini App URL `https://sapioai.ir/bale`, menu button «باز کردن ساپیو».

### 4.7 Sapio UI, guide and help

- Page `/telegram-link` becomes **`/messengers`** «اتصال به پیام‌رسان‌ها» (old URL redirects). Two cards side by side
  (stacked on phones): **تلگرام** (as today) and **بله** (link/unlink, code, open bot, open Mini App). Alerts settings
  below, with the per-messenger toggle.
- Account menu, `/m/account` row, monthly-alert hint, `/support`, `/guide` («اتصال به تلگرام» section →
  «اتصال به پیام‌رسان‌ها» with a Bale subsection; `#telegram` anchor kept), help-assistant corpus
  (`ProductGuideContent`, `SupportChannels`, fixed answers) and the bot `/help` text mention both.
- Guide pictures of the Bale steps: deferred to backlog (as F200 did for Telegram).

### 4.8 Switches and rollout

| Switch | Where | Default |
|---|---|---|
| `BALE_ENABLED` (API: Bale gateway client, link, notifications, UI card) | Iran `.env` | off |
| `BALE_GATEWAY_ENABLED` + `BALE_BOT_TOKEN`, `BALE_GATEWAY_SERVICE_ID/SECRET` | Iran `.env` (compose `bale-gateway`) | off |
| `BALE_MINI_APP_ENABLED` (+ uses `BALE_BOT_TOKEN` for HMAC) | Iran `.env` | off |
| `BALE_CHANNEL_ID` (gift) | Iran `.env` | empty = no gift on Bale |

Rollout: release (switches off) → owner puts the token in `.env` (never in chat) → gateway on → owner tests bot,
link, `/credits`, a picture, one alert → Mini App on + BotFather URL → owner tests sign-in → CHANGELOG line in the
next release.

## 5. Delivery slices (one PR each, after Gate B)

1. Platform value + migration + gateway base URL/platform + `bale-gateway` compose service + Bale Markdown format.
2. Bale bot: commands, linking (with the deep-link probe result), `/credits`, gift, pictures.
3. Notifications per messenger + alert toggles.
4. Bale Mini App (validator, endpoints, `/bale` bridge).
5. UI rename `/messengers`, guide, help corpus, bot `/help`, docs and rollout doc.

## 6. Risks

| Risk | Mitigation |
|---|---|
| Bale Markdown has no escape → a symbol name or user text with `*`/`_` breaks formatting | Format strategy neutralises those characters; golden tests on all answer cards |
| `start` deep-link payload may not reach the bot | Probe first (task 1); code fallback always available |
| Bale bot token now lives on the Iran server | It is needed there for initData anyway; `.env` only, never logged; Telegram token stays on Linode |
| Migration on 7 auth tables with unique-index changes | Additive column with default; index swap in one transaction; tested on a prod-size copy in integration tests |
| Bale rate limits are not documented | Same back-off/`retry_after` handling as Telegram; bounded send queue |
| Double alerts / double gifts when both are linked | Per-account gift and allowance; second messenger's alerts default off |

## 7. Alternatives considered

- **Separate Bale tables and a separate Bale adapter:** simpler migration, but duplicates link, membership, credits,
  binding and idempotency code (rejected: owner asked for no duplication).
- **Bale webhook into the API (no gateway):** fewer containers, but a second inbound path with different security and
  idempotency; the gateway is already proven (rejected for v1).
- **Bale gateway on Linode:** not needed (Bale is reachable in Iran) and would put Iranian traffic abroad (rejected).

## 8. Open questions (also in `specs/open-questions.md`)

- **OQ-502** Sapio Bale channel for the membership gift: does one exist (id/username)? If not, no gift on Bale at first.
- **OQ-503** Gift and daily free allowance shared per account across Telegram and Bale? Recommended: yes.
- **OQ-504** Alerts when both are linked: per-messenger toggle, second messenger off by default? Recommended: yes.
- **OQ-505** Gateway for Bale in the Iran compose (recommended) or on Linode?
- **OQ-506** Mini App entry `/bale` with code shared with `/tg`? Recommended: yes.
- **OQ-507** New section title: «اتصال به پیام‌رسان‌ها» (recommended) or «اتصال به تلگرام و بله»?
