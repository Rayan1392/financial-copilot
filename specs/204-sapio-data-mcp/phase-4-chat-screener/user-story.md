# User Story: Feature 204 Phase 4 — Market Filter Expressions in Sapio chat

Status: **Proposed for Gate B (2026-12-15). Not approved.** Gate A covers phase 4 (design-proposal §10, §12, approved
2026-12-11 22:29 UTC). One design change against Gate A is proposed and needs the owner's answer: OQ-550.

## Feature Folder

`204-sapio-data-mcp/phase-4-chat-screener`

## Layers / Area

Layers: backend, frontend
Area: Scanner | AI | Conversations

## Priority

P1

## Complexity

M

## Depends On

- `204-sapio-data-mcp/phase-3-scanner` (done, v1.115.0): `ScannerExpressionCondition`, `ScannerExpressionConditions.Validate`,
  `ScannerExpressionEvaluator`, `MarketExpressionRunner`, `ta.*` fields, adjusted basis.
- `199-technical-analysis` phase 1 G2 (`TechnicalScreenIntentRules`, `technical_screen` capability): keeps its fixed
  phrasings; this phase handles what those rules do not read.

## References

- `specs/204-sapio-data-mcp/design-proposal.md` §10 (internal face), §12 phase 4, OQ-513 (credits).
- `src/backend/FinancialCopilot.Application/Scanner/LlmScannerQueryParser.cs` (one structured LLM call → `ScannerQueryPlan`).
- `src/backend/FinancialCopilot.Application/AI/Orchestration/SemanticCapabilityExecutors.cs` (`StockScreeningCapabilityExecutor`).
- `src/backend/FinancialCopilot.Application/AI/Orchestration/ConversationalCapabilityContracts.cs` (`stock_screening` definition).
- `src/backend/FinancialCopilot.Application/AI/SemanticIntent/` (F196 layer; routing today handles the options pack only).
- `src/backend/FinancialCopilot.Domain/Financial/MarketFilters/` (language, limits, `FilterLanguage.Version`).
- Scanner specs 007/008/094; Feature 189 (free-form routing).

## Story

As a Sapio chat user, I want to ask for a market screen in my own words, for example «سهم‌هایی که حجم امروزشان بیش از
دو برابر میانگین ۲۰ روزه است و دیروز بیش از ۱ درصد مثبت بودند» or «نمادهای با P/E زیر ۸ که از میانگین ۲۰۰ روزه بالاتر
رفتند», and get the same deterministic table the MCP `screen_market` tool gives, with a line that says exactly how
Sapio read my question, so that I can check it and change it.

## Context

- Phase 1–3 built the language, the evaluator, the MCP tools and the scanner condition. Chat cannot produce an
  expression yet: `LlmScannerQueryParser` only knows metric conditions (P/E, sales growth), and F199's fixed rules read a
  small set of technical phrasings.
- The chat screen question already reaches `stock_screening`, which makes ONE structured LLM call
  (`LlmScannerQueryParser`) and then runs the deterministic scanner. Adding the expression to that one call keeps the
  cost and latency of today's scanner answer (design target ≈ $0.0007 per question on gpt-6-luna, < 0.1 credit).
- The model never computes or returns numbers for the answer: it writes an expression; the Domain parser validates it;
  the scanner runs it; the table and the interpretation line are built from the validated plan.

## Scope

1. **Parser output** (OQ-550): the scanner parse schema gains an optional `marketExpression` object
   `{expression, universe?, asOf?, priceBasis?}`. The prompt carries a short, cacheable language guide generated from
   `FilterLanguage` (fields, `ta.*` names from `TechnicalMetricCatalog`, functions, lag, units in rials, the
   window-excludes-today rule) and 8–10 Persian examples. Metric conditions (P/E, P/S, sales growth) stay as today.
2. **Validation and one repair**: `ScannerExpressionConditions.Validate`; on a parse error the parser makes at most one
   repair call with the parser's message; still invalid → clarification item with the Persian message (no table).
3. **Plan**: `ScannerQueryPlan.ExpressionConditions` carries the validated condition; combined plans keep the AND
   semantics of phase 3. Default universe `shares` (OQ-519); default basis `adjusted` in chat (OQ-551); as-of from the
   question («دیروز», «۲۲ آذر») or the resolver's latest stored day.
4. **Routing**: `stock_screening` aliases/examples for trading-statistics screens («حجم مشکوک», «ارزش معاملات»,
   «میانگین ۲۰ روزه», «سه روز مثبت»); F199's `TechnicalScreenIntentRules` keep their phrasings (fast path, no LLM);
   symbol questions («حجم فولاد») stay on symbol lookup. Routing regression on the F189/F196 corpora.
5. **Answer**: an interpretation line above the table — as-of day (Jalali) and why, price basis, «قیمت پایانی» vs
   «آخرین قیمت», money in rials with toman in brackets — and the canonical expression as a copyable chip; each row shows
   the explain values (phase 3 `ExpressionExplanations`); excluded counts by reason in one line («۶۶ نماد به‌خاطر
   افزایش سرمایه در بازه بررسی نشد»). Web, PWA and Telegram text.
6. **Ready filters (094)**: 5 ready expression filters as chips, per OQ-552.
7. **Credits**: OQ-513 as answered — 2 credits per run, 3 when the plan also has a fundamental metric condition.
8. **Switch**: `ChatScreener:ExpressionsEnabled` (default false): off = today's parser schema and behavior.

## Out of Scope

- Codal fields inside expressions (`eps`, `sales`…): fundamentals stay metric conditions (P/E, P/S, sales growth).
- Intraday as-of, real/legal money, order book (phase 5).
- A Semantic Intent pack (unless OQ-550 is answered «pack»).
- Free-text explanations written by the model about the result rows.

## Acceptance Criteria

- AC-1: With the switch off, the parser prompt, schema and every existing scanner/087/094/116 test are unchanged.
- AC-2: The owner's question of 2026-12-09 asked in chat returns the same symbols as `screen_market` with the same
  expression, as-of and basis (golden), and the interpretation line shows that expression.
- AC-3: An eval set of ≥40 Persian screen questions (offline fixtures of model output + ≤40 live calls, owner's
  limit) gives a valid expression for ≥90 %; every wrong reading in the set is listed in the report with its cause.
- AC-4: An invalid model expression is repaired at most once; then a Persian clarification, never an error or an empty
  table.
- AC-5: A combined question (P/E + expression) returns the intersection and explains both conditions on every row.
- AC-6: F199 fixed technical phrasings and symbol lookups route as before (routing regression green).
- AC-7: Credits: 2 per expression run, 3 with a fundamental metric; a clarification costs nothing.
- AC-8: p95 answer time with a warm cache ≤ today's scanner p95 + 1 s; one LLM call per question (two only on repair).
- AC-9: The answer states as-of day, basis, price kind and units; rows show the explain values; exclusion counts by reason.

## Open Questions (owner, at Gate B)

- **OQ-550** — Gate A said a F196 Semantic Intent «screener pack». Proposal: extend the scanner parser's one LLM call
  instead (the chat already routes screen questions there; the F196 routing executes the options pack only, so a pack
  would add a second model call or new routing code). Recommended: **extend the scanner parser**; a pack can wrap the
  same validator later if multi-intent screen questions appear.
- **OQ-551** — Default price basis in chat: **adjusted** (same as the scanner; the MCP stays raw, OQ-535). The answer
  says «قیمت‌های تعدیل‌شده».
- **OQ-552** — Ready filters: «حجم مشکوک» (`volume > 2*avg(volume,20) and value > 5e9`), «دو روز مثبت با ارزش بالا»
  (`close_pct > 0 and close_pct[1] > 0 and value > 1e10`), «سقف ۲۰ روزه شکسته» (`close > max(high,20)`), «RSI از زیر ۳۰
  برگشت» (`ta.rsi14[1] < 30 and ta.rsi14 >= 30`), «بالای میانگین ۲۰۰ روزه» (`close > avg(close,200)`). Owner may edit.

## Assumptions

- `SemanticIntent` Mode on prod does not affect this path (it reads option questions only).
- Prod routes «سهم‌هایی که حجم …» to `stock_screening` today or after the alias change; task 0 checks this on prod logs
  before the parser work.
