# Tasks: Answer "what can I ask?" questions with the question list

Status: Gate A: Approved by Kamran on 2026-12-16 — plan proposed, Gate B not approved

## Feature Folder

`121-capability-guidance-and-suggested-actions/changes/capability-questions`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [ ] Depends On features done (121, 183, 186 released).
- [ ] Read `user-story.md`, design proposal, F121 `assistant-greeting-and-help-reply` change.
- [ ] No open question blocks this spec.

## Implementation Tasks

### 1. Intent rules (backend, Application)

- [ ] Add `AssistantHelpIntent` enum and `AssistantHelpIntentRules.Classify`; keep `IsMatch`.
- [ ] Closed lists (lead, preposition, WH, NOUN, VERB, tail, fixed phrases) and the grammar matcher; keep the old
  FollowUps list as fixed phrases; move the "what can you do" group to CapabilityQuestion.

### 2. Reply (backend, Application)

- [ ] `IAssistantHelpReplyComposer.Compose(replyLanguage, intent)`; Persian CapabilityQuestion text from the catalog view
  (topic titles, «(آزمایشی)», slot labels), chips as today + `OpenQuestionCatalog` action.
- [ ] Add `SuggestedActionKind.OpenQuestionCatalog`; executor and follow-up provider pass the intent (classified from the
  original user message).

### 3. Telegram / Bale (backend, Infrastructure)

- [ ] `AppendSuggestedActions` skips `OpenQuestionCatalog`.

### 4. Web (frontend)

- [ ] `message-list.tsx`: `onOpenQuestionCatalog` prop; render `OpenQuestionCatalog` actions only when it is given.
- [ ] Wire it in `m.c.$threadId.tsx` (existing sheet) and desktop `_app.c.$threadId.tsx` / `_app.chat.tsx` (mount the sheet).

### 5. Docs

- [ ] `specs/README.md` change entry; `docs/` capability section for assistant_help if it lists phrases; CHANGELOG
  `[Unreleased]` Changed line (Persian): «حالا با پرسیدن «چی بپرسم؟» یا «چی بلدی؟» فهرست کامل پرسش‌هایی که ساپیو پاسخ می‌دهد را می‌بینید.»

## Tests

- [ ] Unit: `AssistantHelpIntentRules` positive (≥60) / negative (≥40) / regression (all old phrases) cases.
- [ ] Unit: composer CapabilityQuestion text, chips, catalog action, hidden switch-off topic, experimental mark, greeting unchanged.
- [ ] Unit: Telegram renderer skips the catalog action; full-catalog text < 4096 chars.
- [ ] Integration: `AssistantHelpReply121EndpointTests` — «چه بپرسم؟» → list, 0 credits, no model call; «سلام» unchanged.
- [ ] Vitest: message-list renders/hides the catalog action and calls the handler without sending.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green outside `specs/test-baseline.md` (run via RC on the owner's PC if the cloud has no SDK).
- [ ] `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no error beyond baseline.
- [ ] Acceptance criteria in `user-story.md` all checked.
- [ ] Reference docs updated; CHANGELOG `[Unreleased]` line.
- [ ] One PR to develop.
