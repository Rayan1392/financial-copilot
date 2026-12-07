# User Story: Ranking Of All-Green Shares

## Feature Folder

`190-green-valuation-ranking`

## Layers / Area

Layers: backend · frontend · telegram-gateway (text answer only, no gateway change)
Area: AI · FinancialData · Conversations

## Priority

P1

## Complexity

M

## Depends On

184-green-valuation-buyers, 148-cyclicalwaves-v2-independent-financial-data-provider, 189-free-form-question-routing,
183-askable-question-catalog, 186-sapio-product-guide

## References

- `specs/190-green-valuation-ranking/design-proposal.md` (approved at Gate A on 2026-12-07)
- `specs/184-green-valuation-buyers/user-story.md` (all-green rule, screen, card conventions, billing)
- `specs/189-free-form-question-routing/user-story.md` (rewrite targets, meaning words, round-trip test)
- `specs/open-questions.md`: OQ-193 (neutral wording), OQ-377 (screener question), OQ-413–OQ-417 (this feature)
- Code: `Domain/Financial/Valuation/ValuationVerdict.cs`, `Application/FinancialData/GreenValueBuyers/GreenValuationScreen.cs`,
  `Application/AI/Orchestration/GreenValueBuyers/GreenValueBuyersIntentRules.cs`,
  `Application/AI/Orchestration/FollowUps/GreenValueBuyersFollowUps.cs`,
  `Application/AI/Orchestration/AskableQuestions/AskableQuestionCatalogContent.cs`
- `docs/domain-glossary.md` terms: valuation gauge, equilibrium range

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user,
I want to ask «سه سهم سه‌سبز اول رو بگو» or «کدام سهم‌ها سه‌سبزند؟» and get today's all-green shares in a stated order,
so that I can see which shares sit furthest below their own historical P/E, P/S and equilibrium middles, without
reading it as a buy recommendation.

## Business Context

On 2026-12-07 the owner's question «سه سهم سه‌سبز اول رو بگو» got an Unsupported answer. Feature 184 already computes
the all-green set (for its buyer answers); the plain list was left in the backlog (item 14, OQ-377). This feature
answers it on web `/chat`, phone `/m` and Telegram.

## Scope

- Domain value object for the discount of each green gauge and their average / weakest.
- A gate-routed chat answer `green_valuation_ranking` with a card and a text answer, behind a switch (default off).
- Fixed routing rules, Feature 189 rewrite target, follow-ups to the Feature 184 questions.
- Askable-question catalog entry and product-guide line.

## Out Of Scope

- Fund or major-holder buying in the score (OQ-414) → backlog («bought by funds» column).
- Band-relative distance (alternative (c)), liquidity or P/E-outlier filters (OQ-416) → backlog.
- Gauge history («green last month») — backlog item 15.
- Stock screener (`stock_screening`) changes.

## Functional Requirements

1. **Discount (Domain).** `ValuationDiscount.Create(verdict, pe, peMean, ps, psMean, price, median)` in
   `FinancialCopilot.Domain.Financial.Valuation`. Only for `verdict.IsAllGreen` (otherwise `ArgumentException`).
   `Pe = (peMean − pe) / peMean`, `Ps = (psMean − ps) / psMean`, `Equilibrium = (median − price) / median`, each a
   fraction in (0, 1]; `Average` = arithmetic mean of the three; `Weakest` = the smallest. Exact decimals; rounding only
   at display (one decimal of a percent).
2. **Orders.** `GreenRankingOrder`: `Average` (default, OQ-413), `Weakest`, `Pe`, `Ps`, `Equilibrium`. Each orders by its
   discount descending; ties by symbol (ordinal). The order is the only ranking rule; no other weight.
3. **Use case.** `GetGreenValuationRankingUseCase.ExecuteAsync(GreenRankingRequest(order, count), ct)` reads
   `IGreenValuationScreen` (no new data source, same cache), builds one discount per share, orders them and returns the
   card and the first `count` rows for the text. Empty state: no green share today → a free sentence without a card
   («امروز هیچ سهمی هر سه عقربه‌اش سبز نیست.») with the coverage line.
4. **Count (OQ-415).** The number named in the question (Persian/Arabic/Latin digits and the words یک…بیست, e.g. «سه»,
   «۵», «ده»), clamped to 1–20; none named → 10. The card always lists all green shares up to 100 rows, then
   «و n سهم دیگر»; the first `count` rows are marked.
5. **Routing (fixed rules).** `GreenValuationRankingIntentRules.TryMatch(message)` returns (order, count) when the
   folded message has the Feature 184 green phrase (`GreenValueBuyersIntentRules.IsGreenPhrase`, shared, not copied)
   and **none** of the F184 buyer, fund or holder words, and is ≤ 220 characters. Order words: «ضعیف‌ترین» → `Weakest`;
   only one of «P/E | پی‌ای», «P/S | پی‌اس», «تعادلی» named together with a sort word («مرتب», «براساس», «بر اساس») →
   that gauge; otherwise `Average`. The rules run right after the F184 rules. A message naming a resolvable share is
   not taken (it stays with `valuation_gauges`). Existing examples of `valuation_gauges`, `green_value_fund_buyers`,
   `green_value_major_holder_buyers`, `stock_screening` route as before.
6. **Rewrite target (Feature 189, OQ-417).** Registry definition with `RewriteHints`: «سهام ارزان / زیر ارزش / ارزنده
   بازار (بدون نام سهم و بدون خریدار)» · «کدام سهم‌ها سه‌سبزند» · «رتبه‌بندی یا فهرست سه‌سبزها»; example
   «کدام سهم‌ها سه‌سبزند؟». Listed only while the switch is on. The F189 round-trip test covers it. The prompt's
   «ارزان» note gains: with no share and no buyer word → this answer.
7. **Card.** `GreenValuationRankingCard` schema version 1: valuation time (UTC and Jalali day), gauge fetch time, order,
   count, tiles (green shares today, tickers covered), coverage (`GreenValuationCoverage`), rows (rank, symbol, company,
   P/E today/mean/discount, P/S today/mean/discount, price/median/discount, average, weakest), `MoreRows`. Payload
   computed on read. The card carries every discount, so re-sorting on the client needs no request.
8. **Card UI.** `green-valuation-ranking-card.tsx`: title «سهام سه‌سبز امروز»; sort line «مرتب‌شده بر اساس: {order}»
   with labels میانگین فاصله از میانگین تاریخی · ضعیف‌ترین عقربه · فاصلهٔ P/E · فاصلهٔ P/S · فاصله از قیمت تعادلی;
   a sort selector with the same five; columns as requirement 7 (percent as «۳۸٫۲٪ زیر»); tapping a symbol asks the
   valuation-gauges question of that share; tiles, coverage line, valuation-time line and «این فهرست توصیهٔ خرید یا
   فروش نیست»; stacked rows at 375 px without sideways scroll; light and dark.
9. **Text answer.** Title, sort line, the first `count` rows («۱. اخابر — P/E ۲۶٫۶٪، P/S ۳۸٫۲٪، قیمت تعادلی ۶۵٫۱٪ زیر
   میانگین؛ میانگین ۴۳٫۳٪»), coverage line, valuation-time line, no-advice line. Used for Telegram, history and copy.
10. **Neutral wording (OQ-193).** Card, text and follow-ups never contain «بهترین», «برترین», «پیشنهاد», «توصیه به خرید»,
    «بخرید», «فرصت خرید». A unit test checks the composer and card labels against this list.
11. **Follow-ups (OQ-414).** «کدام صندوق‌ها سهام سه‌سبز خریدند؟» and «کدام سهامداران عمده سهام سه‌سبز خریدند؟», each
    only when its F184 switch is on.
12. **Billing and switch.** 1 credit when the card has at least one row; the empty state is free. Switch
    `GreenValuationRanking:Enabled` (default false) through `ChatCapabilityAvailability`.
13. **Catalog and guide.** Askable-question catalog: «کدام سهم‌ها سه‌سبزند؟» in the valuation topic, visible only with the
    switch on. Product guide content (Feature 186): one line for the question.
14. **Log.** One line per answer: order, count, green shares, rows, outcome, duration, correlation id. No user text.

## Data / Schema

None. Reads the Feature 148 gauge tables through the existing Feature 184 screen. No migration.

## API (if any)

No new endpoint. The card travels as a new assistant block on the existing chat contracts
(`AiFacadeContracts`, `AiFacadeHttpMapper`, conversation history), like `GreenValueBuyersCard`.

## AI Query Path (if any)

V2 path, gate-routed capability `green_valuation_ranking` (fixed rules + F189 rewrite). Switch off → the capability is
not listed and the question is answered as today. No green share → free sentence. Screen failure → existing
provider/tool failure outcome.

## UI (if any)

Web `/chat` and phone `/m`: the card in requirement 8. Telegram: the text answer of requirement 9 (no gateway change).

## Non-Functional Requirements

- No vendor call at question time; one screen read (cached 10 minutes, Feature 184).
- Payload ≤ 100 rows; computation O(n log n) over a few hundred shares.
- Cancellation passed through; no new outbound call, so no new timeout.

## Acceptance Criteria

- [x] AC-01 `ValuationDiscount`: اخابر 1405/09/14 values give 0.266 / 0.382 / 0.651, average 0.433, weakest 0.266
      (rounded); a non-green verdict throws; boundary price just below median gives a small positive discount.
- [x] AC-02 Each of the five orders sorts a fixed set as expected, ties by symbol (unit test).
- [x] AC-03 Count: «سه سهم سه‌سبز اول» → 3, «۵ سهم سه‌سبز» → 5, «۳۰ سهم سه‌سبز» → 20, none → 10; card keeps all rows
      (≤ 100) and `MoreRows` beyond.
- [x] AC-04 Routing: «سه سهم سه‌سبز اول رو بگو», «کدام سهم‌ها سه‌سبزند؟», «رتبه‌بندی سهام سه‌سبز بر اساس ضعیف‌ترین
      عقربه» route here with the right order; the existing examples of `valuation_gauges`, both F184 capabilities and
      `stock_screening` route as before; with the switch off the question is not taken.
- [x] AC-05 F189 round-trip: the target's example routes to `green_valuation_ranking`; with the switch off the target is
      not offered.
- [x] AC-06 Text answer matches requirement 9; neutral-word test of requirement 10 passes for card labels, text and
      follow-ups.
- [x] AC-07 Billing: card with rows settles 1 credit; empty state free.
- [x] AC-08 Frontend: card renders, sort selector re-orders without a request, symbol tap sends the gauges question,
      375 px has no sideways scroll, light and dark (Vitest).
- [x] AC-09 Catalog shows the question only with the switch on; guide content has the line.
- [ ] AC-10 Owner check on production before the switch is turned on: «سه سهم سه‌سبز اول رو بگو» lists three shares
      with their three discounts, and the order matches a manual check of one row.

> **Changed 2026-12-07 by [paged-paid-list](changes/paged-paid-list/user-story.md):** requirements 4, 7, 8, 9 and 12
> are superseded there. A page holds at most 5 rows (count ≤ 5 kept, larger cut to 5; «ردیف a تا b» picks a page),
> the card carries only that page (schema version 2) with a paid next button and order chips, and each page with a
> row costs 3 credits, held before the read.

## Implementation Notes (2026-12-07)

- **Named share (requirement 5).** The gate does not resolve shares before the green rules run, so a one-share question
  is kept out by requiring a list word («کدام», «فهرست», «رتبه», «اول», «سهم‌ها», «سهام سه‌سبز» …) or a count («سه سهم»,
  «۵ تا»). «اخابر سه‌سبز است؟» has neither and keeps its route (unit test).
- **Routing.** The Feature 184 matcher (`GreenValueBuyersMatcher`) also returns `green_valuation_ranking` when no buyer
  rule matches, so the ranking runs at the same point of the gate, before the gauge rules.
- **Log (requirement 14).** The answer reuses the Feature 184 log line (`IGreenValueBuyersObserver`) with
  `Kind = ranking` and `Period = <order>/<count>`; no new log type.
- **Guide (requirement 13).** The product guide's «ارزش‌گذاری» section lists its catalog topic's questions, so the new
  catalog question appears in the guide only while the switch is on; no hand-written guide line was added (it would
  show while the answer is off).
- **Picture.** The shared answer picture shows the first 10 rows in the order on screen (`سهام-سه‌سبز-<day>.png`).

## Assumptions

- The screen's green set (Feature 184) is correct; this feature does not re-judge green.
- Price-vs-median discounts are usually larger than ratio discounts, so the average leans on the equilibrium gauge;
  accepted at Gate A (OQ-413), the card's sort selector is the remedy.
