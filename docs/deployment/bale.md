# Sapio on Bale (Feature 202) — rollout

The Sapio bot on the Bale messenger is `@SapioBot` («ساپیو دستیار هوشمند بازار سرمایه»). It mirrors the Telegram bot
and the Telegram Mini App. Spec: `specs/202-bale-bot-and-mini-app/`. Everything ships **off**.

## Parts

| Part | Where | Switch |
|---|---|---|
| Bale gateway: long-polls `tapi.bale.ai`, posts updates to the API | compose service `bale-gateway`, Iran host. Same binary as the Telegram gateway; image `financial-copilot-bale-gateway`; state in `/opt/sapio/financial-copilot/bale-gateway` | `BALE_GATEWAY_ENABLED` (`prod-deploy.sh` starts it only when `true`) |
| API routes `api/v1/bale/...`: assistant updates, link, membership, entitlement | API | `BALE_ENABLED` (404 while `false`) |
| Alerts per messenger, page «اتصال به پیام‌رسان‌ها» (`/messengers`) | API + web | Bale card shown only while `BALE_ENABLED=true` |
| Bale Mini App `https://sapioai.ir/bale`, `api/auth/v1/bale-mini-app/...` | API + web | `BALE_MINI_APP_ENABLED` (needs `BALE_ENABLED=true` too) |

Differences from Telegram:

- Bale signs Mini App `initData` only with an HMAC keyed by the **bot token**. It has no third-party public key. So
  the API gets `BALE_BOT_TOKEN` (compose maps it to `Authentication__BaleMiniApp__BotToken`). The Telegram token still
  never reaches the API.
- Linking uses an 8-character code (letters and digits) that the user sends to the bot. The `?start=` deep link stays
  off (`BALE_DEEP_LINK_ENABLED=false`) until the rollout probe shows Bale delivers the payload.
- Bale has no `parse_mode`. Replies and alert texts are converted to Bale's own Markdown (`BaleMarkdown`).
- The channel gift is given once per Sapio account across both messengers. The Bale channel is `@sapioai`, and
  `@SapioBot` must be an **admin** of it, or membership checks fail.
- A session from the Bale Mini App has `amr = bale-mini-app` and only the `User` role, also after refresh.

## Answer suggestions (Telegram and Bale)

Change `messenger-suggestion-buttons` (spec `specs/121-capability-guidance-and-suggested-actions/changes/messenger-suggestion-buttons/`):

- The suggestions under an answer are inline buttons on its last part (the picture or the last text part), one per
  row, after the part's other buttons. There is no numbered «پیشنهادها» list any more.
- Button data is `sg1:{conversation}:{assistant message}:{index}` (ids base64url, ≤ 52 bytes). The API reads the
  question from the stored answer of the user's own conversation, so a button works after a restart and days later.
  Pressing it answers that question exactly as if it was typed (same credits), and the answer starts with «❓ question».
- A message that is only a number 1–9 (Latin, Persian or Arabic digits) answers that suggestion of the latest answer
  in the chat's conversation when that answer is at most 24 hours old; otherwise it is an ordinary question.
- The gateway acknowledges `sg1:` buttons before the API call, so a release with this change needs the Linode Telegram
  gateway image rebuilt; `bale-gateway` is rebuilt by the normal prod deploy.

## Production `.env` (Iran host, `/opt/sapio/financial-copilot`)

| Key | Value |
|---|---|
| `BALE_BOT_TOKEN` | token from Bale's `@botfather`; keep it only in `.env` |
| `BALE_GATEWAY_ENABLED` | `true` to run the gateway |
| `BALE_PRIMARY_API_KEY` | raw API key the gateway sends to the API (its SHA-256 goes in the API client below) |
| `BALE_GATEWAY_SERVICE_ID` / `BALE_GATEWAY_SERVICE_SECRET` | the signed gateway contract, same values on both sides |
| `BALE_ENABLED` | `true` opens `api/v1/bale/...` |
| `BALE_REQUIRED_CHANNEL_ID` | `@sapioai` (default) |
| `BALE_DEEP_LINK_ENABLED` | `false` until probe 0.2 passes |
| `BALE_MINI_APP_ENABLED` | `true` turns on the Mini App sign-in |
| `BALE_MINI_APP_MAX_INIT_DATA_AGE_MINUTES` | `60` |

The gateway's API client (next free index `N` in `Authentication__ApiKeys__Clients__N__…`):

- `ClientId`: a new GUID.
- `TenantId`: the default tenant.
- `Name`: `bale-gateway`.
- `KeySha256`: lower-case hex of SHA-256 of `BALE_PRIMARY_API_KEY`.
- `IsActive`: `true`.
- `AllowedPathPrefixes__0..2`: `/api/v1/bale/assistant/updates`, `/api/v1/bale/link/confirm`,
  `/api/v1/bale/link/unlink-from-telegram`.

The API refuses to start with a clear error when a Bale switch is on and its settings are invalid. That happens when
the gateway URL, service id or secret is missing, or the Mini App is on without a bot token.

## Rollout order

1. Deploy the release.
2. Set the state folder owner, then build the gateway image once:

   ```bash
   sudo mkdir -p /opt/sapio/financial-copilot/bale-gateway
   sudo chown 1654:1654 /opt/sapio/financial-copilot/bale-gateway
   IMAGE_TAG=$(git rev-parse --short=7 HEAD) docker compose -f docker-compose.yml -f docker-compose.local-build.yml build bale-gateway
   ```

3. Fill the `.env` keys above with `BALE_MINI_APP_ENABLED=false` first. Then start the services:

   ```bash
   docker compose up -d api worker bale-gateway
   ```

4. Probes with the real bot:
   - `curl -sS -m 10 https://tapi.bale.ai/` from the Iran host.
   - `/start`, `/help`, `/credits` and one question in `@SapioBot`. Check how bold text, links and a symbol with `_`
     render.
   - A picture answer, to check the caption length.
   - Optional: open `https://ble.ir/SapioBot?start=link_probe` and see whether the bot receives the payload. If it
     does, `BALE_DEEP_LINK_ENABLED=true`.
5. In Sapio, open «اتصال به پیام‌رسان‌ها», press «اتصال به بله», and send the code to `@SapioBot`. Check that the
   card shows the link, then send a test alert.
6. Mini App:
   - In Bale's `@botfather`, set the Mini App URL to `https://sapioai.ir/bale` and the menu button to «باز کردن ساپیو».
   - Set `BALE_MINI_APP_ENABLED=true` and run `docker compose up -d api`.
   - Open Sapio from the bot. A linked account signs in by itself; an unlinked one gets the password form and then
     «وصل کردن این بله».
7. Add the CHANGELOG `[Unreleased]` Added line in the release after Bale is on (switch rule, `docs/handoff.md`).

## Rollback

- Mini App only: set `BALE_MINI_APP_ENABLED=false` and run `docker compose up -d api`. `/bale` then shows the
  password form.
- Whole Bale bot:
  - Set `BALE_ENABLED=false` and `BALE_GATEWAY_ENABLED=false`.
  - Run `docker compose up -d api worker`, then `docker compose stop bale-gateway`.
  - Bale links stay in the database. No alert is sent to Bale while it is off, and Telegram is not affected.
