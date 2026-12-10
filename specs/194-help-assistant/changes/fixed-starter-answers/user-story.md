# User Story: Fixed answers for the help assistant's starter questions

## Feature Folder

`194-help-assistant/changes/fixed-starter-answers`

## Layers / Area

Layers: backend | frontend
Area: AI | Telegram | Administration

## Priority

P2

## Complexity

S

## Depends On

194-help-assistant, 197-telegram-support-assistant

## References

- `specs/194-help-assistant/changes/fixed-starter-answers/design-proposal.md` (approved at Gate A 2026-12-10)
- `specs/194-help-assistant/user-story.md` (FR-4 answer shape, FR-7 allowances, FR-10 interaction log)
- `src/backend/FinancialCopilot.Application/AI/HelpAssistant/AskHelpAssistant.cs`
- `src/backend/FinancialCopilot.Application/AI/HelpAssistant/ProductGuideHelpCorpus.cs` (route labels)
- `src/frontend/src/components/app/help-assistant/help-assistant-conversation.tsx` (starter chips)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user opening the help assistant,
I want the sample questions to be answered at once,
so that I do not wait for, or spend a free question on, an answer that is always the same.

As the owner, I want those answers to cost no model call.

## Scope

- A code-owned catalog of fixed questions and answers (text + page paths) in the help assistant use case.
- `AskHelpAssistant` answers a question that matches a catalog entry without the allowance or the model.
- The status endpoint returns the catalog's questions as the panel's starter chips.
- Typed text that matches exactly, and Telegram support messages that match, get the same fixed answer.
- Admin review: fixed answers count as «پاسخ داد», are not counted as model calls, and carry a «پاسخ ثابت» tag.

## Out Of Scope

- Fuzzy or semantic matching of paraphrases (they keep going to the AI).
- Editing the fixed texts from the admin panel (backlog).
- Any change to the analysis chat or the Feature 186 guide answer.

## Acceptance Criteria

1. AC-1 Tapping any of the three starter chips shows the fixed answer and its page chips; no model call is made
   (no provider/model on the stored interaction, 0 tokens, 0 attempts, outcome `fixed_answer`).
2. AC-2 The fixed answer does not lower `remainingToday` and is given even when the daily or global allowance is
   used up, or the model breaker is open.
3. AC-3 Matching ignores Arabic ي/ك vs Persian ی/ک, ZWNJ vs space, repeated spaces, and a trailing «؟», «?» or «.»;
   any other difference goes to the AI as today.
4. AC-4 A Telegram support customer who sends a starter question gets the fixed answer through the existing renderer.
5. AC-5 The status response lists the starters in catalog order; the panel shows exactly those chips.
6. AC-6 Every page path of the catalog is a known corpus route (unit test); the links show the corpus labels.
7. AC-7 👍/👎 works on a fixed answer; admin review shows it under «پاسخ داد» with a «پاسخ ثابت» tag and does not
   count it in «فراخوانی مدل».
8. AC-8 With the help assistant switched off for a channel, behaviour is unchanged (404 / silent), fixed answers too.

## Assumptions

- Texts are the owner's pasted AI answers (Gate A Q4), with the links /chat + /options-guide, /telegram-link, /profile.
- The burst limit (per-minute, controller) still applies to fixed answers.
