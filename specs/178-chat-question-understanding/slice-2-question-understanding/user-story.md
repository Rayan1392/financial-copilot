# User Story: Chat question understanding — slice 2 (model sees the capabilities, one second attempt, no dead ends)

## Feature Folder

`178-chat-question-understanding` (slice 2; folder `slice-2-question-understanding/`)

## Layers / Area

Layers: backend (application, infrastructure, API) | frontend | telegram-gateway (rendered text only)
Area: AI

## Priority

P1

## Complexity

L (slice 2 of a feature of complexity XL)

## Depends On

178 slice 1 (committed `e99a376c` on 2026-12-02; its definition of done is ticked; AC-13 and AC-14 wait for the owner
and do not block this slice).

## References

- `specs/178-chat-question-understanding/design-proposal.md`: D7 (approved at Gate A on 2026-12-02) and D9 (proposed
  in this plan, **not approved**: needs Gate A)
- `specs/178-chat-question-understanding/user-story.md` (slice 1: symbol catalog, grounding, correction, notices)
- `specs/128-AI-Semantic-Routing-Layer/` (hybrid interpreter, `QueryInterpretationProposal_v2`),
  `specs/121-capability-guidance-and-suggested-actions/`, `specs/163-*` (symbol-grounded fallback offer),
  `specs/141-*` (registered financial source tool), `specs/POLICY-V1-FREEZE.md`
- `specs/bugs.md` BUG-086 (English tool message shown to a Persian user), BUG-085 (admin log preview; not in this slice)
- Code: `CapabilityInterpretationGovernance.cs` (`LlmQueryInterpretationProposalProvider`, `HybridCapabilityInterpreter`,
  `SymbolGroundingArbitration`), `ConversationalCapabilityContracts.cs` (`InitialConversationalCapabilityCatalog`:
  aliases and examples), `ConversationTaskStateContracts.cs` (dialogue gate, `SemanticRoutingDisposition`),
  `FinancialCopilotWorkflowDefinition.cs` (agent tools `lookup_symbol_metrics`, `query_comprehensive_analysis`,
  `query_registered_financial_source`; outcome and clarification text), `LlmSymbolLookupParser.cs` (the English
  "Metric term … is not recognized" text), `assistant-block-mapper.ts` (which text the chat shows)
- `docs/domain-glossary.md` (new term: question rewrite)
- Open questions: OQ-302 (answered: one second attempt accepted), OQ-313 to OQ-315 (new)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user who writes the way people talk,
I want my question understood even when I do not use the expected words,
so that I get an answer or a useful Persian question back, never a dead end or an internal English sentence.

## Business Context

Slice 1 fixed symbols and request words. The second user complaint ("it answers only the predefined questions") is
about the route: the model that proposes the route sees capability codes only, with no description, example or
symbol (design-proposal finding 2). A question such as «عملکرد کحافظ» (2026-12-02 16:18, web) ended with the lookup
tool's internal sentence "Metric term 'عملکرد' is not recognized in the supported catalog", while the agent had
written a relevant Persian answer from a published analysis summary that was saved and never shown (BUG-086).

## Scope

- D7a: the interpretation prompt carries each capability's Persian alias and one Persian and one English example.
- D7b: the prompt carries the catalog facts of this message (known symbols; up to three candidates for a word that
  looks like a mistyped symbol). Never the full symbol list.
- D7c: the model may return a corrected form next to a verbatim entity span; it is used only under the rule of
  requirement 6.
- D7d: one bounded second attempt (question rewrite) when the gate would end the turn as "capability not
  recognized" or "symbol not found without candidates".
- D9 is **deferred by the owner (2026-12-02)**: BUG-086 stays open until this slice is implemented and its effect on
  questions such as «عملکرد کحافظ» is seen. Requirement 13, AC-09, AC-10 and the `AgentPathRepairEnabled` switch are
  not part of this implementation.
- Notices: the user sees how the question was read («پرسش را این‌طور فهمیدم: «…»») on web, `/m` and Telegram.
- Switches to turn each part off without a deploy.

## Out Of Scope

- BUG-085 (admin log grid preview): a Feature 164 change, planned separately.
- Embedding similarity to example questions (design: deferred).
- The early matchers of the gate (gauges, options, production and sales, snapshot, technical) and their
  non-correcting lookup (`specs/backlog.md`).
- A golden set and weekly reason-code counts (slice 3, D8).
- Changing which capabilities exist, their executors, their data or their prices (except the D9 billing answer of
  OQ-313).

## Functional Requirements

1. **Prompt v3.** `LlmQueryInterpretationProposalProvider` builds its system prompt from the registry: for every
   enabled capability, its code, its Persian alias(es) and one Persian and one English example (the first of each
   from `InitialConversationalCapabilityCatalog`). The allowed codes are unchanged. The prompt text is built once per
   registry version and reused, so its prefix is identical on every call.
2. **Prompt size limit.** The capability section stays under a fixed budget (default 1,600 tokens, estimated as
   characters / 3); a test fails when the catalog outgrows it.
3. **Catalog facts.** When slice 1 grounding found company mentions, the user message is followed by a short
   "facts" section: each exact mention with its symbol and company name, and for each probable-typo word up to three
   catalog candidates (symbol and name). At most 6 lines. The model is told that only these symbols exist in the
   message and that it must not invent another.
4. **Request words.** The prompt states that request and politeness words («رو میخوام», «میشه بگی», «ممنون میشم») are
   not entities.
5. **Schema v3.** `QueryInterpretationProposal_v3` adds a nullable `correctedText` to each entity. Everything else
   keeps the v2 shape and validation (an unknown capability code or a malformed object is still rejected).
6. **Model correction rule.** A `correctedText` is used only when (a) the catalog contains it exactly, (b) it is one of
   the D3 candidates of that span (score ≥ `FuzzyCandidateThreshold`), and (c) slice 1's correction policy for that
   span is not `None`. When the slice 1 policy accepts the same symbol, nothing changes. When it says "ask", the
   model's symbol becomes the first "did you mean" button; it is **not** corrected automatically (OQ-314). Any other
   `correctedText` is ignored and logged.
7. **When the second attempt runs.** Only when, after the first interpretation and entity resolution, the gate's
   disposition is `Unsupported` or `Clarification` with reason `unsupported_semantic_intent` /
   `low_confidence_or_unresolved_semantic_intent`, or the entity result is `NotFound` with no candidates. Never during
   a pending question, never on a button reply, never on a turn already rewritten, never when the model proposal was
   unavailable (time-out or provider error) on the first try.
8. **The rewrite call.** One structured model call (`QuestionRewrite_v1`: `rewrittenQuestion` ≤ 200 characters,
   `confidence`, `reason`) receives the user's question, the capability section of requirement 1 and the catalog
   facts of requirement 3. It must keep every catalog symbol of the question and may not add a symbol that is not in
   the facts. A rewrite that breaks either rule, is empty, equals the question, or has confidence below 0.6 is
   discarded.
9. **Second interpretation.** The gate interprets the rewritten question once (hybrid interpreter, grounding, entity
   resolution) with a "second attempt" marker; a second attempt never triggers another. If it reaches a capability
   with a resolved company (or a capability that needs none), the turn continues on that frame; otherwise the turn
   ends with the first attempt's reply (Persian, as today).
10. **Time limits.** The rewrite call has its own time limit (default 4,000 ms) inside the turn; on time-out or
    provider error the first attempt's reply is used. No retry.
11. **Notice.** A turn answered after a rewrite stores `QuestionRewrite { Original, Rewritten }` in the assistant
    payload and the API responses; the web answer starts with «پرسش را این‌طور فهمیدم: «…»» and Telegram prepends the
    same line (as slice 1's correction notice). When a symbol was also corrected, both lines are shown, correction
    first.
12. **Billing.** A failed second attempt costs the user nothing (OQ-302). An answered turn is charged as the
    capability it reached, as if the user had asked the rewritten question. The rewrite call's tokens are recorded
    in usage with their own workload, visible in the admin log.
13. **D9 — no internal text on the agent path (needs Gate A).** On the `agent_tool_selection` route:
    a. A clarification text produced by a tool (`LlmSymbolLookupParser`, `LlmScannerQueryParser`) is never shown to
       the user and never stored as the reply.
    b. If another tool of the same turn returned data (comprehensive analysis posts, a Feature 141 answer), the turn
       is answered from that data: the answer card of that tool is shown with its source (post title and date), and
       the agent's prose is shown only when every number in it appears in the tool's result (existing answer
       consistency check); otherwise a short fixed Persian lead introduces the card. Billing per OQ-313.
    c. Otherwise the reply is Persian: the word that was not understood and, for a resolved company, up to three
       buttons for capabilities available for it (for example «تحلیل‌های منتشرشدهٔ کحافظ», «روند فروش ماهانهٔ کحافظ»,
       «صورت‌های مالی کحافظ»), built by `CapabilityGuidanceService`.
14. **Vague words (OQ-315).** The capability examples include what the owner decides «عملکرد X» means; the proposal
    is comprehensive analysis summaries when available, otherwise the symbol snapshot.
15. **Switches.** `QuestionUnderstanding:PromptV3Enabled`, `QuestionUnderstanding:ModelCorrectionEnabled`,
    `QuestionUnderstanding:SecondAttemptEnabled`, `QuestionUnderstanding:RewriteTimeoutMilliseconds`,
    `QuestionUnderstanding:AgentPathRepairEnabled` (D9). Validated on start; defaults on (the owner's release rule),
    each can be turned off on the server.

## Data / Schema

No database migration. `AssistantMessagePayload` (JSON in `Messages.AssistantPayloadJson`) gains an optional
`QuestionRewrite`; old payloads read as before.

## API (if any)

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| POST | existing AI query routes | unchanged | `questionRewrite: { original, rewritten } \| null` added | Also on stored message content. |

## AI Query Path (if any)

V2 only. Interpretation: hybrid interpreter with prompt v3 and catalog facts. Second attempt in the dialogue gate,
before routing. D9 on the agent tool path after tools ran. Missing data and unsupported questions keep their Persian
replies; nothing new is invented: every symbol still comes from the catalog and every capability from the registry.

## UI (if any)

Web: one muted line above the answer (`data-testid="question-rewrite-notice"`), RTL, same style as the correction
notice. Telegram: the line prepended to the first message part, escaped. D9 buttons use existing suggested actions.

## Non-Functional Requirements

- No test calls a real model; model output comes from fakes. A live evaluation script is provided for the owner to run.
- Extra cost: prompt v3 adds about 700–1,000 input tokens per interpreted message (cacheable prefix); the rewrite call
  runs only on failed turns. Measured after release by `docs/sql-queries/178-symbol-understanding.sql` additions.
- Latency: the second attempt adds at most the rewrite time limit plus one interpretation to failed turns only.
- Logs: one line per second attempt (outcome, latency, tokens, capability reached; no user identity) and per ignored
  model correction. The rewritten question is question text and may be logged.

## Acceptance Criteria

- [x] AC-01 The interpretation prompt contains every enabled capability's code, Persian alias and examples; it is
  byte-identical across calls for one registry version; its capability section is under the budget.
- [x] AC-02 With grounding, the prompt's facts section lists the exact symbols and up to three candidates per typo
  word, at most 6 lines; without grounding it is absent.
- [x] AC-03 A v3 proposal with `correctedText` that is a catalog candidate and agrees with slice 1's accepted
  correction resolves as in slice 1; one that slice 1 would ask about puts that symbol first in the buttons and does
  not correct; a `correctedText` outside the candidates or the catalog is ignored.
- [~] AC-04 A question that ends "capability not recognized" on the first try and has a fake rewrite to a supported
  wording is answered on the rewritten frame, with the rewrite notice on web and Telegram, and charged as that
  capability. (Notice and answer done; the charge is the tariff of the user's wording, as for every model-understood turn today — OQ-316.)
- [x] AC-05 A rewrite that adds a symbol, drops a catalog symbol, is empty, equals the question or has low confidence
  is discarded; the user gets the first reply and is charged nothing.
- [x] AC-06 The second attempt never runs twice in one turn, never on a pending question or button reply, and never
  after a first-try model time-out.
- [x] AC-07 A rewrite time-out or provider error ends the turn with the first reply within the time limit plus 1 s.
- [x] AC-08 Each switch turns its part off: prompt v2 is sent, no model correction is used, no rewrite call is made,
  the agent path behaves as today.
- [ ] AC-09 (D9) «عملکرد کحافظ» with fake tools (lookup clarification + analysis posts) shows the analysis card with
  its source and no English text; with lookup clarification only, shows a Persian reply with up to three buttons.
- [ ] AC-10 (D9) No reply stored or shown on the agent path contains a tool's internal clarification text (test over
  the known English texts of `LlmSymbolLookupParser` and `LlmScannerQueryParser`).
- [x] AC-11 Old stored payloads without `questionRewrite` render unchanged.
- [~] AC-12 The owner runs the live evaluation script (`scripts/ai/178-slice2-live-eval.*`) over the 14 colloquial
  cases of slice 1, «عملکرد کحافظ» and the owner's export of failed questions (slice 1 task 0.2), and accepts the
  result. The agent never runs it. (Script ready: `scripts/ai/178-slice2-live-eval.ps1`; waits for the owner.)

## Assumptions

- The «عملکرد کحافظ» turn's agent called `query_comprehensive_analysis` (its prose quotes "a published analysis
  summary"); confirmed or refuted by the stored payload (task 0.1) before D9 is built.
- `gpt-6-luna` (the configured interpretation model) honours a longer system prompt within the existing 5 s time
  limit; checked by the owner's live run (AC-12).
