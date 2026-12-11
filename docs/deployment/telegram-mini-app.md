# Telegram Mini App (Feature 200) — rollout

Sapio's web app opens inside Telegram from the bot `@financialcopilot_bot`. Spec: `specs/200-telegram-mini-app/`.

## How sign-in works

- Entry page: `https://sapioai.ir/tg` (noindex, disallowed in robots.txt).
- A Telegram account that is already linked to a Sapio account (page «اتصال تلگرام») is signed in from Telegram's
  signed `initData`: `POST /api/auth/v1/telegram-mini-app/session`.
- Anyone else signs in with email and password (added in «پروفایل حساب») and can then link this Telegram account in
  one tap: `POST /api/auth/v1/telegram-mini-app/link`.
- The API checks `initData` with Telegram's **Ed25519 third-party signature** (public key + bot id). The bot token
  stays on the Linode gateway; the Iran host never needs it.
- A session created from `initData` has `amr = telegram-mini-app` and carries **only the `User` role**, also after
  refresh. Admins sign in with their password to get admin pages.
- `GET /api/auth/v1/telegram-mini-app/status` tells the web app whether to show Mini App hints.

## Production `.env` (Iran host, `/opt/sapio/financial-copilot`)

| Key | Value |
|---|---|
| `TELEGRAM_MINI_APP_ENABLED` | `true` to turn it on (default `false`) |
| `TELEGRAM_MINI_APP_BOT_ID` | `8405781191` — the number before the colon in the bot token of `@financialcopilot_bot` |
| `TELEGRAM_MINI_APP_PUBLIC_KEY_HEX` | default: Telegram's production key `e7bf03a2…242d`; change only if Telegram publishes a new one |
| `TELEGRAM_MINI_APP_MAX_INIT_DATA_AGE_MINUTES` | `60` (OQ-499) |

The API refuses to start when the switch is on and the bot id or key is invalid (clear startup error).

## Rollout order

1. Deploy the release that contains Feature 200 (switch off). Nothing changes for users.
2. In BotFather (Telegram, `@BotFather`):
   - `/mybots` → `@financialcopilot_bot` → **Bot Settings** → **Configure Mini App** → **Enable Mini App** →
     URL `https://sapioai.ir/tg`. This adds the «Open App» button to the bot's profile and enables
     `https://t.me/financialcopilot_bot?startapp`.
   - `/mybots` → `@financialcopilot_bot` → **Bot Settings** → **Menu Button** → **Configure menu button** →
     URL `https://sapioai.ir/tg`, title `باز کردن ساپیو` (OQ-501).
3. Set `TELEGRAM_MINI_APP_ENABLED=true` and `TELEGRAM_MINI_APP_BOT_ID=8405781191` in the prod `.env`, then
   `docker compose up -d api`. From now on `/guide` lists «ساپیو داخل تلگرام (مینی‌اپ)», `/start` and `/help` in the
   bot mention the Mini App, and the profile and «اتصال تلگرام» pages show the hints.
4. Owner check (AC-11): with a VPN as users have it, open the bot on Android, iOS or Desktop → «Open App»:
   - linked account → signed in with no input, lands on `/m`;
   - unlinked account → «ورود به ساپیو در تلگرام», password sign-in, then «وصل کردن این تلگرام».
   Look for `Telegram Mini App sign-in` lines in the API log (outcome only; raw `initData` is never logged).
5. Add the CHANGELOG `[Unreleased]` line in the next release (a feature whose switch is off gets no line).

`startapp` values that open a page: `chat`, `market`, `watchlist`, `history`, `account`, `messages`, `guide`
(for example `https://t.me/financialcopilot_bot?startapp=market`). Anything else opens `/m`.

## Rollback

Set `TELEGRAM_MINI_APP_ENABLED=false` and `docker compose up -d api` (sign-in from Telegram stops; existing sessions
end when their refresh token is used), and disable the Mini App and menu button in BotFather.

## Known limits

- Telegram Web / Desktop run the app in a cross-site frame, where the `SameSite=Strict` refresh cookie is not sent.
  A linked account signs in again from `initData` on each open; a password-only account re-enters the password after
  the access token expires.
- Nothing is sold inside the Mini App (Telegram's Stars rule, OQ-498): purchase links become plain text.
- Users reach Sapio through their VPN exit; if a VPN exit cannot reach `sapioai.ir`/`api.sapioai.ir`, the app does
  not load for that user (OQ-495).
