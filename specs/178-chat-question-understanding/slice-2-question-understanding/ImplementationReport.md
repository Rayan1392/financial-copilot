# Implementation report: Chat question understanding — slice 2 (D7)

Date: 2026-12-02. Scope: task groups 0–4, 6, 7 of `tasks.md` (Gate B approved by Kamran on 2026-12-02). D9 (task
group 5, agent-path repair, BUG-086) is deferred by the owner and is not in this change. Not committed, not released.

## What changed for the user

- A question Sapio did not understand («فولاد چه خبر؟») is rewritten once by the model into the wording of a
  supported question («روند فروش فولاد») and answered; the answer starts with «پرسش را این‌طور فهمیدم: «روند فروش
  فولاد»» on the web, `/m` and Telegram. A rewrite that adds a symbol, drops one, is unchanged, empty or not
  confident is thrown away, and the user gets the reply of the first try.
- The interpretation model now sees each capability's Persian names and one Persian and one English example, and the
  symbols the catalog found in the message (with up to three close symbols for a mistyped word).
- For a mistyped symbol that slice 1 only asks about, the symbol the model named is the first «منظورتان …؟» button.

## How it works

| Part | Where |
|---|---|
| Switches and limits (`QuestionUnderstanding` section, validated on start) | `QuestionUnderstandingOptions` in `Application/AI/Orchestration/QuestionUnderstanding/QuestionUnderstandingContracts.cs`; `appsettings.json` |
| Capability section of the prompt (cached per registry version, budget 1,600 estimated tokens) | `CapabilityPromptSection` |
| Prompt v3, contract `QueryInterpretationProposal_v3` (`correctedText` per entity) | `LlmQueryInterpretationProposalProvider` (`SystemPromptV3`; v2 kept for the switch) |
| Catalog facts appended to the user message (at most 6 lines) | `SymbolPromptFacts.Build` / `ToPromptSection`, built once per turn by `ConversationDialogueGate` |
| The model's corrected symbol (orders the buttons, never corrects; ignored ones recorded) | `SymbolGroundingArbitration.ModelCorrectionEvidence`, `PreferredSymbol`; reorder in the gate |
| Rewrite port, model call (`QuestionRewrite_v1`, 160 output tokens), validation | `IQuestionRewriteProvider`, `LlmQuestionRewriteProvider`, `QuestionRewriteValidator` |
| Second attempt (trigger, one-attempt guard, time limit, runs before any task-state write) | `ConversationDialogueGate.PrepareAsync(…, secondAttempt)`, `SecondAttemptApplies`, `TryRewriteQuestionAsync` |
| Notice on the answer | `AiQueryRequest.QuestionRewrite` → `AssistantMessagePayload` / `AiQueryResponse` (only for `Answered` or `NoData`, `QuestionRewrite.IsShownFor`) → `QuestionRewriteHttpResponse`; `message-list.tsx` (`question-rewrite-notice`); `TelegramAssistantResponseRenderer` (correction line first, then the rewrite) |
| Log lines | `FinancialCopilotWorkflowDefinition`: "Question rewrite. Outcome=… Rewritten=… Capability=… NoticeShown=…" once per attempt, and "Model symbol correction ignored. Corrections=…" |
| Counts | `docs/sql-queries/178-symbol-understanding.sql` Q3, Q4 |

Second-attempt outcomes: `rewritten`, `no_proposal`, `timeout`, `provider_error`, `discarded:<reason>` with reason
`empty`, `too_long`, `unchanged`, `low_confidence`, `dropped_symbol` or `added_symbol`.

## Deviations from the plan

1. **Rewrite workload.** The rewrite call uses `AiWorkloadKind.ScannerParsing` (the interpretation call's workload)
   instead of its own kind (task 4.1). A new kind needs provider routing configuration in every environment; the
   call's tokens are still counted in the turn's usage (same correlation id), as the integration test shows.
2. **Second pass.** The rewritten question is interpreted by the rules only; the model is not asked to interpret it
   again. This keeps OQ-302's "one extra call".
3. **Trigger.** The second attempt runs when no capability was recognized or the company is `NotFound` (no close
   symbol). A clarification for a missing slot or a "did you mean" question does not trigger it.
4. **Both tries not understood.** When the rewritten question is not understood either, the turn ends with the
   second try's reply and no notice (the plan said the first try's reply). Both are "not recognized" replies; going
   back would need a second full preparation of the first try.
5. **Where the rewrite travels.** `QuestionRewrite` is carried on `AiQueryRequest` (which persistence and the
   response read), not on `ValidatedQueryFrame` (task 4.4): the frame is rebuilt for the rewritten question.
6. **Billing (task 4.5, AC-04).** The credit hold is taken before the question is interpreted, with the tariff of
   the user's own wording (`AiQueryBillingOperationSelector`). A rewritten turn therefore pays that tariff
   (`AiQuery.Scanner`, 1 credit, for «فولاد چه خبر؟»), not the capability's (`AiQuery.MonthlySalesTrend`, 2). The
   same is already true of every question the model understands but the wording rules do not. Not changed; asked
   as **OQ-316**. A discarded or failed rewrite adds no charge (integration test).
7. **Paused tasks.** 1.4 (Persian examples for vague words) waits for **OQ-315**. 0.2 (BUG-086 before/after test)
   serves D9 and is deferred with it. **OQ-314** is implemented as proposed (the model never corrects on its own)
   and stays open for the owner.

## Observations for the owner

- «سلام» is a real fund symbol («صندوق س سلام فارابی-سهام»), so for «سلام، …» the facts tell the model that «سلام» is
  a symbol. This comes from slice 1's grounding (exact symbol match), not from slice 2; the rewrite validator does
  not treat it as added because it is in the user's own words. Not changed.
- An expired «منظورتان …؟» button (older than 30 minutes) is treated as typed text, so its question may be
  rewritten. A valid button press never is.
- On a rewritten turn the dialogue events (interpretation completed, entity resolved) are recorded for both tries.

## Changed test expectations

- `Feature148ChatProviderE2ETests`: the interpretation contract sent is `QueryInterpretationProposal_v3` (prompt v3 is
  on by default). Fakes in `AiFacadeV2EndpointTests`, `ComprehensiveAnalysisV2ProductionPathTests`,
  `Feature148ChatProviderE2ETests` and `Feature178ChatQuestionUnderstandingEndpointTests` accept v2 or v3.
- `AuthenticationEndpointTests` base configuration sets `QuestionUnderstanding:SecondAttemptEnabled=false`: existing
  suites count model calls and expect their own not-recognized replies. `Feature178Slice2ApiFactory` turns it on.

## Tests

New tests: `Feature178Slice2QuestionUnderstandingTests` (unit: prompt section, facts, v3 provider, model correction,
rewrite validation, the gate's second attempt, notices, Telegram, options), `Feature178Slice2QuestionRewriteEndpointTests`
(integration, fake model: answered rewrite with notice and usage, discarded rewrites, time limit, first-call time-out,
understood question, one attempt only), `question-rewrite-notice.test.tsx` (frontend: notice, order, old payloads).

Full run, `dotnet test src/backend/FinancialCopilot.sln -c Release`, 2026-12-02 (while the frontend suite also ran):

| Suite | Result |
|---|---|
| Architecture | 41 passed |
| Unit | 5,819 passed, 6 failed. Two are the baseline `Feature141DeveloperUatAuthorizationTests` rows (OQ-290). Three passed when rerun alone (`TelegramFinancialStatementRecognizer143Tests` ×2, `TelegramAssistantResponseRenderer089Tests.Monthly_trend_is_rendered…`, which took 1 m 49 s under load). One is flaky on its own: `TelegramMonthlyReportRecognizer133Tests.Corrected_channel_caption…` failed once in two runs of its class and passes alone; recorded as BUG-087 (Feature 133, no shared code). |
| Integration | 1,355 passed, 159 skipped, 2 failed: `TelegramFinancialStatement143EndToEndTests` ×2 (1 m 39 s and 1 m 47 s under load); the class passes 5/5 alone. Slice 1's run had the same class failing under load. |
| Feature 178 only | unit 123/123, integration 14/14 |

Frontend (`src/frontend`): `npm run build` green; `npm run typecheck` 37 errors, the baseline count, none in a changed
file; ESLint clean on the changed files (with `endOfLine: auto`, the CRLF tree); the new and the slice 1 notice tests
8/8. The full Vitest run alone: 1,149 passed, 24 failed in 21 files, none of them a file of this change. Rerun alone,
`changelog.test.ts` passes; the rest that still fail are the ones slice 1's report already listed
(`markdown-message.test.tsx` quarterly digits, «بیش از یک محصول…» in `monthly-product-trend-chart.test.tsx`, whose
block has no `questionRewrite`, `fa-terminology` on `profile-editor.tsx` and a fixture, the browser `.mjs` scripts),
plus option-practice, admin and mobile tests of other sessions' work under load.

## Released before this report was finished

Commit `80d8574a` ("1.47.0", 2026-12-02 18:54, not made by this session) took the whole working tree, including
every slice 2 file, and was released as `v1.47.0` (merged into `prod`). The CHANGELOG line of slice 2 is in 1.47.0.
The same commit also added `bash.exe.stackdump` and two Excel files under `docs/`, which do not belong to this
feature. This report and the final ticks were written after that commit and are not committed.

## Evidence

- `evidence/stored-turn.sql` (task 0.1): read-only query of the stored «عملکرد کحافظ» turn, for the owner to run.
- `evidence/prompt-baseline.md` (task 0.3): prompt sizes before and after.
- `scripts/ai/178-slice2-live-eval.ps1` and `scripts/ai/178-slice2-questions.txt` (task 7.3, AC-12): the owner's
  live run; it calls the real model and charges the key's account, so the agent never runs it. Results are written
  to `scripts/ai/*.result-*.csv`, which git ignores.

## Open

- AC-12: the owner's live run.
- OQ-314, OQ-315 (task 1.4), OQ-316.
- D9 / BUG-086: deferred by the owner; re-check «عملکرد کحافظ» with the live run.
