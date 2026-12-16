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
- [x] 10. Ready filters (OQ-553) in the 094 catalog as chips. Execution kind `MarketExpression`
  (`MarketExpressionReadyFilters`, version 1.0.0; listed only while `ChatScreener:ExpressionsEnabled` is on), run by
  `ProfessionalScannerUseCases` through the scanner's expression conditions on the range's end date; rows keep the
  values behind each match and "Not judged" counts go to the dataset messages. Codes: MX_SUSPICIOUS_VOLUME,
  MX_TWO_GREEN_DAYS_HIGH_VALUE, MX_20D_HIGH_BREAKOUT, MX_RSI_BACK_ABOVE_30, MX_ABOVE_AVG_CLOSE_200. Deviation: the
  suspicious-volume chip is titled «حجم بیش از دو برابر میانگین ۲۰ روز», because «حجم مشکوک»/«حجم غیرعادی» are already
  aliases of the 094 insight filter VOLUME_ANOMALY and the catalog must not turn them ambiguous. Tests:
  `ChatScreener204Phase4ReadyFilterTests`.

### Slice C — evaluation and docs (PR 3)

- [~] 11. Offline eval set ≥40 Persian questions with recorded model outputs; live eval ≤40 calls (AC-3); latency (AC-8).
  Done: 44 questions with gold expressions (`tests/fixtures/chat-screener-eval/questions.json`), offline replay
  (`ChatScreener204Phase4EvalTests`), admin live eval `api/v1/admin/chat-screener/eval` (`ChatScreenerEvaluation`,
  `ChatScreenerEvalRunner`). Left: run it on prod after release (40 questions, ≤40 calls), copy the outputs into
  `recorded`, and write the wrong readings in `report.md`.
- [x] 12. Docs: `docs/scanner-mvp-scope.md` section «Market Filter Expressions in Chat»; guide section «فیلتر دلخواه
      بازار» (`market-screen`, gate `MarketScreen`, listed only with the switch on; guide version 2026-12-16).
      CHANGELOG line waits until the switch is turned on.

## Definition Of Done

- [ ] Build and tests green outside `specs/test-baseline.md`, including architecture tests.
- [ ] AC-1..AC-9 checked; `report.md` with eval results and every wrong reading.
- [ ] Owner tests on prod with the switch on; then CHANGELOG line.
