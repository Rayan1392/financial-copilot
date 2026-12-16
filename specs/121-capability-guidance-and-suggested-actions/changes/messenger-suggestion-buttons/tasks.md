# Tasks: Suggestion buttons in Telegram and Bale

Status: Gate A: Approved by Kamran on 2026-12-16 — plan proposed, Gate B not approved

## Feature Folder

`121-capability-guidance-and-suggested-actions/changes/messenger-suggestion-buttons`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [ ] The features in `Depends On` are done.
- [ ] Read `user-story.md` and its references.
- [ ] No open question in `specs/open-questions.md` blocks this spec.

## Implementation Tasks

### 1. Shared suggestion selection and callback data (Application/Telegram)

- [ ] `MessengerSuggestions.Presented(...)`: one owner of "which suggestions are shown" (drop catalog, cap by card type), used by renderer and adapter.
- [ ] `SuggestionCallbacks`: `sg1:` build/parse (base64url Guids, index), `IsSuggestionAction`, ≤ 64-byte guarantee.
- [ ] Number-reply parser (1–9, Latin/Persian/Arabic digits, optional «.»/«)»).

### 2. Renderer

- [ ] `AppendSuggestedActions` stops writing the list; renderer puts suggestion buttons on the last part (photo or text) after existing actions, using `response.ConversationId` / `AssistantMessageId`; none when ids are empty.

### 3. Adapter

- [ ] `RenderResponse`: paging buttons appended to existing first-part actions.
- [ ] `HandleCallbackAsync`: `sg1:` → ownership check, load message, pick suggestion, `AnswerQuestionAsync` with `SuggestedActionId`; not-available message otherwise.
- [ ] Bare-number reply in the message path (bound conversation, latest assistant message ≤ 24 h).
- [ ] «❓ {question}» first line for both paths.
- [ ] Activity tags for outcomes (no question text).

### 4. Gateway

- [ ] `TelegramGatewayPollingWorker`: `sg1:` callbacks answered before the primary call.

### 5. Docs and release notes

- [ ] `docs/` Telegram/Bale bot section: suggestion buttons + number reply.
- [ ] CHANGELOG `[Unreleased]` Changed line (Persian).
- [ ] Release note for the handoff: Linode Telegram gateway rebuild; `bale-gateway` rebuilt by prod deploy.

## Tests

- [ ] Renderer: buttons on photo and on last text part, no numbered list, existing actions kept, callback ≤ 64 bytes.
- [ ] Adapter: button answers the question with `SuggestedActionId`; foreign actor/tenant rejected; malformed/missing → message, 0 credit; number reply inside/outside 24 h and out of range; «❓» line.
- [ ] Paging + suggestions on a one-part answer keep both.
- [ ] Gateway: `sg1:` answered first.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] Acceptance criteria in `user-story.md` all checked.
- [ ] Reference docs updated.
- [ ] Persian line under `## [Unreleased]` in `CHANGELOG.md`.
- [ ] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`.
