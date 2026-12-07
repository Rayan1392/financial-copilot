# User Story: Rewrite Questions Whose First Reading Asks for More Input (BUG-117)

## Feature Folder   `189-free-form-question-routing/changes/rewrite-needs-input`
## Layers / Area    backend · AI
## Priority         P1
## Complexity       S
## Depends On       189-free-form-question-routing — released (v1.68.0)
## References       `specs/189-free-form-question-routing/design-proposal.md`; `ConversationTaskStateContracts.cs`
                    (`ConversationDialogueGate.SecondAttemptReason`); `QuestionUnderstandingContracts.cs`
                    (`SecondAttemptReasons`); `AiDialogueOutcomePolicy`; `docs/architecture.md`; `docs/domain-glossary.md`

Status: Gate A + Gate B approved by Kamran 2026-12-07 (card «تأیید طرح و برنامه»).

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user who asks in my own words,
I want «بزرگان بازار در حال خریدن کدام سهام ارزان هستند؟» to reach the major-holders green-valuation answer,
so that I am not asked for «نماد، معیار یا بازه» when Sapio has a ready answer for my question.

## Business Context

After v1.68.0 the owner's question still ended in the generic clarification. Feature 189 runs the rewrite only when
nothing was understood, when a share is missing, or on screener turns. The model often picks another answer whose
slots are then `Missing` (industry ranking without an industry) or `Ambiguous` (words such as «ارزان» read as possible
typo symbols), and that path asked for input without trying the rewrite.

## Scope

- New second-attempt reason `needs_input`: the question names no exact company, and the picked capability's slot
  validation has a `Missing` or `Ambiguous` slot.
- Like `screener`, the rewrite is kept only when a rewrite target (gate-routed answer) takes it; otherwise the first
  reading and its clarification stay exactly as before (outcome `discarded:not_a_rewrite_target`).

## Out of Scope

- Changing the clarification text or slot rules; offering gate-routed answers to the interpretation model.

## Acceptance Criteria

- AC-1: For every enabled capability the model may pick (except one that answers the question itself), the owner's
  question reaches the green-valuation major-holders answer after one rewrite call.
- AC-2: When the rewrite is not taken by a rewrite target, capability and slot states equal the run without rewrite.
- AC-3: A question naming an exact share («فروش فولاد چقدر بود؟») is never rewritten for missing input.
- AC-4: Build green; unit and architecture tests green except `specs/test-baseline.md` and the known cloud-env failures.
- AC-5 (owner, after release): the question on prod shows the holders card with «پرسش را این‌طور فهمیدم».

## Assumptions

- `GreenValueBuyers__MajorHoldersEnabled` is on in prod; otherwise the holders answer is not a rewrite target.
