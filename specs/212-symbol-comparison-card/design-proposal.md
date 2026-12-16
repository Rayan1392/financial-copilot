# Design Proposal: Symbol comparison card (2–3 bare symbols)

Status: Approved — Gate A and Gate B approved together by the owner 2026-12-16 14:20 UTC (card «تأیید طرح و برنامه», OQs as recommended)

## Feature Folder   `212-symbol-comparison-card`
## Layers / Area    backend | frontend | telegram-gateway · AI | Conversations | Billing | Telegram
## Priority         P2
## Complexity       M
## Depends On       156-symbol-snapshot-default-card, 156 change `symbol-card-enrich` (PR 229, technical section), 159 valuation gauges, 199 phase 1 overview
## References       `SymbolSnapshotIntentRules`, `ConversationTaskStateService.TryInterpretSymbolSnapshotAsync`,
                    `SymbolSnapshotUseCase`, `IEligibleSymbolResolver`, `ValuationGaugeCardsUseCase`,
                    `ValuationGaugeBillingPolicy` (fixed-credit status pattern), `TechnicalOverviewQuery`,
                    frontend `symbol-snapshot-card.tsx`, `docs/domain-glossary.md`

## Trigger (owner, 2026-12-16)

«نماد بجهرم و بپیوند» returned `unsupported_semantic_intent` after 8.6 s of model routing (7 211 tokens,
0 credits). Cause: the bare-ticker gate (Feature 156) compacts the whole message to one key
(«بجهرموبپیوند»), finds no company, and the turn falls to the model, which has no capability for
"several symbols, nothing else".

## Proposal

When a message is **only 2–3 eligible company tickers** (optionally led by «نماد / نمادهای / سهم / سهام»),
a fixed gate answers with one comparison card, without a model call. Columns are the symbols, rows are:

| Row | Source (same use case as the full answer) |
|---|---|
| آخرین قیمت + تغییر روزانه | `IMarketQuoteResolver` (as the symbol card) |
| تحلیل تکنیکال روزانه: summary gauge + oscillator/MA labels | `TechnicalOverviewQuery` (as PR 229) |
| P/E: current value + distance to its own average | `ValuationGaugeCardsUseCase` (P/E card only) |
| فروش ماهانه: latest month, amount, YoY % | `IMonthlyActivityTrendQueryUseCase` |
| سود خالص فصلی: latest quarter, YoY %, EPS | `IQuarterlyFinancialReportsQueryUseCase` |

Each cell is an isolated section (as the symbol card): a failure or missing data shows a short muted note in
that cell only. No "winner" marking: the card shows numbers, not advice.

### Recognising the message (no model)

- Split on «و», «،», «,», «/», «-», «با» and spaces; drop the leading filler words above.
- Every part must resolve to exactly one eligible company (`IEligibleSymbolResolver`); duplicates are merged.
- Space-only lists («بجهرم بپیوند») are taken only when the whole compact text is **not** itself a ticker,
  so multi-word tickers keep today's single card.
- Messages with any other word (e.g. «مقایسه», «بهتره», «کدوم») keep today's routes; in particular
  «شگل و شوینده را مقایسه کن» stays on `symbol_pair_within_industry` (OQ-573).
- A pending clarification keeps the message for itself, as for the single card.

### Credits (owner decision 2026-12-16)

3 credits × the number of symbol columns that have data (owner: the symbol card is moving to 3 credits).
Pattern of `ValuationGaugeBillingPolicy`: hold `3 × n` before execution, settle with
`SymbolComparisonAnswered.<n>`; a column with no data at all is not charged; nothing charged when no column
has data. The per-symbol price is one config value shared with the symbol card (`SymbolSnapshot:CreditsPerCard`),
so both stay equal when the price changes.

### More than three symbols (OQ-572)

Recommended: a free short reply «کارت مقایسه حداکثر سه نماد را کنار هم نشان می‌دهد» with chips: one chip
«مقایسهٔ X، Y و Z» (the first three) and one chip per symbol (its own card). Alternative: show every
symbol's card one after another (n × 3 credits at once, long answer).

### Layout (mockups in `mockups/`)

- Desktop ≥ 560 px: label column on the right + one column per symbol.
- Phone: the row label spans the full width, the 2–3 values sit under it side by side; gauges shrink.
- No horizontal scroll at 320–1000 px (checked in the mockups at 360 and 760, light and dark).
- Under the card: «n×3 اعتبار مصرف شد», chips: each symbol (opens its card), «تحلیل تکنیکال X» per symbol.
- Telegram/Bale: text, one block per symbol (price, technical summary, P/E, monthly sales, quarterly profit),
  same chips (OQ-574).

### Speed

Reads per symbol run in parallel, each symbol in its own DI scope (no shared `DbContext`), with the card's
section timeout and one turn budget (proposed 5 s). Expected ~1–2 s instead of ~20 s.

## Alternatives

1. Let the model route bare lists to `symbol_pair_within_industry` — slower, costs tokens, and that answer is an
   industry valuation table, not a summary.
2. Show n stacked symbol cards — no side-by-side reading, long on phones.

## Risks

- A word that is both a ticker and a common word inside a list («نماد», «سهم»): fillers only at the start.
- Owner's 3-credit symbol card is not yet in code (today the card settles as a normal 1-credit answer); this
  feature introduces the shared setting; changing the single card's price stays in its own thread.

## Open questions

- OQ-572 More than three symbols: chips reply (recommended) or all cards one after another?
- OQ-573 Should «مقایسهٔ X و Y» (with the word مقایسه) also get this card instead of the industry comparison?
  Recommended: no, keep it unchanged in this feature.
- OQ-574 Telegram/Bale in the same release as text (recommended) or later?
- OQ-575 Rows: price, technical summary, P/E, monthly sales, quarterly net profit + EPS. Add or remove any?
