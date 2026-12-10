# Tasks: Fixed answers for the help assistant's starter questions

Status: Gate A: Approved by Kamran on 2026-12-10 (card «تأیید با پیشنهادها»); Gate B: Approved by Kamran on 2026-12-10 (card «تأیید برنامه»)

## Feature Folder

`194-help-assistant/changes/fixed-starter-answers`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done.
- [x] Read `user-story.md` and the references it lists.
- [x] No open question in `specs/open-questions.md` blocks this spec.

## Implementation Tasks

### 1. Backend catalog and use case

- [x] `HelpFixedAnswers` (Application/AI/HelpAssistant): the three entries, `Starters`, `TryMatch(HelpQuestion)` with
      the AC-3 normalization (`HelpFixedQuestionKey`).
- [x] `HelpOutcomes.FixedAnswer = "fixed_answer"`.
- [x] `AskHelpAssistant.AskAsync`: after the channel check and question hygiene, a match returns through `FinishAsync`
      with disposition `Answered`, the entry's paths, no provider/model, zero usage, 0 attempts; no allowance ticket,
      no breaker, no model.
- [x] `HelpStatus` + `HelpAssistantStatusHttpResponse` gain `Starters` (also when off/guest, empty when off).

### 2. Admin review

- [x] Usage «فراخوانی مدل» excludes `fixed_answer`; list items expose `fixedAnswer` (or outcome) and the questions tab
      and drawer show a «پاسخ ثابت» tag.

### 3. Frontend

- [x] `HelpStatus.starters`; the conversation reads chips from status (remove `HELP_STARTERS`).

## Tests

- [ ] Unit: matching/normalization cases; fixed answer bypasses allowance (limit used up), model (fake asserts no call)
      and breaker; outcome/usage/links stored; every catalog path is a known corpus route; status lists starters.
- [ ] Unit: Telegram support message with a starter text answers with no model call.
- [ ] Unit: admin usage does not count fixed answers as calls.
- [x] Vitest: chips render from status starters; existing help-assistant tests updated.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`
      (cloud env has no .NET SDK: backend build/tests via RC on the owner's PC or CI).
- [x] `npm run lint`, `npm run typecheck`, `npx vitest run` (help-assistant, admin help-assistant) green.
- [x] CHANGELOG [Unreleased] line (Changed) for the instant sample answers.
- [ ] Acceptance criteria verified; PR to develop.
