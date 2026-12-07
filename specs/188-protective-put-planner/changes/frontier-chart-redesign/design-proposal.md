# Change: frontier chart redesign (Feature 188, part B)

Status: **Gate A and Gate B approved 2026-12-07 by Kamran** (decision card «تأیید طرح و برنامه», with OQ-426 and OQ-427 as proposed)

## Feature Folder   `188-protective-put-planner/changes/frontier-chart-redesign`
## Layers / Area    frontend · FinancialData (options)
## Priority         P1
## Complexity       M
## Depends On       188-protective-put-planner (slice 2 merged, PR 52; solver service PR 64)
## References       specs/188-protective-put-planner/design-proposal.md (B.7, AC-B10), src/frontend/src/components/app/option-hedge-card.tsx, src/frontend/src/lib/chat/option-hedge.ts, src/frontend/src/components/ui/chart.tsx, docs/option-hedge-optimizer.md

## Request (Kamran, 2026-12-07)

The owner asked to redesign the web card's Sampled Pareto Frontier chart: a new title, real axes with titles, numeric
scales, units and grid lines, responsive full width, linear scales from real values, solid certified and hollow
approximate points, the unhedged state as a reference that does not hurt readability, a hover/tap tooltip, a point
selection that shows the hedge, dashed connectors only, light/dark/mobile checks, Pareto and solver wording moved to
a technical-details section. Data only from the engine's output; nothing hard-coded; engine logic unchanged.

## Discovery

- The payload already carries every kept frontier point of every expiry (`sampledFrontier`, built in
  `ProtectivePutHedgeUseCase`), each with its full result: legs, contracts, ask levels, `requiredBudgetRial` (premium
  plus trade fee, B.3), `outcomes` per baseline (signed `maxNetLossRial`, `percentOfBaseline`), `coverage`,
  `coveredShares`, execution facts, certification and gaps. `analysis.unhedged` carries the no-hedge outcomes and
  `holding.shares`, `underlyingPrice` give today's value. No backend change is needed.
- Today's chart (`Frontier` in `option-hedge-card.tsx`) is a 280×140 SVG without axis titles, scales or grid, drawn
  only from the six listed points, and capped at `max-w-sm`.
- Recharts 2.15 and the shadcn `ChartContainer` (`components/ui/chart.tsx`) are already used by
  `option-scenario-card.tsx` and the financial charts; theme colours come from CSS variables, so light and dark work
  the same way as those charts.
- Telegram renders the hedge answer as text (`OptionHedgeTextComposer`); this change is web only.

## Design

1. **Title** «هزینهٔ بیمه در مقابل حداکثر زیان سرمایه». The term Sampled Pareto Frontier, the 1% sampling, the
   certification sentence, gaps and the count of undetermined samples move to a collapsible «جزئیات فنی» under the
   chart (AC-B10 keeps its content; only its place changes).
2. **Data**: every point of `expiry.sampledFrontier` of the open expiry (not only the six listed). x =
   `result.requiredBudgetRial ÷ 10` (toman); y = the current-baseline outcome's `percentOfBaseline × 100` (signed: a
   gain is negative and drawn below 0). Undetermined samples are not drawn (AC-B10).
3. **Axes**: Recharts `ScatterChart` in `ChartContainer`, both axes `type="number"`, `scale="linear"`, domain from the
   data with "nice" ticks (x from 0; y from min(0, smallest) to the largest frontier loss). Axis titles «هزینهٔ خرید
   اختیار فروش با کارمزد (تومان)» and «حداکثر زیان در سررسید (٪ ارزش امروز)»; tick labels in Persian digits, toman
   abbreviated (هزار / میلیون / میلیارد); horizontal and vertical grid lines.
4. **Marks**: certified points filled, approximate points hollow (same colour, same size); the selected point gets a
   ring. Points are joined in cost order by a thin dashed line (no solid line), so nothing suggests a solution between
   samples.
5. **Unhedged reference**: its max loss is 100% at zero cost, far above the frontier. Proposal (OQ-426): keep the
   y-scale fitted to the frontier and show the unhedged state as a labelled marker pinned to the top edge at x = 0
   with an upward arrow («بدون پوشش: زیان تا ۱۰۰٪، هزینه ۰»), plus the same figures in the tooltip of that marker.
   Alternative: include 100% in the scale (simple, but the frontier is squeezed into the lower part of the plot).
6. **Tooltip** (hover on desktop, tap on touch): cost (toman), max loss in toman and percent (current baseline; entry
   baseline too when given), minimum net value at expiry = Q·S − L_S (from `holding.shares × underlyingPrice` and the
   point's signed loss), and coverage percent.
7. **Selection** (click or tap): a details panel below the chart with that point's legs (contract, strike, ask level
   price, contracts, contract size), total contracts, required budget, outcomes per baseline, coverage and execution
   facts, reusing the existing `ResultBlock`. Default selection (OQ-427): none, with a one-line hint. The six-point list
   becomes quick-select chips (zero loss, 5/10/20/30% loss, maximum protection) that select the same points.
8. **Layout**: full card width, height 240 px (mobile) / 300 px (≥ sm), `ResponsiveContainer`; RTL text with the x
   axis increasing left to right as in the other charts; keyboard focus moves between points (Tab) and Enter selects.
9. **Wording**: neutral (OQ-193): «بیمه» is the owner's own word; no «بهترین/مناسب/پیشنهاد/فرصت».

Out of scope: the engine, the payload, Telegram, the other expiries' frontier (they keep their current text; a chart
per expiry → backlog if wanted).

## Plan (Gate B)

1. `lib/chat/option-hedge.ts`: pure mapping `frontierChartData(analysis, expiry)` (points with x, y, kind, labels,
   minimum net value, coverage; unhedged reference; nice tick helper) and the new strings; unit tests (real payload
   fixture, signs, gains below zero, no hard-coded values, certified/approximate flags, sorting, empty frontier).
2. `components/app/option-hedge-frontier-chart.tsx`: the Recharts chart, tooltip, selection, chips, technical-details
   collapsible; replaces `Frontier` in `option-hedge-card.tsx`.
3. Component tests (Vitest + Testing Library): axis titles, units, solid/hollow, dashed connector, tooltip fields,
   selection panel shows the point's legs, technical terms only inside «جزئیات فنی», neutral-wording test.
4. Browser check (Playwright, existing fixture approach): light, dark and a 390 px phone screenshot; console clean.
5. Docs: `docs/option-hedge-optimizer.md` (card section), AC-B10 note in the 188 design proposal, CHANGELOG not touched
   while `OptionAnalytics:HedgeEnabled` is off.
6. Frontend lint, type check, tests; PR into develop.

## Open questions

- **OQ-426** Unhedged reference: off-scale marker at the top edge (proposed) or 100% inside the scale.
- **OQ-427** Default selection: none with a hint (proposed) or maximum protection selected.

## Implementation notes (2026-12-07)

All six plan steps are done. Deviations from the text above, none of them changes the approved behaviour:

- **Custom SVG instead of Recharts** (items 3 and 8, plan step 2): the chart is a plain SVG sized by a
  `ResizeObserver`, so jsdom tests can check ticks, marks and interaction, and the unhedged marker, tick placement in
  RTL text and the touch targets need no Recharts workarounds. Scales stay linear and come from the payload only.
- **Height breakpoint** by the chart's own width (300 px from 520 px wide, else 240 px) instead of the viewport's `sm`,
  because the card sits in a narrower chat column.
- **Tooltip loss in rial** (item 6): the owner's request names rial and percent; the proposal said toman.
- **Selected point's statement**: «محاسبهٔ قطعی» or the approximate text with its gaps, instead of the
  maximum-protection sentence, which would describe a different result.
- **AC-B10**: content unchanged; the Sampled Pareto Frontier name, certification and gaps are now inside «جزئیات فنی».

Evidence: `evidence/browser/` (light, dark, 1280/700/390/320 px, selected point, answer picture).

