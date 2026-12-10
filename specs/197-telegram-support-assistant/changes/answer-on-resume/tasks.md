# Tasks: answer the waiting question when auto-reply is resumed

Status: Gate A: Approved by Kamran on 2026-12-10 — Gate B: Approved by Kamran on 2026-12-10 (card «تأیید پلن»)

## Feature Folder
`197-telegram-support-assistant/changes/answer-on-resume`

## Before Starting
- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Read `user-story.md` and its references.

## Implementation Tasks (one PR into develop)

### 1. Domain and database
- [x] 1.1 `SupportConversation`:
  - `WaitingQuestion` value (text ≤ 500, source message id, since).
  - `RememberWaitingQuestion`, `TakeWaitingQuestion(now, maxAge)` returning a question or a reason.
  - Cleared in `RecordHumanReply` and when an answer is recorded.
- [x] 1.2 EF mapping: 3 nullable columns. Migration `AddTelegramSupportWaitingQuestion` (ConversationDbContext).

### 2. Application
- [x] 2.1 `AnswerTelegramSupportMessage`:
  - On the paused branch, remember the text (text only).
  - Clear it on `answered`.
  - Extract the answer step so resume reuses it.
- [x] 2.2 `ITelegramSupportSender` port with `SendAsync(conn, chat, parts, sourceMessageId)`.
- [x] 2.3 `ManageSupportConversation.ResumeAsync`:
  - Returns `SupportResumeOutcome`.
  - Resumes the chat, takes the waiting question, answers it via the shared step, and sends via the port.
  - Re-reads the conversation before sending (newer message → skip).

### 3. Infrastructure, API and gateway
- [x] 3.1 `TelegramGatewayClient.SendSupportMessageAsync` → `v1/gateway/telegram/support/send`, on the existing
  signed channel. Implement `ITelegramSupportSender` with it.
- [x] 3.2 Gateway endpoint: authenticator, idempotency, and the support bot `TelegramApiClient`.
  - Connection check shared with polling.
  - Refused when support is off.
- [x] 3.3 Admin API: `POST {id}/resume` returns `{ outcome }`. List items add `hasWaitingQuestion`.

### 4. Frontend
- [x] 4.1 Telegram tab:
  - One outcome line after resume.
  - «پیام منتظر» chip on rows.
  - Vitest.

## Tests
- [x] Unit:
  - Aggregate (remember, clear, age).
  - Use case outcomes (answered, too_old, nothing_waiting, limited, disabled, send_failed, newer message).
  - Gateway endpoint (auth, switch off, connection refused, idempotent).
- [x] Integration (PostgreSQL): migration round trip, and resume end to end with a fake sender.
- [x] Frontend: outcome line and chip.

## Definition Of Done
- [x] Build green; unit, architecture and relevant integration tests green, with no failure outside
  `specs/test-baseline.md`.
- [x] `has-pending-model-changes` reports none for ConversationDbContext.
- [x] Frontend lint (touched files), tests and build green.
- [x] Docs:
  - The resume behaviour in `docs/deployment/deploy-develop-to-vps.md` (F197 section).
  - The gateway image must be rebuilt on Linode at release.
- [x] No CHANGELOG line until F197's own line ships.

## Deviations (reported in the PR)
- `TakeWaitingQuestion(now)` returns the question and the use case checks its age with `IsFresh`, instead of one call
  returning "a question or a reason".
- Extra outcome `superseded`: the customer wrote again (or the chat was paused again) while the answer was prepared.
  FR-3's list had no name for the re-read case of tasks 2.3.
- A photo or other non-text while paused now marks «نیاز به همکار» and clears the waiting text. Resume still clears
  «نیاز به همکار», as before (the admin has looked at the chat), so AC-5 holds for "nothing is sent".
- The resume log line is written by the admin controller (Application has no logger).
- Includes PR 117 (merged into this branch) because the connection rule moved into the shared `SupportConnectionGuard`.

## Rollout
- R1 Release API (migration runs).
- R2 Rebuild the gateway on Linode (new endpoint).
- R3 Owner checks AC-1 in production.
