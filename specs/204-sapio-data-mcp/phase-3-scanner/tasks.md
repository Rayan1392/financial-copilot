# Tasks: Feature 204 Phase 3 — Market Filter Expressions in the scanner

Status: **Gate B approved 2026-12-14 19:42 UTC (joint with Feature 199 phase 1, PR 167 + PR 168).**

## Feature Folder

`204-sapio-data-mcp/phase-3-scanner`

## Before Starting

- [x] Joint Gate B approved by the owner 2026-12-14 19:42 UTC (card, «Approve with recommendations»): F199 phase-1 plan + this file; OQ-535/536 as proposed.
- [x] F199 phase 0 B5 done (adjusted bars live) and F199 slice F1 (`TA_*` registry) merged before task 4 (PR 199).

## Tasks (they land inside F199 slice F PRs; one contract change)

- [x] 1. `ScannerExpressionCondition(CanonicalExpression, LanguageVersion, Universe, AsOf?, PriceBasis)` and the optional
      collection on `ScannerQueryPlan`; serializer round-trip; old plans unchanged (F3).
- [x] 2. Validator: parse with `FilterExpressionParser`, store the printed canonical form, map parse errors and limits to
      `ScannerClarificationItem` (Persian message) (F3).
- [x] 3. Bar source port for the evaluator: `raw` from the current reader, `adjusted` from `IAdjustedBarStore` with
      as-of rescaling; `value` never adjusted; the exclusion reason depends on the basis (F4).
- [x] 4. `ta.*` field names derived from the `TA_*` registry (F1); snapshot reads through F199's technical metric source;
      lag only (OQ-536) (F4).
- [x] 5. Executor: evaluate expressions over the same eligible universe as the other conditions; AND; deterministic
      order (F4).
- [x] 6. Explain-why mapping into F199's shared explanation shape (F3).
- [ ] 7. Tests: AC-1..AC-7; golden parity with `screen_market` (AC-2); capital-increase window fixture (AC-3);
      no-look-ahead (AC-4) (F6).
- [ ] 8. Docs: `docs/sapio-data-tools-mcp.md` (basis note), scanner docs; no CHANGELOG line until the screener switch is on.

## Progress

- 2026-12-14: tasks 1–3 done on their own PR before F199 F2 (agreed with the F199 thread): `ScannerExpressionCondition`
  + optional `ExpressionConditions` on `ScannerQueryPlan`; `ScannerExpressionConditions.Validate` (canonical text,
  `FilterLanguage.Version`, Persian clarification items); `AdjustedBarSeries` (Domain) over the new
  `IMarketDataReader.GetAdjustmentFactorsAsync` (current generation of `AdjustedDailyBars`). OQ-535 applied in the same PR:
  `screen_market` has an optional `priceBasis` (default raw); `McpReadGrants` adds `AdjustedDailyBars`,
  `AdjustedBarGenerations` (prod GRANT once after release). Volume stays as published (no share-count history yet).

- 2026-12-15: tasks 4–6 done by the F199 thread inside its slice-F PR (agreed with this thread): `ta.*` names derived from
  `TechnicalMetricCatalog` (`FilterLanguage.TechnicalFields`, `TechnicalFieldReference`), refused inside windows and
  `count` (`technical_window`, OQ-536); `IMarketDataReader.GetTechnicalValuesAsync` reads current eligible close-basis
  snapshots of only the days the lags point at (weekly: newest on or before, ≤ 14 days); `TechnicalValueSeries`;
  `MarketExpressionRunner` is now the one evaluation path of `screen_market` and the scanner (AC-2 parity by
  construction); `ScannerExpressionEvaluator` + `EfCoreScannerExecutionService` evaluate `ExpressionConditions` ANDed with
  the other conditions over the companies' instruments, deterministic (lowest InsCode explains); explain-why =
  `ScannerTableRow.ExpressionExplanations` (expression, as-of, basis, operand values, same as `screen_market`);
  unknowns in `ExecutionFacts.ExcludedByReason`. `describe_filter_language` lists the `ta.*` fields. Version stays "1".

## Definition Of Done

- [ ] Build and tests green outside `specs/test-baseline.md`, including architecture tests.
- [ ] AC-1..AC-7 checked; F199 F6 regression green.
