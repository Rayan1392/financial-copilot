# Deploy نسخه `develop` روی VPS

مسیر پروژه: `/opt/sapio/financial-copilot`

## اتصال و بررسی

به سرور وصل شوید و وارد پروژه شوید:

`ssh -p 22033 root@185.126.203.173`

سپس این دستورات را اجرا کنید:

`cd /opt/sapio/financial-copilot`

`git branch --show-current && git rev-parse HEAD && git status --short`

`git fetch origin develop && git rev-parse origin/develop`

اگر تغییر محلی وجود دارد، قبل از pull آن را محافظت کنید:

`git stash push -u -m "before-deploy-$(date +%Y%m%d-%H%M%S)"`

## دریافت آخرین نسخه

`git pull --ff-only origin develop`

اگر stash ساخته‌اید، آن را بررسی و برگردانید:

`git stash list`

`git stash pop`

در صورت conflict، فایل‌های تنظیمات production و secretها را با دقت merge کنید.

## Build API و Worker

`docker compose -f docker-compose.yml -f docker-compose.local-build.yml build api worker`

## Restart سرویس‌ها

`docker compose up -d api worker`

این دستور فقط API و Worker را recreate می‌کند و به volume دیتابیس دست نمی‌زند.

## بررسی کانتینرها

`docker ps --format '{{.Names}} {{.Status}} {{.Image}}' | grep financial-copilot`

API و Worker باید `Up` باشند و PostgreSQL، Redis و RabbitMQ باید `healthy` باشند.

## Health check

`curl -fsS --max-time 10 http://127.0.0.1:5074/health`

`curl -i --max-time 15 https://api.sapioai.ir/health`

پاسخ endpoint داخلی باید `Healthy` باشد.

## مشاهده logها

`docker logs --tail 200 -f financial-copilot-worker-1`

`docker logs --tail 200 -f financial-copilot-api-1`

`docker logs --tail 200 -f financial-copilot-frontend-1`

برای مشاهده فقط logهای اخیر:

`docker logs --since 10m financial-copilot-worker-1`

`Ctrl+C` فقط نمایش log را متوقف می‌کند و کانتینر را متوقف نمی‌کند.

## بررسی commit نهایی

`git rev-parse HEAD`

`git rev-parse origin/develop`

`git status --short`

دو مقدار اول باید برابر باشند. تغییرات محلی عمدی می‌توانند باعث شوند `git status` خالی نباشد.

## Rollback

ابتدا imageهای موجود و commit سالم قبلی را شناسایی کنید:

`docker images --format '{{.Repository}}:{{.Tag}} {{.CreatedAt}} {{.ID}}' | grep financial-copilot`

`git log --oneline --decorate -10`

پس از شناسایی دقیق commit سالم، API و Worker را با همان commit دوباره build و restart کنید. از `git reset --hard` و حذف volumeهای Docker بدون backup استفاده نکنید.

## نکات تنظیمات

- فایل `.env` production را حفظ کنید؛ شامل secretهای سرویس است.
- آدرس API سمت مرورگر: `https://api.sapioai.ir/`
- آدرس داخلی Server Function فرانت‌اند: `http://api:8080/`
- دامنه‌های `https://sapioai.ir` و `https://sapio.ir` باید در CORS باشند.
- تغییرات دستی compose یا فرانت‌اند را قبل از pull با stash یا backup branch محافظت کنید.

## OpenAI fallback on ArvanCloud Claude Haiku (Feature 195, change claude-chat-fallback)

The fallback is **off** by default: setting `ARVAN_AI_API_KEY` alone sends no call to ArvanCloud. When it is on, a call
that OpenAI refuses (403 region, 401, 429, 5xx, timeout) is answered once by `Claude-Haiku-5.5` on ArvanCloud through
`/chat/completions`; every such call is billed by ArvanCloud. Web-search analyses never fall back.

Turn on (prod `.env`, `ARVAN_AI_API_KEY` already set):

```bash
cd /opt/sapio/financial-copilot
echo 'AI_MODEL_ROUTE_FALLBACK_ENABLED=true' >> .env
docker compose up -d api worker
docker compose logs api | grep "AI model route"      # must name Arvan as fallback
```

Watch: `docker compose logs --since 24h api worker | grep -c "used Arvan/"` against the ArvanCloud usage panel.
A line "reported 0 output tokens" means the gateway did not report usage; the recorded count is an estimate.

Turn off: set `AI_MODEL_ROUTE_FALLBACK_ENABLED=false` (the last line in `.env` wins) and run
`docker compose up -d api worker` again. Arvan's GPT models instead of Claude: `ARVAN_AI_ADAPTER=OpenAIResponses`,
`ARVAN_AI_STATEFUL_CONTINUATION=True`, `ARVAN_AI_LUNA_MODEL=GPT-6-Luna`, `ARVAN_AI_SOL_MODEL=GPT-6.2-Sol`.

## Deploying TelegramGateway to Linode

The Telegram gateway is deployed separately from the Iran API/Worker. Build the
image on the local Windows machine, copy one fixed-name archive to Linode, and
recreate only the gateway container. Do not run API/Worker or database commands
on Linode.

### 1. Build and export locally

Run from `D:\Source\TahlilApp-AI` in PowerShell:

```powershell
Set-Location D:\Source\TahlilApp-AI
docker build -f docker/telegram-gateway.Dockerfile -t financial-copilot-telegram-gateway:prod .
docker image inspect financial-copilot-telegram-gateway:prod
docker save financial-copilot-telegram-gateway:prod -o "$env:TEMP\financial-copilot-telegram-gateway-prod.tar"
Get-Item "$env:TEMP\financial-copilot-telegram-gateway-prod.tar" | Select-Object FullName,Length
```

Do not continue unless the archive exists and has a non-zero size. The local
Docker engine must be running.

### 2. Copy the image and compose file to Linode

Enter the Linode root password when prompted:

```powershell
ssh -p 22033 root@172.105.37.62 "mkdir -p /opt/financial-copilot-telegram-gateway /var/lib/financial-copilot/telegram-gateway; chmod 750 /opt/financial-copilot-telegram-gateway /var/lib/financial-copilot/telegram-gateway"
scp -P 22033 "$env:TEMP\financial-copilot-telegram-gateway-prod.tar" root@172.105.37.62:/tmp/
scp -P 22033 docker/telegram-gateway.compose.yml root@172.105.37.62:/opt/financial-copilot-telegram-gateway/docker-compose.yml
```

The Linode deployment directory is
`/opt/financial-copilot-telegram-gateway`. Its `.env` file is a secret and must
not be replaced from source control. It must retain the existing
`TELEGRAM_BOT_TOKEN` and `TELEGRAM_PRIMARY_API_KEY`, and set only the new image:

```bash
cd /opt/financial-copilot-telegram-gateway
sed -i 's#^TELEGRAM_GATEWAY_IMAGE=.*#TELEGRAM_GATEWAY_IMAGE=financial-copilot-telegram-gateway:prod#' .env
chmod 600 .env
```

If the compose file is copied from the repository, verify its volume is the
persistent bind mount below (do not switch to an anonymous volume):

```yaml
- /var/lib/financial-copilot/telegram-gateway:/var/lib/telegram-gateway
```

If the copied compose file still contains the repository's named-volume line,
run this on Linode before starting the service:

```bash
sed -i 's#      - telegram_gateway_state:/var/lib/telegram-gateway#      - /var/lib/financial-copilot/telegram-gateway:/var/lib/telegram-gateway#' docker-compose.yml
```

### 3. Load and restart only the gateway on Linode

```bash
cd /opt/financial-copilot-telegram-gateway
docker load -i /tmp/financial-copilot-telegram-gateway-prod.tar
docker compose --env-file .env up -d --force-recreate
```

This recreates only `telegram-gateway`; it does not touch TelePain or any
Iran-VPS service. The offset and idempotency state must remain under
`/var/lib/financial-copilot/telegram-gateway`.

### 4. Verify the deployment

```bash
docker compose ps
docker inspect --format '{{.Config.Image}} {{.State.Health.Status}}' \
  financial-copilot-telegram-gateway-telegram-gateway-1
curl -fsS --max-time 10 http://127.0.0.1:5088/health
ls -la /var/lib/financial-copilot/telegram-gateway
docker logs --since 2m financial-copilot-telegram-gateway-telegram-gateway-1
```

The container image must equal `financial-copilot-telegram-gateway:prod` and health
must be `healthy`. Logs
must show successful Telegram polling and no `401`, `403`, `409`, or permanent
`TelegramError` entries. Send one smoke-test message through the linked Telegram
account and verify both the API request and the Telegram `sendMessage` result.

### Rollback gateway only

Keep the previous archive before replacing it. To roll back, load that archive,
set `.env` back to the last known-good image name, and recreate the gateway:

```bash
docker images 'financial-copilot-telegram-gateway' \
  --format '{{.Repository}}:{{.Tag}} {{.CreatedAt}}'
sed -i 's#^TELEGRAM_GATEWAY_IMAGE=.*#TELEGRAM_GATEWAY_IMAGE=financial-copilot-telegram-gateway:prod#' .env
docker compose --env-file .env up -d --force-recreate
```

Do not delete `/var/lib/financial-copilot/telegram-gateway`; removing it loses
the durable Telegram offset and idempotency records.

## Telegram support assistant (Feature 197)

`@SapioAI_Support` answers customers through the help assistant (Feature 194) by way of the Business bot
`@SapioAIBot`. The gateway runs a second polling worker with its own token and its own state files; the API
answers on `POST api/v1/telegram/support/messages` with the gateway's API key. Two
switches, both off by default:

| Where | `.env` name | Meaning |
|---|---|---|
| Linode gateway | `TELEGRAM_SUPPORT_ENABLED` | the support worker polls Telegram |
| Linode gateway | `TELEGRAM_SUPPORT_BOT_TOKEN` | token of `@SapioAIBot` (secret, `.env` only) |
| Linode gateway | `TELEGRAM_SUPPORT_OWNER_USER_ID` | numeric user id of `@SapioAI_Support` |
| Iran API | `HELP_ASSISTANT_TELEGRAM_SUPPORT_ENABLED` | the API answers support messages |
| Iran API | `HELP_ASSISTANT_TELEGRAM_SUPPORT_DAILY_LIMIT_PER_CHAT` (20), `…_HUMAN_REPLY_PAUSE_HOURS` (12), `…_HISTORY_MINUTES` (60), `…_PUBLIC_SITE_URL` | limits and links |

The API answer also needs the help assistant's model settings (`HELP_ASSISTANT_API_KEY`, provider, model). It
shares the website helper's global daily budget; the website helper's own switch (`HELP_ASSISTANT_ENABLED`) can stay
off.

**Gateway API client path (production).** The production API image deletes `appsettings.json`, so the gateway
client's `AllowedPathPrefixes` come from the Iran server `.env`
(`Authentication__ApiKeys__Clients__<n>__AllowedPathPrefixes__<i>`), not from the repository. Add the support path
with the next free index before turning the API switch on, otherwise the gateway gets `403`:

```bash
cd /opt/sapio/financial-copilot
grep -n "AllowedPathPrefixes" .env
# e.g. when the last line ends in __1:
echo 'Authentication__ApiKeys__Clients__0__AllowedPathPrefixes__2=/api/v1/telegram/support/messages' >> .env
```

### Turning it on

1. Release the API with this feature (the migration `AddTelegramSupportConversations` runs on start) and redeploy
   the gateway image on Linode as above. With both switches off nothing changes.
2. In `@BotFather`: `/mybots` → `@SapioAIBot` → Bot Settings → **Business Mode** → On.
3. On the phone signed in as `@SapioAI_Support`: Settings → Telegram Business → **Chatbots** → enter
   `@SapioAIBot`, allow **reply to messages**, choose which chats it may see (all except contacts is usual).
   Telegram Premium is not needed (Bot API 10.0). Grant the **reply to messages** right: without it
   `getBusinessConnection` returns `rights.can_reply = false` and every message is dropped.
4. Linode `/opt/financial-copilot-telegram-gateway/.env`: set the three `TELEGRAM_SUPPORT_*` values, then
   `docker compose --env-file .env up -d --force-recreate`. The log shows the support worker starting; a bad token or
   missing owner id stops only that worker with a startup error, never the main bot.
5. Iran server `.env`: the support path above and `HELP_ASSISTANT_TELEGRAM_SUPPORT_ENABLED=true`, then
   `docker compose up -d api`.

### Checks (from a second Telegram account)

- A-1: «چطور اشتراک بخرم؟» to `@SapioAI_Support` → one answer in the same chat with working links to sapioai.ir.
- A-2: a reply typed by a colleague on `@SapioAI_Support` → the AI stays silent in that chat for 12 hours; admin
  `/admin?section=help-assistant&tab=telegram` shows «مکث (پاسخ همکار)».
- A-3: a photo or voice message → no AI answer; the chat shows «نیاز به همکار».
- A-4: «ادامهٔ پاسخ خودکار» in the admin tab → the next question is answered again.
- A-5 (change answer-on-resume): pause a chat, send a question from the customer account, then press
  «ادامهٔ پاسخ خودکار» within 60 minutes → the customer gets one answer to that question and the tab shows
  «پاسخ آخرین پیام فرستاده شد».

### Answer on resume (change answer-on-resume)

- A customer text that arrives while a chat is paused is kept as the chat's waiting question (newest one, at most
  500 characters; the tab shows «پیام منتظر»). A photo or other non-text clears it and marks «نیاز به همکار».
- «ادامهٔ پاسخ خودکار» resumes the chat and, when the waiting question is at most `HistoryMinutes` (60) old, answers
  it through the same help path and sends it with the support bot. The tab shows the outcome in one line
  (answered, nothing waiting, too old, limited, switch off, customer wrote again, send failed).
- The API sends through the signed gateway channel (`Telegram__Gateway__*`, `tg-gw.sapioai.ir`, Iran IP only) to
  `POST v1/gateway/telegram/support/send`. The gateway sends with the support bot token after the same connection
  check as polling and refuses while `TELEGRAM_SUPPORT_ENABLED` is false. Polling and this endpoint share
  `support/idempotency.json`, so one message is never answered twice.
- Release: the API migration `AddTelegramSupportWaitingQuestion` runs with the API deploy; the Linode gateway image
  must be rebuilt from the released commit (deploy-prod does not touch it), or resume returns «ارسال ناموفق».

### Turning it off / rollback

- Fast stop of answers: `HELP_ASSISTANT_TELEGRAM_SUPPORT_ENABLED=false` + `docker compose up -d api` (the gateway
  then sends nothing), or `TELEGRAM_SUPPORT_ENABLED=false` on Linode + recreate the gateway.
- Full stop: in Telegram Business → Chatbots remove `@SapioAIBot`. Customers then see only human replies.
- Replacing the support bot token with another bot's: since PR 117 the offset file stores the bot id and a different
  bot starts from 0. Before that, move `support/offset.txt` aside, or Telegram returns no updates for the new bot.
- Support state lives under `/var/lib/financial-copilot/telegram-gateway/support/`; do not delete it while the
  worker runs.
