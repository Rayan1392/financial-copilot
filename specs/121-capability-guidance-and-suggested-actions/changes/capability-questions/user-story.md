# User Story: Answer "what can I ask?" questions with the question list

## Feature Folder

`121-capability-guidance-and-suggested-actions/changes/capability-questions`

## Layers / Area

Layers: backend | frontend
Area: AI · Conversations · Telegram

## Priority

P2

## Complexity

M

## Depends On

121-capability-guidance-and-suggested-actions (change `assistant-greeting-and-help-reply`), 183-askable-question-catalog, 186-sapio-product-guide

## References

- `specs/121-capability-guidance-and-suggested-actions/changes/capability-questions/design-proposal.md` (approved at Gate A, 2026-12-16)
- `specs/121-capability-guidance-and-suggested-actions/changes/assistant-greeting-and-help-reply/` (today's help reply)
- `specs/183-askable-question-catalog/` (catalog content and visibility)
- Code: `AssistantHelpIntentRules`, `AssistantHelpReplyComposer`, `AssistantHelpCapabilityExecutor`, `AssistantHelpFollowUpProvider`,
  `ConversationDialogueGate.TryPrepareAssistantHelpAsync` (`ConversationTaskStateContracts.cs`), `SuggestedActionKind`
  (`CapabilityGuidanceContracts.cs`), `TelegramAssistantResponseRenderer.AppendSuggestedActions`,
  frontend `message-list.tsx`, `question-catalog-sheet.tsx`, routes `m.c.$threadId.tsx`, `_app.c.$threadId.tsx`, `_app.chat.tsx`
- No data model change.

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user who does not know what to ask,
I want to type «چی بپرسم؟»، «چی بلدی؟»، «به چه پرسش‌هایی پاسخ میدی؟» or a similar wording,
so that I get the list of questions Sapio answers today, for free, in web, Telegram and Bale.

## Business Context

New users type these questions before anything else. Today only a few exact wordings reach the help reply; the rest
(«چه بپرسم؟», even the app's own headline) fall to the model and get the F186 generic guide answer. The question list
already exists (F183 catalog) but is only reachable by a button.

## Scope

- Replace the exact "what can I ask" phrase list with a closed-list token grammar (design proposal §1).
- Classify a help message as Greeting / Introduction / CapabilityQuestion; Greeting and Introduction keep today's reply.
- "What can you do" wordings («چی بلدی»، «چه کارهایی بلدی»، «چیکار میتونی بکنی»، "what can you do") move from
  Introduction to CapabilityQuestion; «کی هستی»، «خودت را معرفی کن» stay Introduction.
- CapabilityQuestion reply: the visible F183 catalog grouped by topic, plus one runnable chip per topic (as today), plus
  one «همهٔ پرسش‌ها» action (web only) that opens the existing catalog sheet.
- Telegram/Bale: the same text and example suggestions; the «همهٔ پرسش‌ها» action is not listed there.

## Out Of Scope

- Any model call or LLM fallback for wordings the grammar misses (they keep the F186 guide answer).
- Changes to F186, F189 rewrite, F194 help assistant, catalog content, billing.
- English reply shape (English keeps today's reply for all three kinds).

## Functional Requirements

1. `AssistantHelpIntentRules.Classify(message)` returns `None | Greeting | Introduction | CapabilityQuestion`;
   `IsMatch` stays as `Classify(...) != None`. Limits unchanged: whole message, ≤80 chars, after normalization.
2. CapabilityQuestion grammar (all tokens from closed lists; any other token → no match):
   `[lead*] [به|درباره|راجع به]? WH [NOUN]? VERB [tail*]`, plus fixed phrases. Lists as in the design proposal §1,
   colloquial and formal forms. Market nouns (سهم، نماد، صندوق، شرکت، …) are never in NOUN, so a symbol or a market
   word always breaks the match (no symbol lookup needed).
3. Fixed phrases include the app's own texts «الان به چه پرسش‌هایی پاسخ می‌دهم؟» and «پرسش‌هایی که الان پاسخ می‌دهم»
   and today's FollowUps list (kept, so nothing that matches today stops matching).
4. Gate order unchanged: after unavailable-topic, before the model; never answers a pending question; never writes task state.
5. Persian CapabilityQuestion text:
   intro line «الان به N پرسش در M موضوع پاسخ می‌دهم:», then per visible topic a title line (with «(آزمایشی)» when the
   topic has an experimental note) and one bullet per question in display form with the slot shown as «نماد»/«صندوق»/
   «قرارداد» (same labels as the web catalog), then «برای پرسیدن، روی یکی از نمونه‌ها بزنید یا نام نماد را جای «نماد» بنویسید.»
6. Actions: one `ShowCapabilityHelp` chip per topic (first question with its example, as today) + one action of a new
   kind `OpenQuestionCatalog` labeled «همهٔ پرسش‌ها» (message = the label; web opens the sheet instead of sending).
7. Telegram/Bale renderer skips `OpenQuestionCatalog` actions; text stays under the 4096-char message limit (test with
   the full catalog; if ever over, the renderer's existing split applies).
8. Outcome stays `InformationalReply`, 0 credits; telemetry and follow-up provider unchanged.

## API (if any)

No new route. `SuggestedAction.kind` gains the value `OpenQuestionCatalog` (additive; older clients render it as a chip
that sends «همهٔ پرسش‌ها», which matches the grammar and returns the same list — harmless).

## AI Query Path (if any)

V2 `assistant_help` gate route only. No model, no tools.

## UI (if any)

- Web/PWA/Mini App: in `message-list.tsx`, an action of kind `OpenQuestionCatalog` calls a new optional
  `onOpenQuestionCatalog` prop; hidden when the page gives no handler. Mobile thread route opens its existing
  `QuestionCatalogSheet`; the desktop thread route opens the new-chat page with its catalog open.
- Telegram/Bale: plain text list + numbered example suggestions as today.

## Non-Functional Requirements

No outbound call, no allocation beyond the catalog read. Grammar matching is O(tokens).

## Acceptance Criteria

- [x] AC-1 Each of ≥60 positive wordings (incl. «چی بپرسم»، «چه بپرسم؟»، «چی بلدی»، «به چه پرسش‌هایی پاسخ میدی»،
  «به چه سوالایی جواب میدی»، «چه سوالاتی میتونم بپرسم»، «ازت چی بپرسم؟»، «سلام، چه بپرسم؟»، «الان به چه پرسش‌هایی پاسخ می‌دهم؟»،
  «چه امکاناتی داری») classifies as CapabilityQuestion.
- [x] AC-2 Each of ≥40 negative wordings (incl. «چه سهمی بخرم»، «کدوم صندوق جواب میده»، «چی بپرسم درباره فولاد»،
  «اختیار معامله کجاست؟»، «فولاد چطوره»، «چه سهمی سه‌سبز است»، real questions from the 2026-12-10 answer-gaps list)
  classifies as None.
- [x] AC-3 Every phrase that matched before still matches (greetings and introductions keep their kind except the
  "what can you do" group, which becomes CapabilityQuestion).
- [x] AC-4 «سلام» and «کی هستی» get today's reply, unchanged.
- [x] AC-5 «چه بپرسم؟» through the chat endpoint returns the grouped list of all visible topics/questions, one chip per
  topic and one `OpenQuestionCatalog` action, 0 credits, no model call.
- [x] AC-6 A topic whose switch is off (e.g. technical) does not appear; an experimental topic shows «(آزمایشی)».
- [x] AC-7 Telegram rendering has the list, the example suggestions, no «همهٔ پرسش‌ها» line, and fits one message.
- [x] AC-8 Web: the «همهٔ پرسش‌ها» chip opens the catalog (phone: the sheet; desktop: the new-chat page with the catalog open) and sends nothing. Owner checks on a real device after release.

## Assumptions

- The full catalog (~34 questions) is fine as chat text; the owner asked for the list.
- English keeps today's reply (no English owner request).
