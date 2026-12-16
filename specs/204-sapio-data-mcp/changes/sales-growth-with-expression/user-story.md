# Change: monthly sales growth combined with a market expression

## Feature Folder   `204-sapio-data-mcp` (change `sales-growth-with-expression`)
## Layers / Area    backend · Scanner, AI
## Priority         P2
## Complexity       S
## Depends On       204 phase 4 (PR 209–213), 116 (sales-growth scanner)
## References       specs/204-sapio-data-mcp/phase-4-chat-screener/report.md (q37), docs/scanner-mvp-scope.md,
##                  src/backend/FinancialCopilot.Application/Scanner/LlmScannerQueryParser.cs,
##                  src/backend/FinancialCopilot.Infrastructure/Financial/Scanner/EfCoreScannerExecutionService.cs

Status: Design chosen by the owner on a card 2026-12-16 05:07 UTC («ترکیب کامل دو شرط»); Gate B approved 2026-12-16 05:10 UTC.

## Story

As a chat user, when I ask «سهم‌هایی با رشد فروش ماهانه بالای ۵۰ درصد که امروز مثبت بسته‌اند», I get only the
shares that meet **both** conditions, so the answer matches my question.

## Context

The Feature 116 sales-growth fast path in `LlmScannerQueryParser` builds its plan without the model, so the market
part of the question («امروز مثبت») is silently dropped. The sales-growth executor (`ExecuteSalesGrowthAsync`) also
ignores `ExpressionConditions`. Found by the phase-4 eval (q37).

## Scope

1. Parser: with `ChatScreener:ExpressionsEnabled` on, when the fast path matches **and** the question also has a
   market-data term (`MarketScreenPhrasing.MarketTerms`, the sales words not counted), make one model call to get
   only the `marketExpression`, validate it the same way (one repair, then a Persian clarification), and attach it to
   the sales-growth plan. No market term → no model call, exactly as today.
2. Executor: in `ExecuteSalesGrowthAsync`, after the sales-growth and metric checks, run the expression conditions
   through the existing `EvaluateExpressionsAsync` on the matched companies. Keep only the companies that match, put
   `ExpressionExplanations` on their rows, and add the not-judged counts to `ExcludedByReason`.
3. Answer: the «برداشت من از پرسش» lines show the expression under the sales-growth answer too.
4. Credits: a combined sales-growth + expression run is the combined status (3 credits). A clarification and an empty
   list cost nothing (as today).

## Out of scope

- Sales growth inside the expression language (it stays daily market data only).
- Any change with the switch off.

## Acceptance criteria

- AC-1: Switch off: the sales-growth plan, model calls (zero) and answer are unchanged.
- AC-2: Switch on, q37: the plan has the sales-growth part and `close_pct > 0`; the list is their intersection; each
  row shows its growth and the expression values.
- AC-3: Switch on, sales-growth question with no market term: still zero model calls.
- AC-4: An invalid expression is repaired at most once, then a Persian clarification with no list and no charge.
- AC-5: The combined answer charges 3 credits; the eval set's q37 leaves the known-miss list.

## Assumptions

- "Market term" uses the same list as routing (`MarketScreenPhrasing.MarketTerms`); «رشد» alone is a sales word here,
  so «درصد رشد» in a sales question is read as sales growth unless a market word sits next to it (for example
  «امروز», «قیمت پایانی», «حجم»). Wrong readings go to the eval report.
