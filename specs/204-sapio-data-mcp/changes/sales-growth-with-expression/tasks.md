# Tasks: sales growth + market expression

Status: Gate B approved by the owner on a card 2026-12-16 05:10 UTC. Implemented.

- [x] 1. Parser: `NeedsMarketExpression(question)` (switch on + market term outside the sales words); on the fast path,
      one model call for `marketExpression` only, then the existing validate/repair/clarify; attach to the plan.
- [x] 2. Executor: `ExecuteSalesGrowthAsync` filters the matched companies by `EvaluateExpressionsAsync`, adds row
      `ExpressionExplanations` and `ExcludedByReason`.
- [x] 3. Answer text and billing: interpretation lines and the combined status (3 credits) for this plan. (Already covered:
      `MarketScreenTextComposer.Applies` and `MarketScreenBillingPolicy.StatusFor` treat a sales-growth plan with an
      expression as combined; with an expression the not-judged counts are the expression's own reasons.)
- [x] 4. Tests: AC-1..AC-5 (parser with a scripted model, executor with the in-memory scanner fixtures), eval q37
      off the known-miss list.
- [x] 5. Docs: `docs/scanner-mvp-scope.md` line; `report.md` note.

## Definition of done

- [x] Build and tests green outside `specs/test-baseline.md`, architecture tests included.
- [x] AC-1..AC-5 checked.
