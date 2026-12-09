# Design proposal — Feature 197: Telegram AI support («پشتیبان هوشمند تلگرام»)

Status: Approved (Gate A) by Kamran on 2026-12-09 (card «تأیید با پیشنهادهای پیش‌فرض»): the recommended answer to Q1–Q8

## Feature Folder   `197-telegram-support-assistant`
## Layers / Area    backend, database, telegram-gateway, frontend (admin tab) · AI, Telegram, cross-cutting
## Priority         P2
## Complexity       L
## Depends On       194-help-assistant (done, released v1.84.0+), 192-support-channels (done)
## References       src/backend/FinancialCopilot.Application/AI/HelpAssistant/* (AskHelpAssistant, HelpAssistantPrompt,
                    HelpAssistantContracts, HelpAssistantGuards, HelpAssistantOptions),
                    src/backend/FinancialCopilot.Infrastructure/AI/HelpAssistant/*,
                    src/backend/FinancialCopilot.Infrastructure/Conversations/Persistence/HelpAssistantInteractionPersistence.cs,
                    src/backend/FinancialCopilot.API/Controllers/{HelpAssistantController,TelegramAssistantController,AdminHelpAssistantReviewController}.cs,
                    src/backend/FinancialCopilot.TelegramGateway/* (TelegramGatewayPollingWorker, TelegramApiClient,
                    PrimaryApiClient, GatewayIdempotencyStore), src/frontend/src/components/admin/help-assistant/*,
                    docs/deployment/deploy-develop-to-vps.md ("Deploying TelegramGateway to Linode"),
                    Telegram Bot API: Business connections (`business_connection`, `business_message`,
                    `edited_business_message`, `deleted_business_messages`, `getBusinessConnection`, `business_connection_id`)

## Owner request (2026-12-09)

Connect the official support account `@SapioAI_Support` to the existing help assistant through the Telegram Business
bot `@SapioSupportAIBot` (Secretary Mode). Customer messages to the support account are answered **in the same chat**
by the **same** help assistant as the website («دستیار راهنمای ساپیو»): one assistant, many channels, zero duplication
(no second prompt, knowledge base, LLM pipeline or answer logic). Telegram is only an adapter. Per-conversation
context, human hand-over, idempotency, loop prevention, its own switch (off after deploy), LLM usage recorded
separately and never charged to subscription credits.

## Discovery — what exists today

| Piece | Where | Reuse |
|---|---|---|
| Use case «پرسش از دستیار راهنما» | `AskHelpAssistant.AskAsync` (Application/AI/HelpAssistant) | **As is**, after a small refactor (below) |
| Prompt + output contract | `HelpAssistantPrompt` (one system prompt; corpus as delimited data; JSON `{disposition, answer, pagePaths}`; output validation: no `http`/`www`, only known `/paths`, ≤ 1200 chars) | **As is** (+ optional channel note, Q3) |
| Knowledge base | `IHelpCorpus` = `/guide` content + generated `frontend-guides.generated.md` (embedded) | **As is** |
| Model transport | `OpenAiCompatibleHelpAssistantModel` (Responses for OpenAI/Arvan, Chat Completions for Gemini/compatible), primary + fallback, BUG-136 quick-refusal retries, breaker | **As is** |
| Allowances | `InMemoryHelpAssistantAllowance`: per user key per Tehran day + one global daily budget | **As is**, keyed by the Telegram conversation |
| Interaction log | table `help_assistant_interactions` (channel, user key hash, question, answer, disposition, outcome, provider/model, tokens, latency, attempts, failure reason, page paths; 90-day retention) | **Extended** with two nullable columns |
| Admin review page | `/admin?section=help-assistant&tab=…` (overview, questions, guide gaps, settings) | **Extended** with one tab |
| Conversation history | **Web only**: the browser sends the last turns (`HelpHistory.From`, 6 messages / 3000 chars) | Telegram needs it **server-side** (see «Conversations») |
| Identity | `HelpAskRequest(Guid UserId, …)`: signed-in users only; stored key = salted SHA-256 of the user id | Generalised to "asker key" (refactor R1) |
| Telegram gateway | Linode host; **one** bot (`@financialcopilot_bot`), long polling (`getUpdates`, `allowed_updates = message, callback_query, channel_post`), sequential, offset file + idempotency file per update/part, calls the Iran API at `api/v1/telegram/assistant/updates` with the API-client key (`ApiClientOnly`) | Same pattern, **second polling loop** for the support bot |

Facts that shape the design:

1. **Telegram's Bot API is reached only from the Linode gateway**, not from the Iran production server. So the
   Telegram side of the adapter must run in the gateway; the decision logic and the help assistant stay in the API.
2. `@SapioSupportAIBot` is a **different bot** with its own token → it needs its own `getUpdates` loop, offset and
   idempotency state. The main bot's loop and its `allowed_updates` stay untouched.
3. Business updates: `business_message` carries `business_connection_id`; messages the bot itself sent for the
   account carry `sender_business_bot`; messages the owner (a human agent on `@SapioAI_Support`) types manually
   arrive with `from.id == connection.user.id`. `BusinessConnection` has `user`, `user_chat_id`, `is_enabled` and
   `rights.can_reply`; `getBusinessConnection(id)` fetches it on demand. Replies use `sendMessage` (and
   `sendChatAction`) with `business_connection_id` + the customer's `chat_id`; the customer sees them as written by
   the support account. The owner can also pause the bot per chat in the Telegram app; Telegram then stops
   delivering that chat to the bot. **To verify on the real account in the staging test (A-1, A-2).**
4. The helper never sees account data (no tools, guide-only corpus), so anonymous Telegram users cannot get private
   account, subscription or payment data from it by construction. Credits are never touched (the helper is free).

## Proposed architecture

```
Customer ──► @SapioAI_Support (Telegram Business, Secretary Mode)
                 │ business_message / edited / deleted / business_connection
                 ▼
  Linode: TelegramGateway ── SupportBotPollingWorker (NEW, own token, own state files)
                 │  validate connection (owner id, enabled, can_reply), classify, coalesce, typing
                 │  POST api/v1/telegram/support/messages  (API-client key, as today)
                 ▼
  Iran API: TelegramSupportController (humble) ─► AnswerTelegramSupportMessage (NEW use case, adapter logic)
                 │   SupportConversation aggregate: hand-over state, dedupe, history window
                 ▼
             AskHelpAssistant  ◄── HelpAssistantController (web, unchanged behaviour)
                 │  same prompt · same corpus · same model transport · same validation · same log
                 ▼
             TelegramHelpAnswerRenderer (NEW): answer + links → Telegram HTML parts (≤ 4096)
                 │
  Gateway sends each part: sendMessage(business_connection_id, chat_id, parse_mode=HTML)
```

### Backend changes (minimal refactor of the shared assistant)

- **R1 Asker identity.** `HelpAskRequest(Guid UserId, …)` → `HelpAskRequest(HelpAsker Asker, …)` where
  `HelpAsker` is a value object: `SignedIn(Guid userId)` (web/mobile, unchanged key = hash of the user id) or
  `Conversation(string conversationKey)` (Telegram support; key = hash of `tg-support:{connectionId}:{chatId}`).
  `UserId` in the log stays nullable (null for Telegram).
- **R2 Channel switch.** `HelpChannels` gets `TelegramSupport = "telegram-support"`. `AskAsync` checks
  `options.IsChannelEnabled(channel)`: web/mobile → `HelpAssistant:Enabled` (today's switch);
  `telegram-support` → `HelpAssistant:TelegramSupport:Enabled`. Model settings stay shared (one provider config).
- **R3 Log correlation.** `HelpAssistantInteraction` gets `ConversationKey?` and `SourceMessageId?` (Telegram message
  id). Both null on web rows.
- **R4 (Q3) Channel note.** The single prompt gets an optional, channel-supplied 2–3 line note placed with the data
  ("کاربر هم‌اکنون در پشتیبانی تلگرام است؛ برای «نیست در راهنما» به‌جای /support بگو همکاران پشتیبانی در همین
  گفت‌وگو بررسی می‌کنند؛ برای پرسش بازار ربات @financialcopilot_bot یا چت سایت"). Same rules, same corpus, same
  JSON contract; not a second prompt.

Web behaviour after R1–R4 is byte-for-byte the same request to the model; existing F194 tests must pass unchanged.

### New API pieces

- `TelegramSupportController` — `POST api/v1/telegram/support/messages`, `[Authorize(ApiClientOnly)]` like the
  assistant endpoint. Off → `200 { messages: [] , status: "disabled" }` (gateway sends nothing; human handles).
- `AnswerTelegramSupportMessage` (Application, use case). Input `SupportMessage(kind, connectionId, chatId,
  messageId(s), text, hasNonText, authorRole: Customer|HumanAgent|Bot, displayName, sentAt)`. Flow:
  1. `Bot` → ignore (loop prevention). `HumanAgent` → `conversation.RecordHumanReply(now)` → AI paused (Q2), no reply.
  2. `Customer`: load/create `SupportConversation`; if AI paused → record, no reply.
  3. Non-text (photo, voice, file, sticker) → mark «نیاز به پشتیبان انسانی», **no reply** (Q4).
  4. Dedupe: an interaction row with the same `(ConversationKey, SourceMessageId)` → return its stored answer
     re-rendered, **no second model call** (unique index enforces it).
  5. History: last ≤ 6 turns / 3000 chars of this conversation key within 60 min (Q8), read from
     `help_assistant_interactions` (only `answered` rows). Other chats are never read — the key includes chat id.
  6. `AskHelpAssistant.AskAsync(Conversation(key), "telegram-support", text, history)`.
  7. Disposition `NotInGuide` → mark «نیاز به پشتیبان انسانی» (AI keeps answering later questions).
  8. Render with `TelegramHelpAnswerRenderer` → messages.
- `TelegramHelpAnswerRenderer` (Application, pure): HTML-escape the answer; turn every validated `/path` in the text
  into `<a href="{PublicSiteUrl}{path}">{path}</a>`; append «صفحه‌های مرتبط:» with the answer's `HelpLink`s as
  `<a href>label</a>`; keep line breaks and numbered steps; split at ≤ 4096 chars on paragraph boundaries (answers are
  ≤ 1200 today, so one part in practice). Only links from the validated answer/`HelpLink`s, never new ones. Telegram
  commands (`/start`, `/help`, `/ask`) stay plain text with «در ربات @financialcopilot_bot».
- `SupportConversation` aggregate (Domain): identity `(BusinessConnectionId, ChatId)`; state `Active |
  PausedByHumanReply(until) | PausedByAdmin`; `NeedsHuman` flag; `RecordCustomerMessage`, `RecordHumanReply`,
  `Pause`, `Resume`, `CanAutoReply(now)`. Repository `ISupportConversationRepository`.

### Telegram adapter (gateway, Linode)

- New `TelegramSupportSettings` (section `TelegramSupport`): `Enabled` (false), `BotToken` (env
  `TELEGRAM_SUPPORT_BOT_TOKEN`, never in source), `OwnerTelegramUserId` (the numeric id of `@SapioAI_Support`),
  own `OffsetFilePath` / `IdempotencyFilePath` under `/var/lib/financial-copilot/telegram-gateway/support/`.
- `TelegramApiClient` is parametrised by token (named instance) instead of copied; new methods
  `GetBusinessConnectionAsync`, and `business_connection_id` on `SendMessageAsync` / `SendChatActionAsync`.
- `SupportBotPollingWorker` (hosted service; does nothing when off): `getUpdates` with
  `allowed_updates = [business_connection, business_message, edited_business_message, deleted_business_messages]`.
  - `business_connection` → cache `{id → owner id, is_enabled, can_reply}`; log connect/disconnect.
  - `business_message` → validate connection (cache or `getBusinessConnection`): owner id must equal
    `OwnerTelegramUserId`, enabled, can_reply; otherwise drop + warning (a stranger connecting our bot to their
    account gets nothing). Classify: `sender_business_bot` set → Bot; `from.id == owner` → HumanAgent; else Customer.
    Customer text → `sendChatAction typing` → API → send parts with `business_connection_id`.
  - `edited_business_message` → logged and ignored (no second answer). `deleted_business_messages` → ignored.
  - Ordering: updates processed in `update_id` order, one at a time; **consecutive messages** of the same chat that
    arrive in the same `getUpdates` batch are joined into one question (≤ question limit), answered once (Q7).
  - Idempotency: offset advanced only after completion; each sent part stored as
    `support:update:{id}:part:{n}` (existing `GatewayIdempotencyStore` class, separate file); the API dedupes by
    message id too, so a retried update never makes a second model call or a second reply.
  - Failures: API 5xx/timeout → retry the update with backoff, **max 3 attempts**, then skip and log (the human sees
    the chat anyway); Telegram 429 → wait `retry_after`; 403/400 (chat paused, rights removed) → log, complete.
  - Rate: per-chat 5 messages/minute burst (existing `BurstPerMinute`), per-chat daily limit (Q5), global daily budget.

### Conversations and hand-over

- Conversation key = `tg-support:{business_connection_id}:{chat_id}`; one `SupportConversation` row per key.
  History, allowance and dedupe are all scoped by it, so contexts never mix and no login/link to a Sapio account is
  needed.
- Hand-over (Q2): when a human agent writes in the chat from the support account, AI pauses for that chat for
  `HumanReplyPauseHours` (default 12 h), renewed by each human message. An admin can pause/resume any chat from the new
  admin tab; Telegram's own per-chat "pause bot" also works (Telegram stops sending us that chat).
- While paused, customer messages are recorded (last-seen time) but never answered by AI.

### Settings and switches (all off by default)

| Where | Key (.env → config) | Default |
|---|---|---|
| API | `HELP_ASSISTANT_TELEGRAM_SUPPORT_ENABLED` → `HelpAssistant:TelegramSupport:Enabled` | false |
| API | `…_DAILY_LIMIT_PER_CHAT` (20), `…_HUMAN_REPLY_PAUSE_HOURS` (12), `…_HISTORY_MINUTES` (60), `PUBLIC_SITE_URL` (https://sapioai.ir) | |
| Gateway | `TELEGRAM_SUPPORT_ENABLED`, `TELEGRAM_SUPPORT_BOT_TOKEN`, `TELEGRAM_SUPPORT_OWNER_USER_ID` | false / empty |

Turning it on or off changes neither the website helper (`HelpAssistant:Enabled`) nor the main bot. The model,
key and fallback are the helper's existing ones; usage is told apart by `channel = telegram-support` in the log and on
the admin overview (tokens per channel). No billing call exists in the helper, so no credit is ever charged.

### Database changes (one migration)

1. `help_assistant_interactions`: + `conversation_key text null`, + `source_message_id bigint null`; partial unique
   index `(conversation_key, source_message_id) where source_message_id is not null`; index
   `(conversation_key, created_at)`.
2. New table `telegram_support_conversations`: `id`, `business_connection_id`, `chat_id`, `display_name` (first name
   / @username as Telegram shows it to agents), `ai_state`, `paused_until`, `needs_human`, `last_customer_message_at`,
   `last_human_reply_at`, `created_at`, `updated_at`; unique `(business_connection_id, chat_id)`. Rows idle > 90 days
   are deleted by the existing retention service.

No other table. Connections are not stored (cached in the gateway, re-read with `getBusinessConnection`).

### Admin (owner's rule: compact, tabs)

One new tab «پشتیبانی تلگرام» on the existing help-assistant admin page: list of conversations (name, last message,
state chip, «نیاز به انسان»), filters (state, needs-human, date), pause/resume button per row. The questions tab gets a
channel filter value «تلگرام پشتیبانی»; the overview shows usage per channel.

### Security, abuse, logging

- Prompt injection: unchanged F194 guards (delimited data, no tools, validated JSON, no URLs, known paths only);
  Telegram names/ids are never put in the prompt. The bot cannot reach account data.
- Loop prevention: ignore `sender_business_bot` and owner messages; reply only to customer message ids; one answer per
  message id; per-chat burst limit.
- Logs: outcome, disposition, provider/model, tokens, latency, attempts, hashed conversation key, correlation id —
  never the message text or raw chat id in log lines (text is in the 90-day interaction table, as on the web).

### Test scenarios

Unit: asker key hashing (web unchanged); channel switch matrix (web on/support off and reverse); conversation aggregate
transitions; renderer (HTML escaping, path → link, related links, no extra links, Persian line breaks, split > 4096);
use case: duplicate message id → no second model call; paused → no reply; human reply → pause; bot message → ignore;
non-text → needs-human, no reply; history isolation between two chats of the same connection; history window expiry;
NotInGuide → needs-human. Gateway: update classification; foreign connection dropped; `business_connection_id` sent on
every reply/typing; coalescing in one batch; retry bounds; main bot's `allowed_updates` unchanged.
Integration (PostgreSQL): migration up; unique index dedupe under two concurrent requests; endpoint `ApiClientOnly`
auth; off → empty messages. Regression: all F194 tests unchanged.
Staging/manual (A-1…A-4): connect the bot to the support account, real customer account asks, agent replies → pause,
Telegram in-app pause, edit/delete behaviour.

### Deployment and activation

1. Release API (migration runs on start; switch off). Redeploy the gateway on Linode (manual, via RC) — support worker
   off.
2. BotFather: `@SapioSupportAIBot` → Bot Settings → **Business Mode on**.
3. On `@SapioAI_Support`: Settings → Telegram Business → Chatbots → add `@SapioSupportAIBot`, allow «پاسخ به پیام‌ها»,
   choose which chats (recommended: all non-contacts / new chats). (Telegram Business may require Premium on that
   account — check.)
4. Gateway `.env`: `TELEGRAM_SUPPORT_BOT_TOKEN`, `TELEGRAM_SUPPORT_OWNER_USER_ID`, `TELEGRAM_SUPPORT_ENABLED=true`;
   recreate only the gateway. API `.env`: `HELP_ASSISTANT_TELEGRAM_SUPPORT_ENABLED=true`; `docker compose up -d api`.
5. Test from a second Telegram account; then CHANGELOG line in the next release (switch-off rule).
Rollback: set either switch false (gateway or API); no data migration to undo.

## Alternatives considered

- **Separate gateway container for the support bot** — cleaner process isolation but a second deploy unit on Linode;
  rejected for now (the worker is independent inside the same process and off by default).
- **History kept in the gateway** (file on Linode) — avoids the two columns, but splits the conversation state from
  the log and the admin page; rejected.
- **Separate support log table** — duplicates `help_assistant_interactions`; rejected (zero duplication).
- **Webhook instead of polling** — needs a public HTTPS endpoint on Linode; polling matches today's gateway.

## Open questions for Gate A (recommended answer first)

- **Q1 Where the Telegram side runs:** a second polling worker inside the existing gateway on Linode (recommended) /
  a separate container.
- **Q2 Hand-over:** a human agent's message pauses AI in that chat for 12 h (renewed per message) + pause/resume in the
  admin tab (recommended) / admin tab only / pause until resumed by hand.
- **Q3 Channel note in the one prompt** so «not in guide» says "our colleagues review it here" instead of «/support»,
  and market questions point to @financialcopilot_bot (recommended) / no prompt change, adapter appends a fixed line.
- **Q4 Non-text messages:** no AI reply, flag «نیاز به انسان» (recommended) / one fixed text «فعلاً فقط پیام متنی…».
- **Q5 Limits:** 20 AI answers per chat per day, shared global budget with the website (3000) (recommended) / separate
  global budget for Telegram.
- **Q6 Switch independence:** support works with only its own switch, even if the website helper is off
  (recommended) / requires the website switch on too.
- **Q7 Several messages in a row:** join messages of the same chat from one poll batch into one question
  (recommended) / answer each separately.
- **Q8 Context window:** last 6 turns within 60 minutes; after that a new context (recommended) / 24 hours.

## Assumptions to verify (staging)

- A-1 Owner's manual messages arrive as `business_message` with `from.id` = owner; bot's own have `sender_business_bot`.
- A-2 Telegram's in-app per-chat pause stops delivery to the bot.
- A-3 HTML parse mode works in business replies (links clickable).
- A-4 The support account meets Telegram Business requirements (Premium, if still required).

## Proposed slices (detailed in Gate B)

1. Shared assistant refactor R1–R4 + domain + migration + API endpoint + renderer (backend PR).
2. Gateway support worker (gateway PR; Linode redeploy).
3. Admin tab + channel filter (frontend + admin API PR).
4. Docs: deploy/activation section, handoff, `.env.example`.
