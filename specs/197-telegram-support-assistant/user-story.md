# User Story: Telegram AI support («پشتیبان هوشمند تلگرام»)

## Feature Folder

`197-telegram-support-assistant`

## Layers / Area

Layers: backend | database | telegram-gateway | frontend (admin tab) | ops
Area: AI | Telegram | Administration | cross-cutting

## Priority

P2

## Complexity

L

## Depends On

194-help-assistant (done, released v1.84.0; admin review PR 101 on develop), 192-support-channels (done)

## References

- `specs/197-telegram-support-assistant/design-proposal.md` (approved at Gate A on 2026-12-09, Q1–Q8 recommended answers)
- `specs/194-help-assistant/user-story.md` (FR numbering of the shared assistant), `specs/194-help-assistant/changes/admin-review/`
- Code: `src/backend/FinancialCopilot.Application/AI/HelpAssistant/*`, `src/backend/FinancialCopilot.Infrastructure/AI/HelpAssistant/*`,
  `src/backend/FinancialCopilot.Infrastructure/Conversations/Persistence/{ConversationDbContext,HelpAssistantInteractionPersistence}.cs`,
  `src/backend/FinancialCopilot.API/Controllers/{HelpAssistantController,TelegramAssistantController,AdminHelpAssistantReviewController}.cs`,
  `src/backend/FinancialCopilot.TelegramGateway/*`, `src/frontend/src/components/admin/help-assistant/*`
- Docs: `docs/deployment/deploy-develop-to-vps.md` ("Deploying TelegramGateway to Linode"), `docs/handoff.md`, `docs/architecture.md`
- Telegram Bot API, Business connections: `business_connection`, `business_message`, `edited_business_message`,
  `deleted_business_messages`, `getBusinessConnection`, `business_connection_id` on `sendMessage` / `sendChatAction`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a visitor who writes to Sapio's official Telegram support account `@SapioAI_Support`,
I want an immediate, correct answer about how to use Sapio in the same chat,
so that I do not wait for a human for questions the guide already answers — while a human can take over any chat.

## Business Context

Support load on `@SapioAI_Support` is mostly "how do I…" questions that the website help assistant (F194) already
answers. The owner wants the same assistant on Telegram with no second prompt, knowledge base or answer logic
("One Help Assistant, Multiple Communication Channels, Zero Duplication"). The Telegram Business bot
`@SapioSupportAIBot` is connected to the support account in Secretary Mode and answers as the account.

## Decisions (Gate A, 2026-12-09)

- D1 (Q1) The Telegram side is a second polling worker inside the existing gateway on Linode (own token, own state files).
- D2 (Q2) A human agent's manual message in a chat pauses AI in that chat for 12 h, renewed by each human message;
  admins can pause/resume any chat from a new admin tab; Telegram's in-app per-chat pause also works.
- D3 (Q3) The one prompt gets an optional channel note (data, not a second prompt).
- D4 (Q4) Non-text messages get no AI reply and flag the chat «نیاز به پشتیبان انسانی».
- D5 (Q5) 20 AI answers per chat per Tehran day; the global daily budget is shared with the website (3000).
- D6 (Q6) Support runs on its own switch, independent of the website switch `HelpAssistant:Enabled`.
- D7 (Q7) Consecutive text messages of one chat in the same `getUpdates` batch are joined and answered once.
- D8 (Q8) Context = last 6 turns / 3000 chars within 60 minutes of the same conversation.

## Scope

- Shared assistant refactor: asker identity, per-channel switch, conversation columns on the interaction log, channel note.
- API endpoint for support messages, the use case, the `SupportConversation` aggregate + repository, Telegram renderer.
- Migration: two nullable columns + indexes on `help_assistant_interactions`; new table `telegram_support_conversations`.
- Gateway support worker, parametrised Telegram client, business update models.
- Admin tab «پشتیبانی تلگرام» (list, filters, pause/resume) + channel filter and per-channel usage on existing tabs.
- Docs: activation and deploy steps, `.env.example`, handoff switch table.

## Out Of Scope

- Answering photos/voice/files (D4), payments or account-specific questions, linking Telegram to a Sapio account.
- Changing the main bot `@financialcopilot_bot`, the website helper UI, or the corpus content.
- Webhook mode, multiple support accounts (one configured owner id), auto-translation.
- Notifying agents of «نیاز به انسان» outside the admin tab (→ backlog).

## Functional Requirements

1. FR-1 Shared core: `AskHelpAssistant` answers both the website and Telegram support with the same prompt, corpus,
   model transport, retries, breaker, validation and interaction log. Website requests to the model are unchanged.
2. FR-2 Asker identity: `HelpAsker.SignedIn(userId)` (web/mobile, stored key unchanged) or
   `HelpAsker.Conversation(conversationKey)` (Telegram support, no Sapio account needed). Allowance, feedback and log
   use the asker key; `UserId` is null for Telegram rows.
3. FR-3 Channel switch: channel `telegram-support` is served only when `HelpAssistant:TelegramSupport:Enabled` is true,
   whatever `HelpAssistant:Enabled` is; web/mobile keep using `HelpAssistant:Enabled`. Off → no model call.
4. FR-4 Channel note: when the channel is `telegram-support`, a fixed Persian note travels with the data: the user is in
   Sapio's Telegram support; for «not in guide» say our support colleagues will review it in this chat (instead of
   `/support`); market/data questions go to the bot @financialcopilot_bot or the website chat. Rules, corpus and JSON
   contract are unchanged.
5. FR-5 Endpoint `POST api/v1/telegram/support/messages` (`ApiClientOnly`) accepts one classified business message
   (connection id, chat id, message ids, author role Customer | HumanAgent | Bot, text or non-text flag, display name,
   sent time) and returns the messages to send (`text`, `parseMode = HTML`, `partNumber`) and a status.
6. FR-6 Use case order: Bot → ignore. HumanAgent → record human reply, pause 12 h (D2), no reply. Customer → load or
   create conversation → paused → record, no reply → non-text → needs-human, no reply → duplicate message id → re-render
   stored answer, no model call → read history (D8) → ask the shared assistant → NotInGuide → needs-human → render.
7. FR-7 Dedupe: one interaction per `(conversation_key, source_message_id)` enforced by a unique index; a concurrent
   duplicate returns the stored answer.
8. FR-8 History isolation: history is read only for the same conversation key
   (`tg-support:{business_connection_id}:{chat_id}`), only `answered` rows, newest within 60 min, capped as on the web.
9. FR-9 Renderer: HTML-escape the answer, turn each validated `/path` into a link to `PublicSiteUrl + path`, append
   «صفحه‌های مرتبط:» with the answer's `HelpLink` labels as links, keep line breaks and numbering, split into parts
   ≤ 4096 characters on paragraph/line boundaries; never add a link that is not in the validated answer or its links.
   Telegram commands of the main bot stay plain text.
10. FR-10 Fixed texts (limit reached, assistant unavailable) are rendered the same way; on limit/unavailable the chat
    is flagged needs-human.
11. FR-11 Gateway support worker: off unless `TelegramSupport:Enabled`; `getUpdates` with
    `allowed_updates = [business_connection, business_message, edited_business_message, deleted_business_messages]`;
    own offset and idempotency files; main worker and its `allowed_updates` unchanged.
12. FR-12 Connection check: a business message is processed only when its connection's owner id equals
    `TelegramSupport:OwnerTelegramUserId`, `is_enabled` and `rights.can_reply` (from the `business_connection` update
    cache or `getBusinessConnection`, cached 10 min); otherwise dropped with a warning.
13. FR-13 Classification: `sender_business_bot` set → Bot; `from.id == owner` → HumanAgent; else Customer.
    `edited_business_message` and `deleted_business_messages` → logged and ignored.
14. FR-14 Delivery: before calling the API for a customer text the worker sends `typing` with the connection id; each
    returned part is sent with `sendMessage(business_connection_id, chat_id, parse_mode=HTML)` and stored in the
    idempotency file as `support:update:{id}:part:{n}`.
15. FR-15 Coalescing (D7): customer text messages of one chat in one batch are joined (newline) into one request
    carrying all message ids; the stored source message id is the last one; total length capped by `MaxQuestionLength`
    (oldest parts dropped first).
16. FR-16 Failures: API timeout/5xx/429 → the update is retried with backoff up to 3 attempts, then completed with an
    error log; Telegram 429 → wait `retry_after` (capped 30 s) and retry; Telegram 400/403 → log, complete.
17. FR-17 Limits: 20 answers per conversation per Tehran day (D5) through the existing allowance; shared global budget;
    the existing per-minute burst limit per conversation (5/min) is applied in the use case.
18. FR-18 Admin tab «پشتیبانی تلگرام» on `/admin?section=help-assistant&tab=telegram`: compact table (name, last
    customer message, state chip, needs-human chip, answers today), filters (state, needs-human, date range), per-row
    «توقف پاسخ خودکار» / «فعال‌سازی دوباره»; resume also clears needs-human. Questions tab: channel filter value
    «پشتیبانی تلگرام»; overview: answers and tokens per channel.
19. FR-19 Retention: conversations idle > `RetentionDays` (90) are deleted by the existing retention service.

## Data / Schema

`ConversationDbContext`:

- `help_assistant_interactions` (`HelpAssistantInteractionRow`): + `conversation_key varchar(200) null`,
  + `source_message_id bigint null`; unique index `(conversation_key, source_message_id)` filtered
  `source_message_id is not null`; index `(conversation_key, created_at)`.
- New `telegram_support_conversations` (`TelegramSupportConversationRow`): `id uuid pk`, `business_connection_id
  varchar(200)`, `chat_id bigint`, `display_name varchar(200)`, `ai_state varchar(32)` (`Active`, `PausedByHumanReply`,
  `PausedByAdmin`), `paused_until timestamptz null`, `needs_human bool`, `last_customer_message_at timestamptz null`,
  `last_human_reply_at timestamptz null`, `created_at`, `updated_at`; unique `(business_connection_id, chat_id)`;
  index `(updated_at)`.
- Migration `AddTelegramSupportConversations` (additive only; rollback = drop table/columns).

## API

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| POST | `api/v1/telegram/support/messages` | `TelegramSupportMessageRequest` | `TelegramSupportMessageResult { status, messages[] }` | `ApiClientOnly`; status `answered`, `ignored`, `paused`, `needs_human`, `duplicate`, `disabled` |
| GET | `api/v1/admin/help-assistant/telegram-conversations` | filters, page | page of conversations | DataAdmin |
| POST | `api/v1/admin/help-assistant/telegram-conversations/{id}/pause` · `/resume` | — | 204 | DataAdmin, audited in log |

Existing `interactions` and `summary` admin endpoints get an optional `channel` filter / per-channel totals.

## AI Query Path

None on the analysis chat. The help assistant (F194) is outside the V1/V2 chat routing; no tools, no credits.

## UI

Admin only (Persian, RTL, compact, tabs — owner's rule). Telegram replies: Persian text in HTML parse mode, clickable
links to `https://sapioai.ir/...`.

## Non-Functional Requirements

- Token only in the gateway `.env` (`TELEGRAM_SUPPORT_BOT_TOKEN`); never logged or committed.
- Logs: outcome, disposition, provider/model, tokens, latency, attempts, hashed conversation key, correlation id — no
  message text, no raw chat id.
- Outbound timeouts: API call from gateway uses existing `RequestTimeoutSeconds`; model calls unchanged (F194 timeouts).
- Sequential processing per bot keeps order; bounded retries; finite state files (idempotency file pruned as today).

## Acceptance Criteria

- [ ] AC-1 A customer text to `@SapioAI_Support` reaches the API through the support bot (gateway test + staging).
- [ ] AC-2 The answer is produced by `AskHelpAssistant` with the website prompt/corpus/model (unit test asserts the
      same messages apart from the channel note; web request unchanged).
- [ ] AC-3 The reply is sent with the same `business_connection_id` and `chat_id` (gateway test).
- [ ] AC-4 Links in the answer are kept and clickable; no other link appears (renderer tests).
- [ ] AC-5 A follow-up question within 60 min gets the previous turns of that chat only (use-case + integration test).
- [ ] AC-6 A repeated update/message id causes no second model call and no second reply (use-case, integration, gateway tests).
- [ ] AC-7 Two chats on the same connection never share context, allowance or dedupe (tests).
- [ ] AC-8 A human agent's message pauses AI for that chat; admin pause/resume works (tests + staging).
- [ ] AC-9 Bot's own messages and edits/deletions never trigger a reply (gateway tests).
- [ ] AC-10 Non-text → no reply, chat flagged needs-human.
- [ ] AC-11 Switches off → no model call, no reply; website helper and main bot unaffected by either switch (tests).
- [ ] AC-12 Telegram usage visible separately (channel `telegram-support`); no billing call (architecture/unit test).
- [ ] AC-13 Existing F194 unit/integration tests pass unchanged; new unit + integration tests added.

## Assumptions

- A-1…A-4 from the design proposal are verified in the staging test before the switches go on in production.
