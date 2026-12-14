# User Story: Feature 204 Phase 3 — Market Filter Expressions in the scanner

Status: **Gate B approved 2026-12-14 19:42 UTC by the owner (card «Approve Gate B for phase 1 (PR 167 + MCP phase 3 PR 168)?» → «Approve with recommendations»), jointly with Feature 199 phase 1.**

## Feature Folder

`204-sapio-data-mcp/phase-3-scanner`

## Layers / Area

Layers: backend
Area: Scanner | FinancialData

## Priority

P1

## Complexity

M

## Depends On

- `204-sapio-data-mcp/phase-1-market-tools` (done: Domain `MarketFilters` parser and evaluator, on prod).
- `199-technical-analysis` phase 0 B5 (adjusted bars, `IAdjustedBarStore`, `AdjustedDailyBars`, PR 151).
- `199-technical-analysis/phase-1-overview-screener` slice F (one scanner contract change, OQ-512). F1 (`TA_*` metric
  registry) comes before item 4 below.

## References

- `specs/204-sapio-data-mcp/design-proposal.md` §10 (internal face), OQ-512, OQ-513.
- `specs/199-technical-analysis/phase-1-overview-screener/tasks.md` slice F (Gate B package PR 167, same text as agreed 2026-12-14).
- `src/backend/FinancialCopilot.Application/Scanner/ScannerPlanContracts.cs` (`ScannerQueryPlan`, `ScannerCondition`).
- `src/backend/FinancialCopilot.Domain/Financial/MarketFilters/` (`FilterLanguage`, `FilterExpressionParser`, `FilterEvaluator`).
- `src/backend/FinancialCopilot.Application/FinancialData/Technical/Bars/AdjustedBarContracts.cs` (`IAdjustedBarStore`).
- Scanner specs 007/008/009/094.

## Story

As a Sapio user who screens the market, I want one scanner run to combine a trading-statistics expression (for example
`volume > 2*avg(volume,20) and close_pct > 0`) with fundamental metric conditions (P/E, sales growth) and technical
conditions (F199), so that I get one list with a reason for every row.

## Scope

1. `ExpressionCondition {expression, universe, asOf, priceBasis}` in `ScannerQueryPlan`, added as an optional collection
   beside `Conditions` (the same way `SalesGrowth` was added), so existing plans and saved plans stay byte-identical (F6).
2. The plan stores the **canonical** expression text that the parser prints back, plus the language version. It never
   stores the user's raw words. This keeps the plan rule "no raw user expressions".
3. Validation is done by the existing Domain parser: limits, unknown names and windows give a clarification item, not
   an exception.
4. Price basis: `adjusted` by default in the scanner (from `IAdjustedBarStore`), `raw` on request. For a past as-of day,
   the bars are rescaled so that the as-of bar equals its raw value. No later event changes a past answer's absolute
   thresholds (`close > 5000`), and nothing looks ahead. Volume follows the adjusted store's rule. `value` (rials)
   is never adjusted. With `adjusted`, the `price_adjustment_in_window` exclusion goes away; with `raw` it stays.
5. Technical snapshot fields (F199 slice F1) can be named in expressions, for example `ta.rsi14` and
   `ta.rating_summary`. The names come from the `TA_*` metric registry: there is one list, and FilterLanguage reads it.
   Lag `[n]` works when the snapshot history exists. A missing snapshot gives `missing_data`, never 0. Crossover
   events stay in F199 `SignalCondition` ("within N days" semantics).
6. AND semantics with metric, signal and expression conditions; one evaluation over the eligible universe; a
   deterministic order.
7. Explain-why: the expression evaluator's `explain` terms map into the shared explanation shape that F199 F3 owns
   (term, value, unit, passed). The MCP answer shape does not change.
8. Credits: as OQ-513 (answered): a scanner run costs 2 credits, 3 when combined with fundamentals.

## Out of Scope

- The chat screener pack (phase 4, F196 Semantic Intent) and ready filters.
- MCP tool changes. The MCP tools keep `raw` as the default until the owner decides otherwise (OQ below).
- Intraday data.

## Acceptance Criteria

- AC-1: Every 007/008/094 test and saved plan gives identical results (shared with F199 F6).
- AC-2: A plan with only an `ExpressionCondition` returns the same set as `screen_market` with the same expression,
  universe, as-of and `raw` basis (golden: the owner's question on 2026-12-09).
- AC-3: With `adjusted` basis, the rows that `raw` excluded as `price_adjustment_in_window` are evaluated; a unit test
  with a capital increase inside the window shows the right `avg`/`max` values.
- AC-4: A past as-of answer with `adjusted` basis does not change after a later adjustment event (test).
- AC-5: A combined plan (expression + P/E + `TA_*`) returns the intersection, and each row explains every condition.
- AC-6: An invalid expression yields a clarification item with the parser's message (Persian), not an error.
- AC-7: `ta.*` names in expressions resolve only through the registry; an unknown name is a clarification item.

## Open Questions (answered at Gate B, recommendations accepted)

- OQ-535: Should the MCP tools switch to `adjusted` by default once the store is live? Proposal: no. Keep `raw`,
  add `priceBasis` as an optional tool argument.
- OQ-536: Should window functions (`avg(ta.rsi14,5)`) be allowed on snapshot fields in phase 1? Proposal: only lag
  `[n]` at first; windows once the snapshot history backfill (F199 C2) is verified.

## Assumptions

- `IAdjustedBarStore.ReadCurrentAsync` gives the latest generation; rescaling to a past as-of day uses the cumulative
  factor at that day.
