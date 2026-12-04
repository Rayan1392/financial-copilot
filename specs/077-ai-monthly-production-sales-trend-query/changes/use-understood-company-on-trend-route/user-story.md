# BUG-105 — Monthly sales trend uses the understood company

## Feature Folder   `077-ai-monthly-production-sales-trend-query/changes/use-understood-company-on-trend-route`
## Layers / Area    backend · AI
## Priority         P1
## Complexity       S
## Depends On       None
## References       `design-proposal.md` (this folder), `specs/bugs.md` (BUG-105, BUG-054),
##                  `src/backend/FinancialCopilot.Infrastructure/AI/OrchestrationV2/Workflow/FinancialCopilotWorkflowDefinition.cs`,
##                  `src/backend/FinancialCopilot.Application/AI/Orchestration/MonthlyActivityTrendIntentRules.cs`,
##                  `src/backend/FinancialCopilot.Application/AI/Orchestration/DeterministicCapabilityInterpreter.cs`,
##                  `specs/178-chat-question-understanding/ImplementationReport.md` (deviation 3)

## Story
As a customer asking for a company's monthly sales trend, I want the answer to be about the company I named,
whatever words («چارت», «نماد شرکت», a long symbol) surround it, so that a clear question gets its chart.

## Scope
- A: the V2 monthly activity trend branch takes the company from the validated frame's `CompanyOrSymbol` slot,
  then Feature 178's `EntityCorrection.Symbol`, then the text parser (no frame). The route log line reports the same value.
- B: `MonthlyActivityTrendIntentRules.ExtractCompanySymbol` filters tokens with the shared
  `DeterministicCapabilityInterpreter.IsNonEntityWord`, keeping only route-specific words in its own list; the
  single-token length limit rises from 6 to 12 (BUG-054).

## Out of scope
- C: a "symbol not found" reply on this route for a word that is no company (Feature 178 backlog item stays).
- Routing the framed question fully through `MonthlyActivityTrendCapabilityExecutor`.
- Billing, routing precedence, data retrieval, frontend.

## Acceptance criteria
1. «چارت روند فروش فولاد» runs the monthly trend for «فولاد».
2. «روند فروش نماد شرکت فرابورس را نشون بده» runs the monthly trend for «فرابورس».
3. «روند فروش ماهانه بازرگام را نشان بده» extracts «بازرگام» (BUG-054).
4. When a frame carries a valid company, the route uses it even if the text parser would pick another word.
5. Without a frame (V1/rollback) the text parser alone gives the results in 1–3.
6. Existing extraction tests (two-word symbols such as «فن افزار», ZWNJ symbols, «میتونی نمودار فروش …»,
   golden «نمودار روند فروش فولاد») still pass.
7. Tests use fakes only (no TSETMC/OpenAI); no failure outside `specs/test-baseline.md`.

## Assumptions
- The frame's `CompanyOrSymbol` value is a canonical symbol accepted by `IMonthlyActivityTrendQueryUseCase`
  (the semantic executor already passes it the same way).
