# User Story: Scenario Direct Answer, Feasibility and Interactive Chart

## Feature Folder

`171-option-scenarios/changes/scenario-direct-answer-and-feasibility`

## Layers / Area

Layers: backend | frontend
Area: AI · FinancialData

## Priority

P1

## Complexity

L

## Depends On

171-option-scenarios

## References

- [design](design-proposal.md) (approved at Gate A on 2026-11-29)
- `specs/171-option-scenarios/user-story.md`, `specs/171-option-scenarios/design-proposal.md`
- `docs/option-contract-analytics.md` (scenario section), `docs/domain-glossary.md` ("Option Scenarios (Feature 171)")
- Code: `src/backend/FinancialCopilot.Domain/Financial/Options/Analytics/OptionScenario.cs`,
  `src/backend/FinancialCopilot.Application/FinancialData/Options/Analytics/OptionScenarioUseCase.cs`,
  `OptionScenarioContracts.cs`, `src/backend/FinancialCopilot.Application/FinancialData/Options/OptionComparisonPolicy.cs`
  (`Fill`), `src/backend/FinancialCopilot.Application/AI/Orchestration/OptionAnalytics/OptionAnalyticsTextComposer.cs`,
  `src/frontend/src/components/app/option-scenario-card.tsx`, `src/frontend/src/lib/chat/option-analytics.ts`
- Open questions: OQ-215 to OQ-219 in `specs/open-questions.md`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a user asking what an option position earns if the share moves,
I want a direct answer in rial and percent, with only reachable outcomes highlighted, the price at which I lose
everything, and a chart I can move,
so that I understand the result without decoding a grid.

## Business Context

The owner's test of Feature 171 (2026-11-29) showed that the card is correct but does not answer the question: the user
must pick a row and a column, the best-result tile is unreachable, the entry price does not match the figures, and there
is no percentage. Feature 171 is released dark (switch `OptionAnalytics:ScenarioEnabled` off); this change is made
before the switch is turned on.

## Scope

- Entry price at an executable whole-rial price (design D1).
- Feasibility of each grid cell under the daily price band; reachable ranges per date (D2).
- Best and worst tiles from feasible cells, per volatility shift (D3).
- Scenario footer without the historical volatility line (D4).
- Direct-answer headline on the card and at the top of the text answer, with rial and percent (D5).
- Full-loss threshold: tile, table marker, chart line and area (D6).
- Interactive chart: draggable handle, slider, live readout from dense curves (D7).
- Payload `OptionAnalytics` version 3 (scenario part only); version-2 messages keep rendering.

## Out Of Scope

- A trading-holiday calendar (OQ-217; sessions are Saturday to Wednesday).
- Probability of outcomes; margin of short positions; new positions or strategies.
- Telegram-specific layout beyond the text answer's new first lines.
- Feature 170 cards (their footer is unchanged).

## Functional Requirements

1. **Entry price.** Without a user price: long enters at the ask-side five-level fill for the quantity, rounded up to whole
   rial; short and covered call at the bid-side fill, rounded down. If the book cannot fill the quantity, the Feature 170
   basis is used, rounded the same way. A user price is used as given. Payload `entryPriceSource`: `ask_fill`, `bid_fill`,
   `market_basis` or `user`.
2. **Trading sessions.** The number of sessions after the valuation date up to and including a date counts Saturday to
   Wednesday only.
3. **Reachable range per date.** Today: `[L, U]` of the trading date's band. A later date with `n` sessions:
   `[L × (1 − b)ⁿ, U × (1 + b)ⁿ]`. Only an older band stored: today's limits are `spot × (1 ± b)` and the payload says
   `band_from_earlier_day`. No band: no ranges, every node feasible, payload `band_unknown`.
4. **Node feasibility.** Each node carries `feasible` (price inside its date's range).
5. **Extremes.** Per volatility shift, the minimum and maximum P&L among feasible nodes (all nodes when no band).
6. **Full-loss threshold.** Call `K × (1 + e)` rounded down to whole rial; put `K × (1 − e − t)` rounded up. Payload carries
   the threshold, its change from today's price and the position's outcome code (`full_loss`, `premium_kept`,
   `not_exercised`). Expiry nodes beyond it are marked.
7. **Percent.** Capital basis: long = premium × size × quantity + trade fee on it; covered call = spot × shares − premium ×
   shares + trade fee on the premium (the share leg has no fee, OQ-214); short = premium received. Every node, extreme and headline item carries the percent of its P&L on
   that basis, one decimal rounded down; the payload names the basis kind.
8. **Rounding.** All P&L figures in the payload are whole rial rounded down (towards −∞).
9. **Headline.** For each requested change or target price, the Application builds an answer item: the price, the
   change, and for expiry and each earlier date that is feasible (or that the user named), the P&L and percent; plus the
   minimum sessions to reach the price and whether today is feasible. Without a requested change: the expiry result with
   no change, the break-even and the full-loss threshold.
10. **Curves.** For every valuation date and volatility shift, P&L per share-price point at 1% steps over the grid's
    change range (at most 101 points), whole rial rounded down.
11. **Text answer.** Starts with the headline lines; the rest of the text keeps its current content, with the footer of D4.
12. **Card.** Headline; tiles (break-even, full-loss threshold, best, worst following the volatility tab, days to reach);
    table with dimmed infeasible cells, a one-line note, the threshold marker row and full-loss marks, a «ریال / درصد»
    toggle; chart with the threshold line and area, a draggable handle and a slider, and a live readout.
13. **Compatibility.** A version-2 scenario payload renders as today (no headline, no feasibility, static chart).

## Data / Schema

No database change. Payload `OptionAnalytics` (persisted as message JSON) moves to version 3; new scenario members are
optional for readers.

## API (if any)

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| POST | `/api/v1/market/options/scenarios` | unchanged | `OptionScenarioAnalysis` with the new members | Behind `OptionAnalytics:ScenarioEnabled` as before |

## AI Query Path (if any)

Unchanged capability `option_scenario`, slot and billing (1 credit). Only the composed text changes.

## UI (if any)

`option-scenario-card.tsx`: headline block, threshold tile, dimmed cells, marker row, «ریال / درصد» toggle, chart handle,
slider (`input type="range"` with Persian label), readout (`aria-live="polite"`). Container queries as today; no sideways
scroll at 320px; contrast ≥ 4.5:1 in both themes. New Persian wording lives in the existing wording tables.

## Non-Functional Requirements

- Pure Domain calculation; no clock, no provider or model call.
- Readout updates within one animation frame of a pointer move; no server call on move.
- Payload size of a default scenario stays under 64 KB.

## Acceptance Criteria

- [x] AC-01: With book bid 375 / ask 376 and quantity 1, a long scenario's entry price is 376 (`ask_fill`); a short
  scenario's is 375 (`bid_fill`); a two-level fill averaging 375.4 gives 376 long and 375 short.
- [x] AC-02: Session count: from Sunday 2026-11-29 to Sunday 2026-12-06 is 5; to Wednesday 2026-12-09 is 8.
- [x] AC-03: With spot 1,533 at the upper limit, band width 3% and the dates of AC-02, the +10% cell is infeasible today
  and feasible at +7 days; +20% is infeasible at +7 days; +25% is feasible at expiry and +30% is not; −5% is feasible today.
- [x] AC-04: Best and worst tiles equal the extreme feasible cells of the selected volatility tab, and change with the tab.
- [x] AC-05: The scenario card and text show no historical-volatility line; Feature 170 cards are unchanged.
- [x] AC-06: For the owner's question, the headline names the price (1,686), the contract, «۱ قرارداد (۱٬۰۰۰ سهم)», the total
  paid, the expiry P&L and percent, the +7-day P&L and percent, and «دست‌کم ۴ جلسهٔ معاملاتی»; the text answer starts with
  the same lines.
- [x] AC-07: Percent figures: long on total paid, covered call on net capital, short on premium received with its label;
  one decimal, rounded down; P&L whole rial rounded down — checked against hand-computed fixtures.
- [x] AC-08: For a long call with strike 1,200 and exercise rate 0.05%, the threshold is 1,200 («۱٬۲۰۰ ریال یا کمتر»), with
  its distance from 1,533 (21.7% lower); it appears as a tile, a table marker row and a chart line with a shaded area;
  short and covered wording follow OQ-219.
- [x] AC-09: Dragging the chart handle or moving the slider updates the readout for every date (rial, percent,
  reachable or not, full loss or break-even at expiry) without a network request; arrow keys move the slider by one
  step; at the break-even and threshold prices the readout says so.
- [x] AC-10: At 320, 360 and 390px and 1280px, dark and light: no sideways scroll, dimmed cells still readable (contrast
  ≥ 4.5:1 for text), the slider is at least 44px tall to touch.
- [x] AC-11: A stored version-2 scenario payload renders without errors as before.
- [x] AC-12 (confirmed by the owner on production after v1.43.0, 2026-11-29) (owner, production; with Feature 171's AC-11): with the switch on, the owner's question shows the headline and
  the interactive chart.

## Assumptions

- Sessions are Saturday to Wednesday without holidays (OQ-217); the card says «بدون احتساب تعطیلات رسمی».
- The «ریال / درصد» toggle defaults to percent (owner's choice on 2026-11-29, after reviewing the card; it replaced the
  earlier rial default). A version-2 payload has no percent and shows rial without the toggle.
