# Tasks: Answer "what can I ask?" questions with the question list

Status: Gate A: Approved by Kamran on 2026-12-16 · Gate B: Approved by Kamran on 2026-12-16 (card «تأیید برنامه»)

## Feature Folder

`121-capability-guidance-and-suggested-actions/changes/capability-questions`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On features done (121, 183, 186 released).
- [x] Read `user-story.md`, design proposal, F121 `assistant-greeting-and-help-reply` change.
- [x] No open question blocks this spec.

## Implementation Tasks

### 1. Intent rules (backend, Application)

- [x] Add `AssistantHelpIntent` enum and `AssistantHelpIntentRules.Classify`; keep `IsMatch`.
- [x] Closed lists (lead, preposition, WH, NOUN, VERB, tail, fixed phrases) and the grammar matcher; keep the old
  FollowUps list as fixed phrases; move the "what can you do" group to CapabilityQuestion.

### 2. Reply (backend, Application)

- [x] `IAssistantHelpReplyComposer.Compose(replyLanguage, intent)`; Persian CapabilityQuestion text from the catalog view
  (topic titles, «(آزمایشی)», slot labels), chips as today + `OpenQuestionCatalog` action.
- [x] Add `SuggestedActionKind.OpenQuestionCatalog`; executor and follow-up provider pass the intent (classified from the
  original user message).

### 3. Telegram / Bale (backend, Infrastructure)

- [x] `AppendSuggestedActions` skips `OpenQuestionCatalog`.

### 4. Web (frontend)

- [x] `message-list.tsx`: `onOpenQuestionCatalog` prop; render `OpenQuestionCatalog` actions only when it is given.
- [x] Wire it in `m.c.$threadId.tsx` (existing sheet) and desktop `_app.c.$threadId.tsx` / `_app.chat.tsx`.
  Deviation: the phone sheet is a bottom drawer built for the phone, so on the desktop «همهٔ پرسش‌ها» goes to the new-chat
  page with its catalog opened (router state `openQuestionCatalog`, `NewChatHome.openRequest`) instead of mounting the sheet.

### 5. Docs

- [x] `specs/README.md` change entry; `docs/` capability section for assistant_help if it lists phrases; CHANGELOG
  `[Unreleased]` Changed line (Persian): «حالا با پرسیدن «چی بپرسم؟» یا «چی بلدی؟» فهرست کامل پرسش‌هایی که ساپیو پاسخ می‌دهد را می‌بینید.»

## Tests

- [x] Unit: `AssistantHelpIntentRules` positive (≥60) / negative (≥40) / regression (all old phrases) cases.
- [x] Unit: composer CapabilityQuestion text, chips, catalog action, hidden switch-off topic, experimental mark, greeting unchanged.
- [x] Unit: Telegram renderer skips the catalog action; full-catalog text < 4096 chars.
- [x] Integration: `AssistantHelpReply121EndpointTests` — «چه بپرسم؟» → list, 0 credits, no model call; «سلام» unchanged.
- [x] Vitest: message-list renders/hides the catalog action and calls the handler without sending.

## Definition Of Done

- [~] `dotnet test src/backend/FinancialCopilot.sln --configuration Release`: see the PR for the run; the 7 `FollowUpSuggestionPipeline121EndpointTests` failures also fail on develop 37f9aa5 without this change.
- [x] Touched frontend files lint-clean and add no type error (repo-wide lint/typecheck errors are pre-existing); affected Vitest files green.
- [x] Acceptance criteria in `user-story.md` all checked.
- [x] Reference docs updated; CHANGELOG `[Unreleased]` line.
- [x] One PR to develop.
