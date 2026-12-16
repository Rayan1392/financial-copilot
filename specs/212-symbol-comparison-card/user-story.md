# User Story: Symbol comparison card

## Feature Folder

`212-symbol-comparison-card`

## Layers / Area

Layers: backend | frontend | telegram-gateway
Area: AI | Conversations | Billing

## Priority

P1

## Complexity

M

## Depends On

156-symbol-snapshot-default-card (including change `symbol-card-enrich`, PR 229)

## References

- `specs/212-symbol-comparison-card/design-proposal.md` (Gate A and Gate B approved 2026-12-16 14:20 UTC)
- `specs/156-symbol-snapshot-default-card/user-story.md` and `changes/symbol-card-enrich/` (card data, 3-credit tariff)
- `specs/199-technical-analysis/` (daily technical summary gauge)
- `specs/159-valuation-gauges/` (P/E vs own average)
- Code: `Application/AI/Orchestration/SymbolSnapshot/*`, `ConversationTaskStateContracts.cs` (dialogue gate),
  `FollowUps/FollowUpSuggestionPipeline.cs`, `Infrastructure/AI/OrchestrationV2/Workflow/FinancialCopilotWorkflowDefinition.cs`
- Open questions OQ-572..OQ-575

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user,
I want to send only the names of two or three symbols («بجهرم و بپیوند») and see them side by side,
so that I can compare them at a glance instead of getting "unsupported" after a long wait.

## Business Context

On 2026-12-16 «نماد بجهرم و بپیوند» went to the model router for ~8.6 s and ended `unsupported_semantic_intent`.
A message of bare tickers is unambiguous and needs no model call: the gate answers it with a comparison of the data
the symbol-only card (F156) already reads.

## Scope

- Gate rule: a message (≤ 80 chars) that is only 2..6 known tickers, optionally led by «نماد/نمادهای/سهم/سهام»,
  separated by spaces, «،», «,», «و» or «با», routes to capability `symbol_comparison` without a model call.
- 2–3 symbols → comparison card; each column = one symbol, read in parallel (own DI scope per column).
- Rows: last price and change, daily technical summary gauge, P/E vs its own average, latest monthly sales and YoY,
  latest quarterly net profit and EPS. A row whose data no column has is hidden.
- 4–6 symbols → free reply asking to pick up to three, with a chip that compares the first three and a chip per symbol (OQ-572).
- Follow-ups: one symbol-card chip per symbol and «تحلیل تکنیکال X» where the technical data exists.
- Telegram/Bale: same content as text blocks per symbol, same chips (OQ-574).
- Switch `SymbolSnapshot:ComparisonEnabled` (default true); also off when the symbol card is off.

## Out Of Scope

- «مقایسه X و Y» wording: stays on the industry comparison path (OQ-573).
- More than three columns, custom rows, a comparison picture for Telegram (later).

## Functional Requirements

1. The gate rule runs after the single-symbol card rule and never matches when a pending action, an insight event or
   any non-ticker word is present; a trailing connector or an unknown word sends the message to the existing path.
2. Credits: 3 × number of columns that have data (OQ owner decision 2026-12-16); a hold of 3 × requested columns is
   taken before reading; a card with no data or the >3 reply is free (`InformationalReply`).
3. Completion status `SymbolComparisonAnswered.N` settles `N × 3` fixed credits.
4. `DetectedIntent.SymbolComparison` is appended last (persisted as int).
5. Payload `SymbolComparisonCard` (version 1) travels through the workflow, persistence, API and admin chat history.

## Data / Schema

No table or migration. New payload field in stored assistant messages.

## API (if any)

No new endpoint. `AiQueryResponse`/conversation message payload gain `symbolComparisonCard`.

## AI Query Path (if any)

Gate-routed (`GateRoutedOnly`) capability `symbol_comparison` on the V2 path; no model call. Missing data → `NoData`
(free); some columns missing → `Partial`, charged for columns with data.

## UI (if any)

Web: `SymbolComparisonCard` (`src/frontend/src/components/app/symbol-comparison-card.tsx`). Wide layout (container
≥ 560 px): label column + one column per symbol; narrow: symbol columns with labels above each row. No horizontal
scroll at any width (owner rule), light and dark.

## Non-Functional Requirements

- Column reads run in parallel, each with its own scope; the P/E section has the gauge section timeout.
- No model call on the route.

## Acceptance Criteria

- [x] «نماد بجهرم و بپیوند» and «بجهرم با بپیوند» route to `symbol_comparison` with zero model calls.
- [x] Messages with a non-ticker word, a pending action, one symbol, or a trailing connector do not route here.
- [x] 2 columns with data charge 6 credits, 3 charge 9; no data is free; the >3 reply is free with chips.
- [x] Web card shows 2 and 3 columns at 320–1000 px, light and dark, with no horizontal overflow (browser check evidence).
- [x] Telegram text lists each symbol's block and the same chips.
- [x] Switch off → the message goes to the existing path.

## Assumptions

- Ticker matching uses the same resolver as the symbol-only card; ambiguous multi-word names match longest first (≤ 3 words).
