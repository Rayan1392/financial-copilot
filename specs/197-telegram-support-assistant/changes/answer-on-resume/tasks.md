# Tasks: answer the waiting question when auto-reply is resumed

Status: Gate A: Approved by Kamran on 2026-12-10 — plan proposed, Gate B not approved

## Feature Folder
`197-telegram-support-assistant/changes/answer-on-resume`

## Before Starting
- [ ] This file's `Status:` line records Gate B approval by the owner.
- [ ] Read `user-story.md` and its references.

## Implementation Tasks (one PR into develop)

### 1. Domain and database
- [ ] 1.1 `SupportConversation`:
  - `WaitingQuestion` value (text ≤ 500, source message id, since).
  - `RememberWaitingQuestion`, `TakeWaitingQuestion(now, maxAge)` returning a question or a reason.
  - Cleared in `RecordHumanReply` and when an answer is recorded.
- [ ] 1.2 EF mapping: 3 nullable columns. Migration `AddTelegramSupportWaitingQuestion` (ConversationDbContext).

### 2. Application
- [ ] 2.1 `AnswerTelegramSupportMessage`:
  - On the paused branch, remember the text (text only).
  - Clear it on `answered`.
  - Extract the answer step so resume reuses it.
- [ ] 2.2 `ITelegramSupportSender` port with `SendAsync(conn, chat, parts, sourceMessageId)`.
- [ ] 2.3 `ManageSupportConversation.ResumeAsync`:
  - Returns `SupportResumeOutcome`.
  - Resumes the chat, takes the waiting question, answers it via the shared step, and sends via the port.
  - Re-reads the conversation before sending (newer message → skip).

### 3. Infrastructure, API and gateway
- [ ] 3.1 `TelegramGatewayClient.SendSupportMessageAsync` → `v1/gateway/telegram/support/send`, on the existing
  signed channel. Implement `ITelegramSupportSender` with it.
- [ ] 3.2 Gateway endpoint: authenticator, idempotency, and the support bot `TelegramApiClient`.
  - Connection check shared with polling.
  - Refused when support is off.
- [ ] 3.3 Admin API: `POST {id}/resume` returns `{ outcome }`. List items add `hasWaitingQuestion`.

### 4. Frontend
- [ ] 4.1 Telegram tab:
  - One outcome line after resume.
  - «پیام منتظر» chip on rows.
  - Vitest.

## Tests
- [ ] Unit:
  - Aggregate (remember, clear, age).
  - Use case outcomes (answered, too_old, nothing_waiting, limited, disabled, send_failed, newer message).
  - Gateway endpoint (auth, switch off, connection refused, idempotent).
- [ ] Integration (PostgreSQL): migration round trip, and resume end to end with a fake sender.
- [ ] Frontend: outcome line and chip.

## Definition Of Done
- [ ] Build green; unit, architecture and relevant integration tests green, with no failure outside
  `specs/test-baseline.md`.
- [ ] `has-pending-model-changes` reports none for ConversationDbContext.
- [ ] Frontend lint (touched files), tests and build green.
- [ ] Docs:
  - The resume behaviour in `docs/deployment/deploy-develop-to-vps.md` (F197 section).
  - The gateway image must be rebuilt on Linode at release.
- [ ] No CHANGELOG line until F197's own line ships.

## Rollout
- R1 Release API (migration runs).
- R2 Rebuild the gateway on Linode (new endpoint).
- R3 Owner checks AC-1 in production.
