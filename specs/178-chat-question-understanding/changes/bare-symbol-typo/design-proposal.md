# Change proposal: a bare mistyped symbol gets the symbol card (BUG-088, BUG-089)

Status: Gate A and Gate B approved together as a hotfix by Kamran on 2026-12-02 («تأیید Gate A و Gate B با هم، به‌عنوان hotfix»). Implementation in progress, paused by the owner («فعلا متوقف شو تا بگم ادامه بده»).

## Progress (2026-12-02, paused; not committed)

Done:
- Plan step 1: `tests/FinancialCopilot.UnitTests/Feature178BareSymbolTypoTests.cs` (11 tests). Before the fix, 4 failed
  (AC-01, filler word, AC-02, AC-04) and 7 guards passed.
- Plan step 2, in `ConversationTaskStateContracts.cs` (`ConversationDialogueGate`):
  - `TryInterpretMistypedSymbolSnapshotAsync`: runs after the help and unavailable-topic checks and before the model.
    It handles one word only (a leading «نماد»/«سهم» is dropped), at least 4 letters, not a request word and not
    a word the catalog knows. Then it applies `SymbolCorrectionPolicy`: Accept goes ahead only when the accepted symbol
    has a card; Ask only when a ticker with a card is one edit away. The typed word becomes the mention, and the entity
    resolver does the correction or the "did you mean".
  - `KeepCardCandidatesAsync`: the card's "did you mean" offers only tickers that have a card. When none is left, the
    result is NotFound.
  - `TryInterpretSymbolSnapshotAsync`: a pending question whose capability is `symbol_snapshot` no longer blocks the
    card.
  - `RecordOutcomeAsync`: a `symbol_snapshot` frame is recorded with its own capability, so the pending question stays
    the card's. The legacy interpreter used to record another capability, which was the root of BUG-089.
  - `SymbolSnapshotIntentRules.ExtractSingleWord` (new).
- After the fix: unit filter `Feature178BareSymbolTypoTests|SymbolSnapshot156Tests|Feature178`: 183/183 passed.

Left:
- An integration test through `/api/ai/v1/query`. The plan: a factory on `V2MonthlySalesRoutingApiFactory`
  with `SymbolSnapshot:Enabled=true`, a fake `IEligibleSymbolResolver` («فولاد», «کچاد», «کگل»), a fake
  `ISymbolSnapshotUseCase` and `Feature178InterpretingModel`. Cases: «فولاذ» → card + `entityCorrection`; «فولادد» →
  «منظورتان» → «فولاد» → card; 0 credits on the "did you mean".
- Full `dotnet test` in Release (unit, integration, architecture).
- Update the BUG-088/089 rows and the CHANGELOG `[Unreleased]` Fixed section.
- AC-06: the server log (below) has no "Chat semantic route" or "Question rewrite" line for «ثبهسار». The turn
  ended `Unsupported` without a semantic frame, and the second attempt did not run. Ask the owner for all log lines
  around that turn, for example lines matching `Chat routing disposition|Report discussion|Feature 141 fallback|AI workflow|AI execution`
  between 15:54 and 15:56. They should show which route charged the credit and why the rewrite was skipped.
  - A candidate cause is that Report Discussion (Feature 162) took the turn after the 15:54:19 ranking report.
  - Another candidate is the model call timing out, which skips the rewrite by design.
- Owner's log (15:55:48 `comprehensive_analysis` DisambiguationRequired, 15:55:58 `comprehensive_analysis`
  Executed) confirms BUG-089: «سبهساز» was asked as comprehensive analysis, and the button ran it (1 credit).

## Layers / Area

backend · AI (dialogue gate, bare-ticker card of Feature 156, symbol correction of Feature 178)

## What the owner saw (v1.47.0, 2026-12-02)

| Typed | Answer | Expected |
|---|---|---|
| «ثبهسار» | «این پرسش را نمی‌توانم به‌صورت قابل اتکا پاسخ بدهم…», 1 credit | «ثبهساز» card with ««ثبهسار» را «ثبهساز» در نظر گرفتم» |
| «ثبهساز» | «ثبهساز» card, 1 credit | (correct) |
| «سبهساز» | «منظورتان …؟» with the button «ثبهساز — بهساز کاشانه تهران», 0 credits | (correct) |
| button «ثبهساز» | analysis post + table with «Missing», 1 credit | the same card as typing «ثبهساز» |

## Cause (from the code)

1. The bare-ticker card (Feature 156) is chosen by `TryInterpretSymbolSnapshotAsync`, which looks the word up
   exactly. Feature 178's correction runs later, in the frame resolver, and only once a capability is known. A bare
   word has no capability, so a mistyped bare symbol never reaches the correction.
2. The «منظورتان …؟» turn leaves a pending action, and `TryInterpretSymbolSnapshotAsync` returns nothing while any
   action is pending, so the button's symbol is answered by the pending action's capability instead of the card.

## Proposed correction (no change to the approved design: slice 1's correction rule, applied to one more matcher)

1. In `TryInterpretSymbolSnapshotAsync`, when the bare word is not an eligible symbol, apply slice 1's rule against the
   symbol catalog the gate already holds (`SymbolCorrectionPolicy`, same `AutoCorrectEnabled` switch):
   - one clear slip to an eligible symbol → that symbol's card, with the correction notice (as in slice 1);
   - an unclear typo → «منظورتان …؟» with up to three eligible symbols; each button sends the bare symbol, and the
     pending action is the card (`symbol_snapshot`);
   - nothing close → today's behaviour.
2. A bare eligible symbol answers a pending «منظورتان …؟» of the card with the card. Other pending questions (for
   example "which company?" for a sales trend) keep answering their own question, as today.
3. No model call is added for a bare symbol: the card is decided before the interpretation model.

## Acceptance criteria

- AC-01 «ثبهسار» (bare) → the «ثبهساز» card with the correction notice; its credits as for «ثبهساز».
- AC-02 «سبهساز» → «منظورتان …؟» (0 credits); its button → the same card as typing «ثبهساز».
- AC-03 «روند فروش» then the company question answered with «ثبهساز» keeps answering the sales trend (no regression).
- AC-04 With `CanonicalEntityResolution:AutoCorrectEnabled=false`, «ثبهسار» gets «منظورتان …؟», never a silent card.
- AC-05 Exact bare symbols, and Feature 156 tests, unchanged.
- AC-06 The production charge of the failed «ثبهسار» turn is explained from the log (below) and, if a failed turn was
  charged, recorded as its own bug with a fix proposal.

## Plan (Gate B)

1. Regression tests first (unit for the gate with fake eligible-symbol resolver and the slice 1 fixture catalog;
   integration through `/api/ai/v1/query` with the card switched on): AC-01..AC-05, failing before the fix.
2. Correction in `TryInterpretSymbolSnapshotAsync` (catalog correction, notice, "did you mean" with the card as the
   pending action); pending-card rule (item 2).
3. `dotnet test` Release (unit, integration, architecture), frontend untouched; BUG-088/089 rows updated; CHANGELOG
   line under `[Unreleased]` (Fixed).

## Needs from the owner

- Approval of Gate A and Gate B (together, as a hotfix).
- For AC-06 and to see why slice 2's rewrite did not help: on the server,
  `docker compose logs api --since 6h | grep -E "Question rewrite|Chat semantic route completed|Model symbol correction"`
  around the «ثبهسار» turn.

## Not in this change

- BUG-090 (English column keys and «Missing» in the analysis table): separate proposal.
- The early matchers of gauges, options, production-sales and technical analysis still do not correct typos (the gap
  reported after slice 1).
