# Tasks: sales growth + market expression

Status: Gate B pending.

- [ ] 1. Parser: `NeedsMarketExpression(question)` (switch on + market term outside the sales words); on the fast path,
      one model call for `marketExpression` only, then the existing validate/repair/clarify; attach to the plan.
- [ ] 2. Executor: `ExecuteSalesGrowthAsync` filters the matched companies by `EvaluateExpressionsAsync`, adds row
      `ExpressionExplanations` and `ExcludedByReason`.
- [ ] 3. Answer text and billing: interpretation lines and the combined status (3 credits) for this plan.
- [ ] 4. Tests: AC-1..AC-5 (parser with a scripted model, executor with the in-memory scanner fixtures), eval q37
      off the known-miss list.
- [ ] 5. Docs: `docs/scanner-mvp-scope.md` line; `report.md` note.

## Definition of done

- [ ] Build and tests green outside `specs/test-baseline.md`, architecture tests included.
- [ ] AC-1..AC-5 checked.
