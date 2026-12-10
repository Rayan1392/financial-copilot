# User Story: answer the waiting question when auto-reply is resumed

## Feature Folder
`197-telegram-support-assistant/changes/answer-on-resume`

## Layers / Area
Layers: backend | database | telegram-gateway | frontend
Area: Telegram, Administration

## Priority
P1

## Complexity
M

## Depends On
197-telegram-support-assistant (on develop and in production)

## References
- `specs/197-telegram-support-assistant/changes/answer-on-resume/design-proposal.md` (approved at Gate A, 2026-12-10)
- `specs/197-telegram-support-assistant/user-story.md` (FR-6 pause, D6 60-minute history)
- Code:
  - `SupportConversation` (Domain/HelpAssistant)
  - `AnswerTelegramSupportMessage`
  - `ManageSupportConversation`
  - `ITelegramGatewayClient` / `TelegramGatewayClient`
  - `TelegramGatewayController`
  - `SupportBotPollingWorker`
- Data model: `ConversationDbContext`, table `TelegramSupportConversations`

## Standards Source Of Truth
Obey `.claude/rules/*`.

## User Story
As a Sapio support colleague,
I want «ادامهٔ پاسخ خودکار» to also answer the customer's question that arrived while the chat was paused,
so that a customer who wrote during a pause is not left without an answer when I hand the chat back to the AI.

## Scope
- Remember the last unanswered customer text in a paused chat.
- On resume, answer that text if it is at most 60 minutes old.
- Send the answer through the gateway with the support bot.
- Show the outcome in the admin tab.

## Out Of Scope
- Questions waiting because of the daily limit, non-text messages, and questions older than 60 minutes.
- Answering more than the last waiting question.
- Changes to the main bot.

## Functional Requirements
- FR-1: When a customer text gets no answer because the chat is paused (by a colleague or by an admin), the
  conversation stores it as the waiting question. Stored fields: the joined text, cut to 500 characters, the newest
  source message id, and the time. A newer paused text replaces it.
- FR-2: The waiting question is cleared when:
  - the AI answers in that chat;
  - a colleague (HumanAgent) writes in that chat;
  - the chat is resumed, whatever the resume outcome;
  - retention removes the conversation.
- FR-3: Resume returns one outcome: `answered`, `nothing_waiting`, `too_old` (more than 60 minutes, set by
  `HistoryMinutes`), `limited`, `disabled` (support switch off) or `send_failed`. The chat is resumed in every case.
- FR-4: The answer uses the same `AskHelpAssistant` path as a normal message: same prompt, corpus, 60-minute
  history, per-chat daily limit, global budget, and dedupe by `SourceMessageId`. Only `answered` sends anything.
- FR-5: The API sends the rendered parts through the signed gateway channel, at the new gateway endpoint
  `POST v1/gateway/telegram/support/send`. The gateway sends with the support bot token and `business_connection_id`,
  after the same connection check as polling. It refuses when `TelegramSupport:Enabled` is false.
- FR-6: Idempotency keys are the same as polling (`support:{conn}:{chat}:{sourceMessageId}:part:{n}`), so one
  message is never answered twice, even if the customer writes again at the same time.
- FR-7: The admin tab shows the outcome in one line after resume. Possible lines: «پاسخ آخرین پیام فرستاده شد»,
  «پیام منتظری نبود», «پیام قدیمی‌تر از ۶۰ دقیقه است», and so on. The row shows «پیام منتظر» while a question waits.
- FR-8: The log has one line per resume with the outcome, the hashed chat and the timing. It never holds the text.

## Acceptance Criteria
- AC-1: Paused chat, customer asks a question, resume within 60 minutes: the customer gets one answer in that chat,
  and the tab shows «پاسخ آخرین پیام فرستاده شد».
- AC-2: The same as AC-1 with the question older than 60 minutes: nothing is sent, and the outcome is `too_old`.
- AC-3: A colleague answered after the question, then resume: nothing is sent (`nothing_waiting`).
- AC-4: Resume twice: only one answer is sent.
- AC-5: Photo while paused, then resume: nothing is sent, and the chat keeps «نیاز به همکار».
- AC-6: Support switch off in the API or the gateway: resume returns `disabled` and sends nothing.

## Assumptions
- `Telegram__Gateway__*` (`tg-gw.sapioai.ir`, Iran IP only) is configured in production. It has been since
  2026-12-06.
