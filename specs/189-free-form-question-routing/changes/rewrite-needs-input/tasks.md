# Tasks: Rewrite Questions Whose First Reading Asks for More Input (BUG-117)

Status: Gate B approved by Kamran 2026-12-07 (card «تأیید طرح و برنامه», together with Gate A).

- [x] T1 Add `SecondAttemptReasons.NeedsInput = "needs_input"`.
- [x] T2 `ConversationDialogueGate.SecondAttemptReason`: return `needs_input` when no exact company is grounded and slot
      validation has a `Missing`/`Ambiguous` slot; treat it like `screener` (kept only when a rewrite target takes it).
- [x] T3 Unit tests in `FreeFormRouting189Tests` for AC-1, AC-2, AC-3.
- [x] T4 Bug row BUG-117, CHANGELOG [Unreleased] Fixed line, `docs/architecture.md`, `docs/domain-glossary.md`.
- [x] T5 Build and tests (unit, architecture, F121/F178 integration endpoints).

## Definition of Done

- [x] AC-1 to AC-4 verified by tests.
- [ ] AC-5 checked by the owner on prod after release.
