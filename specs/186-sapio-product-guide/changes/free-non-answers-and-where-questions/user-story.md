# User Story: Free non-answers and guide answers for "where" questions

## Feature Folder   `186-sapio-product-guide/changes/free-non-answers-and-where-questions`
## Layers / Area    backend · AI, Billing
## Priority         P1
## Complexity       M
## Depends On       186-sapio-product-guide
## References       specs/186-sapio-product-guide/user-story.md, specs/186-sapio-product-guide/guide-content.md (section 8),
##                  src/backend/FinancialCopilot.Infrastructure/AI/OrchestrationV2/Workflow/FinancialCopilotWorkflowDefinition.cs,
##                  src/backend/FinancialCopilot.Application/AI/ProductGuide/, docs/domain-glossary.md

Status: Gate A approved by Kamran on 2026-12-06 (card «تأیید هر دو اصلاح»).

## Story

As a Sapio user, when Sapio cannot answer my question I am not charged, and when I ask where a feature is
(«... کجاست؟», «از کجا پیدا کنم؟», «کدوم قسمت؟») I get the guide's answer, also for a feature Sapio does not offer yet.

## Context (owner's reports, 2026-12-06, after v1.66.0 with the guide switch on)

1. «برای آپشن کدوم قسمت از ساپیو بایستی برم؟» got a correct guide answer but showed «۱ اعتبار مصرف شد»;
   «پرتفوی صندوق‌ها را کجا ببینم؟» showed ۰. Cause (BUG-114): on the agent route the turn is settled in the agent step
   with completion status `Completed` before the outcome step decides the reply. When the agent finds no tool result,
   the outcome is the generic `Unsupported` («این پرسش را نمی‌توانم…»), the agent's prose is discarded, and the user
   still pays. This predates Feature 186 and contradicts guide-content §8 («پرسشی که ساپیو به آن پاسخ نمی‌دهد اعتباری کم نمی‌کند»).
2. «تحلیل تکنیکال را از کجا پیدا کنم؟» got «نام نماد یا شرکت به‌طور قطعی مشخص نشد…» (DisambiguationNeeded), and
   «اختیار معامله کجاست؟» got no guide answer either: the guide only runs on the generic `Unsupported` text.

## Scope

- R1 (BUG-114): an agent-route turn whose outcome will be the generic `Unsupported` (no structured result, intent
  `Unknown`, no Feature 141 answer) settles with completion status `ValidationFailed` (0 credits), the status the semantic
  route already uses for `Unsupported`. Independent of the guide switch. Outcome, reason code, reply and telemetry unchanged.
- R2: a "where" question may get a guide answer over a clarification, disambiguation, no-data or fixed-availability reply when
  all hold: guide switch on; the question has a where-cue (`کجا` as a word or prefix — کجا، کجاست، کجای، از کجا — or
  «کدوم/کدام قسمت»، «کدوم/کدام بخش»، «چه قسمتی»، «چه بخشی»); the frame has no valid company/symbol slot; outcome is not
  `Answered`/`PartialAnswer`; and every existing Feature 186 exclusion (163 offer, report discussion, structured action,
  non-Persian, too long) holds.
- R3: in such a "where" turn the original reply is kept unchanged unless the model answers `AboutSapio` (a
  `NotAboutSapio` answer, a model failure, a timeout or a used-up daily allowance all keep today's reply; no generic text, no link).
  An `AboutSapio` answer replaces the reply and adds the guide link. It counts toward the 20/day allowance and is free.
- R4: the generic-`Unsupported` path of Feature 186 is unchanged.
- R5: one log line per where-cue turn that is not evaluated, with the reason (e.g. `answered_turn`, `symbol_present`), so
  «اختیار معامله کجاست؟»-type misses can be read in production logs. No question text, no user identity.

## Out of Scope

- Changing the routing of any question (the semantic or agent route still decides first).
- Refunds of credits already charged.
- English "where" questions.

## Acceptance Criteria

- AC-1 An agent-route turn that ends in the generic `Unsupported` reply has charge 0 and completion status `ValidationFailed`,
  with the guide switch on and off.
- AC-2 An agent-route turn with a tool result (answer, no-data, clarification) keeps today's completion status and charge.
- AC-3 «تحلیل تکنیکال را از کجا پیدا کنم؟» with a disambiguation outcome and no valid symbol slot gets the model's
  `AboutSapio` answer plus the guide link.
- AC-4 The same turn with `NotAboutSapio`, model failure or used-up allowance keeps the disambiguation text byte for byte.
- AC-5 A where-question with a valid symbol slot («گزارش ماهانه فولاد کجاست؟») and every non-where clarification keep today's reply; the model is not called.
- AC-6 Every Feature 186 test still passes unchanged.
