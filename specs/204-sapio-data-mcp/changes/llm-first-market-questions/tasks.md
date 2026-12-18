# Tasks: Free-form market and Codal questions go to the model planner first

Status: Rejected by the owner on 2026-12-18; superseded by `specs/217-semantic-front-door`.

## Feature Folder

`204-sapio-data-mcp/changes/llm-first-market-questions`

## Before Starting

- [ ] Gate B recorded here.
- [x] Depends On done (F204 phase 4 released).
- [ ] OQ-630..633 answered.

## Slice A — planner contract v2 (PR 1)

- [ ] A1 `ExecutableMetricCatalog`: the metric codes the scanner/lookup can execute, with Persian names, units and
      periods. One owner, used by the prompt and the validator.
- [ ] A2 Planner v2 output (kind, symbols, valueExpressions, metric codes, clarification) in `LlmScannerQueryParser`
      (or a new `MarketQuestionPlanner` it delegates to); prompt built from `describe_filter_language` + A1.
- [ ] A3 Validation + ≤1 repair; `not_data`; Persian clarification text.
- [ ] A4 F116 regex fast path: on a half match hand to the model (word numbers), never clarify.
- [ ] A5 Unit tests: contract parsing, validation, repair, the owner's three questions with recorded model outputs.

## Slice B — routing (PR 2)

- [ ] B1 `ChatScreenerOptions.PlannerFirst` + env + appsettings (off).
- [ ] B2 Gate hook after interpretation (FR-2): stock_screening / symbol_metric_lookup / none / generic
      clarification or unsupported → planner; not during a pending question; `not_data` keeps the outcome.
- [ ] B3 `MarketScreenPhrasing` and `symbol_lookup` hand-off: half matches go to the planner.
- [ ] B4 `executionFacts` planner fields (FR-7).
- [ ] B5 Gate tests: AC-4 cards untouched, switch off unchanged, pending question untouched.

## Slice C — value mode (PR 3)

- [ ] C1 `SymbolValueRunner` on `IMarketDataReader` + `MarketExpressionRunner` series (ParseValue).
- [ ] C2 Codal values via the scanner metric reader.
- [ ] C3 Composer (table + sentence + window dates + source), Telegram/Bale text, suggestions.
- [ ] C4 Billing: 1 per symbol with data, max 3, free otherwise (`AiQueryBillingOperationSelector`).
- [ ] C5 Tests: AC-2, AC-3, no data, 3-symbol cap.

## Slice D — eval and switch (PR 4)

- [ ] D1 Collect ~100 real prod questions (admin logs, read-only, needs the owner's admin session in the browser).
- [ ] D2 Extend `questions.json` (gold kind/expression/metrics) to ~150; offline routing report.
- [ ] D3 Live eval on prod after release (`chat-screener/eval`, extended for value mode); report to the owner.
- [ ] D4 Docs (`docs/scanner-mvp-scope.md`, guide section), bugs.md BUG-172 row, CHANGELOG line when the switch goes on.

## Definition Of Done

- [ ] Unit + architecture tests green; integration failures only the known cloud-env set.
- [ ] AC-1..AC-5, AC-7 verified in tests; AC-6 after release.
- [ ] Docs and CHANGELOG updated.
