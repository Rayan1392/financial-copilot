# Tasks: Feature 204 Phase 4 — Market Filter Expressions in Sapio chat

Status: **Gate B approved 2026-12-15 20:18 UTC by the owner (card «Approve the phase-4 plan (screener in Sapio chat)?» → «Approve, OQs as proposed»). OQ-551..552 answered as proposed.**

## Feature Folder

`204-sapio-data-mcp/phase-4-chat-screener`

## Before Starting

- [x] Gate B approved by the owner 2026-12-15 20:18 UTC, OQ-551..552 as proposed.
- [x] Phase 3 done and released (v1.115.0).

## Tasks

### Slice A — parser and plan (PR 1, switch off)

- [~] 0. Probe: 10 screen phrasings on the routing evaluation (no model calls) and, with the owner's OK, 5 on prod chat:
      which capability answers today. Record in `report.md`. Offline part done 2026-12-15 (3/10 deterministic,
      2/10 F199 rules); live part waits for the owner's OK.
- [x] 1. `ChatScreenerOptions` (`ChatScreener:ExpressionsEnabled`, `RepairAttempts` = 1, `LiveEvalLimit` = 40), validated.
- [x] 2. Language guide for the prompt generated from `FilterLanguage` + `TechnicalMetricCatalog` (one owner of field
      names; a test fails when a field is added without a guide line); Persian examples.
- [x] 3. `LlmScannerQueryParser`: optional `marketExpression` in the schema and prompt when the switch is on;
      `ScannerExpressionConditions.Validate`; one repair call; clarification item on failure.
- [x] 4. As-of words («امروز», «دیروز», Jalali dates) → `AsOf`; universe words («صندوق», «همه نمادها») → universe.
- [x] 5. Plan cache key includes the expression and `FilterLanguage.Version`.
- [x] 6. Tests: schema off/on (AC-1), golden (AC-2), repair (AC-4), combined (AC-5), cache key.

### Slice B — routing, answer, credits (PR 2)

- [x] 7. `stock_screening` aliases/examples; order after F199 fixed rules; routing regression (AC-6).
- [x] 8. Interpretation line + expression chip (web/PWA) and Telegram text; explain values per row; exclusion line (AC-9).
- [x] 9. Credits: expression run 2, with fundamentals 3, clarification 0 (AC-7); billing tests.
- [ ] 10. Ready filters (OQ-553) in the 094 catalog as chips. (Separate PR: needs a market-expression execution kind in the 094 runner.)

### Slice C — evaluation and docs (PR 3)

- [ ] 11. Offline eval set ≥40 Persian questions with recorded model outputs; live eval ≤40 calls (AC-3); latency (AC-8).
- [ ] 12. Docs: `docs/scanner-mvp-scope.md`, guide page section «فیلتر دلخواه بازار», CHANGELOG line only when the
      switch is turned on.

## Definition Of Done

- [ ] Build and tests green outside `specs/test-baseline.md`, including architecture tests.
- [ ] AC-1..AC-9 checked; `report.md` with eval results and every wrong reading.
- [ ] Owner tests on prod with the switch on; then CHANGELOG line.
