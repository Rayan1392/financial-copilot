# Tasks: Question Understanding Survives a Cut-Off Model Answer (BUG-124)

Status: Gate B approved by Kamran 2026-12-07 (card option «هر دو (پیشنهادی)», together with Gate A).

- [x] T1 `SemanticRoutingOptions`: default cap 1200 and `SemanticInterpretationReasoningEffort` = `low`; the proposal
      provider sends both; appsettings updated.
- [x] T2 `QuestionUnderstandingOptions.RewriteMaxOutputTokens` (600, 100–4000) and `RewriteReasoningEffort` (`low`);
      the rewrite provider sends both; appsettings updated.
- [x] T3 `HybridInterpretationResult.ProviderFailureCode`; `SecondAttemptReason` lets a `ModelOutputTruncated` first
      call through.
- [x] T4 Tests: provider requests (AC-1, AC-2), gate after a cut-off answer (AC-3), other failures (AC-4).
- [x] T5 Bug row, CHANGELOG [Unreleased] Fixed line, `docs/architecture.md`, `docs/domain-glossary.md`.
- [x] T6 Build and tests.

## Definition of Done

- [x] AC-1 to AC-5 verified.
- [ ] AC-6 checked by the owner on prod after release.
