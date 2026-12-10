# Change: answer the last waiting customer message on «ادامهٔ پاسخ خودکار»

Status: Approved (Gate A) by Kamran on 2026-12-10 (card «تأیید با پیشنهادهای پیش‌فرض»: Q1 60 minutes, Q2 paused chats only). Owner chose the behaviour on 2026-12-10 (card «بله، به آخرین پیام جواب بدهد»).

## Feature Folder
`197-telegram-support-assistant` (change `answer-on-resume`)

## Layers / Area
backend · database · telegram-gateway · frontend · Telegram, Administration

## Problem
On 2026-12-10, a customer wrote «آپشن چیه» while the chat was paused after a colleague's reply. The owner pressed
«ادامهٔ پاسخ خودکار» and nothing happened. Resume only changes the state, and the next message is answered. The
waiting question was never answered. Today the API keeps no copy of a paused message, and only the gateway can send
to Telegram.

## Proposal
1. **Remember the waiting question.** `SupportConversation` gets `WaitingQuestion` (the joined text, at most
   500 characters), `WaitingSourceMessageId` and `WaitingSince`:
   - Set when a customer **text** arrives and is not answered because the chat is paused.
   - Cleared when the AI answers, when a colleague replies (the human took it), when the chat is resumed and the
     question is answered, or by retention.
   - Not set for photos or other non-text. Those stay «نیاز به همكار».
   - Migration: 3 nullable columns on `TelegramSupportConversations`.
2. **Answer on resume.** `ManageSupportConversation.ResumeAsync`:
   - If a waiting question exists and is at most 60 minutes old (D6 context window, configurable), it runs the same
     `AskHelpAssistant` path as a normal message. That keeps the same daily limit, dedupe by `SourceMessageId`, and
     interaction log.
   - It then sends the rendered parts through the gateway.
   - An older question is not answered: the customer has probably moved on, and the colleague decides.
   - The admin action returns `answered`, `nothing_waiting`, `too_old`, `limited` or `send_failed`. The tab shows it
     in one line, for example «پاسخ آخرین پیام فرستاده شد».
3. **Send through the gateway (API → gateway push).** The API already calls the gateway over the signed HTTPS
   channel `Telegram__Gateway__*` (`tg-gw.sapioai.ir`, Iran IP only) for the main bot.
   - New gateway endpoint: `POST v1/gateway/telegram/support/send`, with `{businessConnectionId, chatId, text,
     parseMode, idempotencyKey}`.
   - Same authenticator and idempotency store.
   - Sent with the **support bot** token and `business_connection_id`.
   - The connection is checked with the same rules as polling (owner, enabled, can_reply).
   - Off when `TelegramSupport:Enabled` is false.
4. **Order and races.** Before sending, the API re-reads the conversation. If the customer wrote again meanwhile, the
   normal path answers the newer message (60-minute history includes the old one), and the resume sends nothing.
   Idempotency key: `support:{conn}:{chat}:{sourceMessageId}:part:{n}`, the same as polling, so a message is never
   answered twice.

## Alternatives
- **Gateway pulls pending replies from the API each poll:** extra calls every second and a new queue. Rejected.
- **Keep the message text in the gateway:** two owners of conversation state. Rejected.

## Risks
- Sends now also start from the API. The signed channel, the Iran IP restriction and the support switch limit them.
- The stored text is customer text: 500 characters at most, cleared once handled, and covered by the existing
  retention.

## Questions (defaults proposed)
- Q1 Age limit for answering on resume: **60 minutes** (same as the history window).
- Q2 Also answer a question that was waiting because of the daily limit (`limited`)? **No.** Only paused chats.

## Plan size
About one PR, with an API migration and a gateway image rebuild on Linode at release.
