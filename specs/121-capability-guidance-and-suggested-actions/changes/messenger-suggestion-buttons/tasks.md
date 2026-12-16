# Tasks: Suggestion buttons in Telegram and Bale

Status: Gate A: Approved by Kamran on 2026-12-16 (21:43 UTC) — Gate B: Approved by Kamran on 2026-12-16 (21:45 UTC, card «تأیید، شروع پیاده‌سازی»)

## Feature Folder

`121-capability-guidance-and-suggested-actions/changes/messenger-suggestion-buttons`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done.
- [x] Read `user-story.md` and its references.
- [x] No open question in `specs/open-questions.md` blocks this spec.

## Implementation Tasks

### 1. Shared suggestion selection and callback data (Application/Telegram)

- [x] `MessengerSuggestions.Presented(...)`: one owner of "which suggestions are shown" (drop catalog, cap by card type), used by renderer and adapter.
- [x] `SuggestionCallbacks`: `sg1:` build/parse (base64url Guids, index), `IsSuggestionAction`, ≤ 64-byte guarantee.
- [x] Number-reply parser (1–9, Latin/Persian/Arabic digits, optional «.»/«)»).

### 2. Renderer

- [x] `AppendSuggestedActions` stops writing the list; renderer puts suggestion buttons on the last part (photo or text) after existing actions, using `response.ConversationId` / `AssistantMessageId`; none when ids are empty.

### 3. Adapter

- [x] `RenderResponse`: paging buttons appended to existing first-part actions.
- [x] `HandleCallbackAsync`: `sg1:` → ownership check, load message, pick suggestion, `AnswerQuestionAsync` with `SuggestedActionId`; not-available message otherwise.
- [x] Bare-number reply in the message path (bound conversation, latest assistant message ≤ 24 h).
- [x] «❓ {question}» first line for both paths.
- [x] Activity tags for outcomes (no question text).

### 4. Gateway

- [x] `TelegramGatewayPollingWorker`: `sg1:` callbacks answered before the primary call.

### 5. Docs and release notes

- [x] `docs/` Telegram/Bale bot section: suggestion buttons + number reply.
- [x] CHANGELOG `[Unreleased]` Changed line (Persian).
- [x] Release note for the handoff: Linode Telegram gateway rebuild; `bale-gateway` rebuilt by prod deploy.

## Tests

- [x] Renderer: buttons on photo and on last text part, no numbered list, existing actions kept, callback ≤ 64 bytes.
- [x] Adapter: button answers the question with `SuggestedActionId`; foreign actor/tenant rejected; malformed/missing → message, 0 credit; number reply inside/outside 24 h and out of range; «❓» line.
- [x] Paging + suggestions on a one-part answer keep both.
- [x] Gateway: `sg1:` answered first.

## Definition Of Done

- [x] `dotnet test` Release: unit (only the 2 env-only `TelegramAssistantResponseRenderer089Tests` + 2 baseline Feature141 fail, same as develop) and architecture green; integration tests not run here (no Postgres; no integration test reads the suggestion list).
- [x] Acceptance criteria in `user-story.md` all checked by unit tests (Bale button data size verified on Bale after deploy).
- [x] Reference docs updated.
- [x] Persian line under `## [Unreleased]` in `CHANGELOG.md`.
- [x] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`.
