# Tasks: Feature 204 Phase 3 — Market Filter Expressions in the scanner

Status: **Gate B approved 2026-12-14 19:42 UTC (joint with Feature 199 phase 1, PR 167 + PR 168).**

## Feature Folder

`204-sapio-data-mcp/phase-3-scanner`

## Before Starting

- [x] Joint Gate B approved by the owner 2026-12-14 19:42 UTC (card, «Approve with recommendations»): F199 phase-1 plan + this file; OQ-535/536 as proposed.
- [ ] F199 phase 0 B5 done (adjusted bars live) and F199 slice F1 (`TA_*` registry) merged before task 4.

## Tasks (they land inside F199 slice F PRs; one contract change)

- [ ] 1. `ScannerExpressionCondition(CanonicalExpression, LanguageVersion, Universe, AsOf?, PriceBasis)` and the optional
      collection on `ScannerQueryPlan`; serializer round-trip; old plans unchanged (F3).
- [ ] 2. Validator: parse with `FilterExpressionParser`, store the printed canonical form, map parse errors and limits to
      `ScannerClarificationItem` (Persian message) (F3).
- [ ] 3. Bar source port for the evaluator: `raw` from the current reader, `adjusted` from `IAdjustedBarStore` with
      as-of rescaling; `value` never adjusted; the exclusion reason depends on the basis (F4).
- [ ] 4. `ta.*` field names derived from the `TA_*` registry (F1); snapshot reads through F199's technical metric source;
      lag only (OQ-536) (F4).
- [ ] 5. Executor: evaluate expressions over the same eligible universe as the other conditions; AND; deterministic
      order (F4).
- [ ] 6. Explain-why mapping into F199's shared explanation shape (F3).
- [ ] 7. Tests: AC-1..AC-7; golden parity with `screen_market` (AC-2); capital-increase window fixture (AC-3);
      no-look-ahead (AC-4) (F6).
- [ ] 8. Docs: `docs/sapio-data-tools-mcp.md` (basis note), scanner docs; no CHANGELOG line until the screener switch is on.

## Definition Of Done

- [ ] Build and tests green outside `specs/test-baseline.md`, including architecture tests.
- [ ] AC-1..AC-7 checked; F199 F6 regression green.
