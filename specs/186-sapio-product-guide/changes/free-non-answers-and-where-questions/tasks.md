# Tasks: Free non-answers and guide answers for "where" questions

Status: Gate B: Approved by Kamran on 2026-12-06 (decision card «تأیید و اجرا»)

## Feature Folder

`186-sapio-product-guide/changes/free-non-answers-and-where-questions`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Feature 186 is done (merged in PR #38, released v1.66.0).
- [x] Read `user-story.md` and Feature 186 specs.

## Implementation Tasks

### 1. BUG-115: free generic non-answers on the agent route (R1)

- [x] 1.1 Extract the outcome step's intent detection into one method `DetectIntent(AgentExecutedMessage)` used by the
      outcome step (no behavior change), so the agent step and the outcome step share one rule.
- [x] 1.2 In the agent step, build the message before settlement; when `feature141TurnStatus` is null and
      `DetermineDialogueOutcome(message, DetectIntent(message))` is `Unsupported`/`CapabilityNotRecognized`, settle with
      `ValidationFailed` (named constant) instead of `Completed`. Log `ExecutionRoute=agent_tool_selection` as today.
- [x] 1.3 `specs/bugs.md`: BUG-115 entry.

### 2. Where-questions (R2, R3, R5)

- [x] 2.1 `ProductGuideWhereCue.Matches(question)` (Application, pure) with the cue list in R2.
- [x] 2.2 `ProductGuideFallbackEligibility`: a second mode `WhereQuestion` (outcome not Answered/PartialAnswer, no valid
      `CompanyOrSymbol`/`CompaniesOrSymbols` slot, existing exclusions). Generic mode unchanged.
- [x] 2.3 `ProductGuideFallbackHandler`: in `WhereQuestion` mode return a replacement only for `AboutSapio`; otherwise
      `Unchanged` (original reply kept). Allowance taken only when the model is called.
- [x] 2.4 Workflow `TryProductGuideAnswerAsync`: run on the generic text (as today) or on a where-cue turn; pass the mode;
      log the not-evaluated reason for where-cue turns (R5).

## Tests

- [x] Unit: cue matcher (positive/negative), eligibility modes, handler keeps reply on NotAboutSapio/failure/limit,
      `DetectIntent` parity, agent-route settlement status for generic Unsupported vs tool result.
- [x] Integration: chat E2E — agent-route generic Unsupported charges 0 (switch on and off); disambiguation where-question
      gets the guide answer; existing Feature 186 E2E unchanged.

## Definition Of Done

- [ ] Release build green; unit, architecture and touched integration tests pass with no failure outside the known baseline/env list.
- [x] CHANGELOG `[Unreleased]` `Fixed` lines (Persian): unanswered questions no longer cost credit; "where is X" questions get the guide.
- [ ] PR to develop.

## Deviations

- 2.4: when a where-question's guide answer replaces a clarification, `clarificationRequired` is cleared and the
  clarification text dropped (web and Telegram show a clarification text before the answer, so the guide answer would
  otherwise be hidden). Outcome and reason code stay, as approved.
