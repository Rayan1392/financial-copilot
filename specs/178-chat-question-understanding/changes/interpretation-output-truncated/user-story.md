# User Story: Question Understanding Survives a Cut-Off Model Answer (BUG-124)

## Feature Folder   `178-chat-question-understanding/changes/interpretation-output-truncated`
## Layers / Area    backend · AI
## Priority         P1
## Complexity       S
## Depends On       178-chat-question-understanding, 189-free-form-question-routing (+ BUG-117) — released (v1.69.0)
## References       `CapabilityInterpretationGovernance.cs` (`LlmQueryInterpretationProposalProvider`, `HybridCapabilityInterpreter`);
                    `QuestionUnderstandingContracts.cs` (`LlmQuestionRewriteProvider`, `QuestionUnderstandingOptions`);
                    `ConversationTaskStateContracts.cs` (`SecondAttemptReason`); `SemanticRoutingOptions`;
                    `OpenAiHostedAiModelTransport` (`ModelOutputTruncated`); `docs/architecture.md`; `docs/domain-glossary.md`

Status: Gate A + Gate B approved by Kamran 2026-12-07 (card option «هر دو (پیشنهادی)»: raise the output cap / lower
reasoning, and allow one rewrite after a cut-off answer; as a bug with tests and a PR).

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user asking in my own words,
I want my question to be understood even when the model's first answer is long,
so that «بزرگان بازار در حال خریدن کدام سهام ارزان هستند؟» reaches the major-holders answer instead of
«برای پاسخ دقیق، لطفاً اطلاعات بیشتری … بنویسید».

## Business Context

Prod v1.69.0 logs (2026-12-07 10:54 UTC, the owner's turn): the interpretation call to `gpt-6-luna` ended
`InvalidStructuredOutput` / `ModelOutputTruncated` after 3.9 s; the deterministic reading picked `stock_screening`
(required_input_missing). Feature 178 never rewrites after a failed first model call, so the 13 rewrite targets were
never offered. The prod log had 17 `ModelOutputTruncated` that day. The interpretation cap was 384 output tokens and
the rewrite cap 160; on OpenAI both include reasoning tokens, and no reasoning effort was sent.

## Scope

- Interpretation call: `SemanticRouting:SemanticInterpretationMaxOutputTokens` default 384 → 1200; new
  `SemanticRouting:SemanticInterpretationReasoningEffort` default `low` (empty sends none).
- Rewrite call: new `QuestionUnderstanding:RewriteMaxOutputTokens` (default 600, valid 100–4000) and
  `RewriteReasoningEffort` (default `low`; empty sends none).
- `HybridInterpretationResult.ProviderFailureCode`; a first call that failed with `ModelOutputTruncated` no longer
  blocks the one rewrite. Timeout, provider errors and other invalid output still block it (Feature 178 rule).
  Screener and needs-input rewrites stay kept only when a rewrite target takes them.

## Out of Scope

- Retrying the interpretation call itself; changing the interpretation schema or prompt.

## Acceptance Criteria

- AC-1: The interpretation request carries max 1200 output tokens and reasoning effort `low` by default; an empty
  setting sends no reasoning effort.
- AC-2: The rewrite request carries max 600 output tokens and reasoning effort `low` by default; a cap outside 100–4000
  is rejected at startup.
- AC-3: With a cut-off first answer, the owner's question reaches the green-value major-holders answer after one rewrite.
- AC-4: Timeout, provider unavailable and other invalid structured output still never call the rewrite.
- AC-5: Build green; unit, architecture and related integration tests green except the known baseline/cloud-env failures.
- AC-6 (owner, after release): the question on prod shows the holders card; `ModelOutputTruncated` count in the api log
  drops.

## Assumptions

- `gpt-6-luna` accepts reasoning effort `low` (already used by the product guide in prod).
