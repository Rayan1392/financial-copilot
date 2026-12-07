# Design Proposal: Ranking Of All-Green Shares («سه سهم سه‌سبز اول رو بگو»)

Status: Gate A: Approved by Kamran on 2026-12-07 (decision card «تأیید با پیشنهادها»: Q1–Q5 = OQ-401–OQ-405 as proposed)

## Feature Folder

`190-green-valuation-ranking`

## Layers / Area

Layers: backend · frontend · telegram-gateway (text answer only)
Area: AI · FinancialData · Conversations

## Priority / Complexity

P1 · M

## Depends On

- 184-green-valuation-buyers (the all-green definition `ValuationVerdict`, the screen `IGreenValuationScreen`)
- 148-cyclicalwaves-v2-independent-financial-data-provider (stored P/E, P/S gauges and equilibrium range)
- 189-free-form-question-routing (rewrite targets, so paraphrases reach a gate-routed answer)
- 183-askable-question-catalog and 186-sapio-product-guide (where the new question is listed)

## References

`specs/184-green-valuation-buyers/design-proposal.md`, `specs/189-free-form-question-routing/user-story.md`,
`specs/open-questions.md` (OQ-193 neutrality, OQ-377 screener question in backlog), `specs/backlog.md` item 14,
`src/backend/FinancialCopilot.Application/FinancialData/GreenValueBuyers/GreenValuationScreen.cs`,
`src/backend/FinancialCopilot.Domain/Financial/Valuation/ValuationVerdict.cs`,
`src/backend/FinancialCopilot.Application/AI/Orchestration/GreenValueBuyers/GreenValueBuyersIntentRules.cs`.

## Goal

On 2026-12-07 the owner asked «سه سهم سه‌سبز اول رو بگو». Sapio answered Unsupported and pointed to the funds
question. The owner wants Sapio to list today's all-green shares in an order, and to answer «the first N» of that order.

Questions to answer:

- «سه سهم سه‌سبز اول رو بگو» / «۵ سهم سه‌سبز اول»
- «کدام سهم‌ها سه‌سبزند؟» / «فهرست سهام سه‌سبز» (the plain screener question, backlog item 14, OQ-377)
- «رتبه‌بندی سهام سه‌سبز» / «ارزان‌ترین سهم‌های سه‌سبز»
- Paraphrases through Feature 189: «کدام سهام الان زیر ارزش هستند؟», «سهام ارزان بازار کدام‌اند؟»

## Discovery

- **The data is ready.** `IGreenValuationScreen.ReadAsync` (Feature 184) already returns every all-green share today with
  P/E today and mean, P/S today and mean, price and equilibrium median, and the coverage counts. One database read plus
  one bulk price read; no vendor call at question time. Gauges are synced at 02:30 and 15:30 UTC.
- **«Green» has one owner.** `ValuationVerdict` (Domain) decides green per gauge. The ranking must not decide green again;
  it only orders the shares the screen returns.
- **What is not stored.** No gauge history (only the latest state), so the ranking is «today» only. The source reader
  reads status, today and mean of each ratio and the median of the range; the gauge tables also hold Min and Max, which
  are not read today (needed only for alternative (c) below).
- **Routing.** F184's fixed rules need a buyer word, so «سه‌سبز» without a buyer word matches nothing today. F189 lists
  gate-routed answers with meaning words in the rewrite prompt; screener turns («کدام سهام …») also get one rewrite
  (OQ-400), kept only when a fixed rule takes it.
- **Neutrality (OQ-193, F168).** Answers screen and compare; they never say «بهترین», «پیشنهاد خرید» or give buy/sell
  signals. The gauge cards already carry «این فهرست توصیهٔ خرید یا فروش نیست».
- **Example (1405/09/14, اخابر):** P/E 10.44 vs mean 14.22 → 26.6% below; P/S 3.76 vs 6.08 → 38.2% below; price 1,647
  vs median 4,713 → 65.1% below. Average 43.3%; weakest gauge 26.6%.

## Proposed Design

### 1. Domain: the depth of each green gauge

Value object `ValuationDiscount` (Domain, `FinancialCopilot.Domain.Financial.Valuation`), built from the same inputs as
`ValuationVerdict`:

- `PeDiscount = (PeMean − Pe) / PeMean`, `PsDiscount = (PsMean − Ps) / PsMean`,
  `EquilibriumDiscount = (Median − Price) / Median` — each a fraction in (0, 1) for a green gauge.
- `Average` = mean of the three; `Weakest` = the smallest of the three.
- Created only for an all-green verdict (a guard; anything else is a programming error).
- Rounded only for display; ties ordered by symbol so the order is stable.

One owner for «how far below its mean»: the card, the text answer and any later feature use this object.

### 2. Application: the ranking use case

`GetGreenValuationRankingUseCase.ExecuteAsync(GreenRankingRequest(Order, Count), ct)`:

1. Read the screen (cached as in F184).
2. Build a `ValuationDiscount` per share; order by the requested order (default from Q1), then by symbol.
3. Return the card (all green shares, at most 100 rows; more → «و n سهم دیگر») and the first `Count` for the text.

Orders (`GreenRankingOrder`): `Average` (default, Q1), `Weakest`, `Pe`, `Ps`, `Equilibrium`.

`Count`: the number the question names («سه», «۳», «پنج», «ده»), 1–20; none named → 10 (Q3).

### 3. Chat routing

- New gate-routed capability `green_valuation_ranking`, switch `GreenValuationRanking:Enabled` (off by default until the
  owner's production check, as in F184).
- Fixed rules (`GreenValuationRankingIntentRules`), run with the F184 rules: a green phrase (the F184 `IsGreenPhrase`,
  shared, not copied) **and no** buyer, fund or holder word. Order words choose the order: «ضعیف‌ترین عقربه» → Weakest;
  «P/E» / «پی‌ای» alone → Pe; «P/S» → Ps; «تعادلی» → Equilibrium. A named share («اخابر سه‌سبز است؟») goes to the
  valuation gauges answer as today, not here.
- F189: the capability is a rewrite target with meaning words (Q5): «سهام ارزان / زیر ارزش / ارزنده بازار (بدون
  خریدار)» · «کدام سهم‌ها سه‌سبزند» · «رتبه‌بندی سه‌سبزها». Example: «کدام سهم‌ها سه‌سبزند؟». The F189 round-trip test
  covers it automatically.
- Follow-ups: the two F184 questions («کدام صندوق‌ها سهام سه‌سبز خریدند؟», «کدام سهامداران عمده …») when their switches
  are on (Q2).

### 4. Card and text

`GreenValuationRankingCard` (schema version 1), React component `green-valuation-ranking-card.tsx`:

- Title: «سهام سه‌سبز امروز» and a sort line «مرتب‌شده بر اساس: میانگین فاصله از میانگین تاریخی» (never «برترین»).
- Sort selector on the card: میانگین فاصله · ضعیف‌ترین عقربه · P/E · P/S · قیمت تعادلی. Sorting is client side on the
  payload (all rows carry all three discounts), so changing the order costs no credit and no request.
- Row: ردیف، نماد، P/E (امروز / میانگین / ٪ زیر)، P/S (same)، قیمت / میانهٔ تعادلی / ٪ زیر، میانگین فاصله. Tap a symbol →
  the existing valuation gauges question for that share.
- Tiles: green shares today, shares covered, «ارزش‌گذاری: امروز، {time}», the coverage line («n سهم به‌دلیل نداشتن یکی
  از سه عقربه بررسی نشد»), and «این فهرست توصیهٔ خرید یا فروش نیست».
- Mobile 375 px (table → stacked rows), light and dark.
- Text answer (Telegram, history, copy): the first `Count` shares in order with their three «٪ زیر میانگین» and the
  average, the sort line, the date line and the neutrality line.

### 5. Billing, telemetry

- 1 credit when the card has at least one row; free when no share is green (same as F184).
- One log line per answer: order, count, green shares, rows returned, duration, correlation id.

### 6. Catalog and guide

- Feature 183 catalog: «کدام سهم‌ها سه‌سبزند؟» in the valuation topic, shown only when the switch is on.
- Feature 186 guide content: one line for the new question.

## Alternatives Considered

- **(b) Weakest gauge as the default.** Stops a share that is cheap on one gauge only from rising; harder to explain in
  one line. Offered as a sort on the card.
- **(c) Distance relative to the band** (`(Mean − Today) / (Mean − Min)`: how far toward the historical low). Corrects for
  shares whose ratios swing widely, but «۱٫۴» is hard to read and needs Min from the gauge tables. Not proposed now.
- **Mixing in fund and major-holder buying** (coordinator's option 3). Mixes two meanings into one score and depends on
  report months that are older than today's gauges. Proposed instead: follow-up questions to F184, and a «bought by
  funds» column as a backlog idea (Q2).
- **Extending the stock screener (`stock_screening`) with gauge filters.** Bigger change (parser, plan, cache); the green
  screen already exists. Not now.

## Risks

- **Equilibrium dominates the average.** Price-vs-median gaps are often 50–70% while ratio gaps are 20–40%, so the
  average leans on the equilibrium gauge. The card shows each gauge's discount and lets the user re-sort.
- **One-off profits** make P/E look very cheap. The card shows P/E today and mean, so the user can see it; no filter (Q4).
- **Illiquid shares** can rank high. F184 already drops shares whose price is older than 7 days; no extra liquidity
  filter is proposed (Q4).
- **Reading as advice.** Wording never says «بهترین» or «پیشنهاد»; neutrality line on card and text; banned-word tests
  on the composer as in F184.
- **Paraphrase capture (Q5).** «سهام ارزان کدام‌اند؟» would move from the screener to this answer. The F178 notice «پرسش
  را این‌طور فهمیدم» shows the reading.

## Open Questions (for Gate A)

- **Q1 (OQ-401)** Default order: proposal (a) average of the three discounts. Alternatives: (b) weakest gauge, (c) band-
  relative distance.
- **Q2 (OQ-402)** Fund/major-holder buying: proposal not in the score; follow-up questions to F184, «bought by funds»
  column to backlog. Alternative: a combined score now.
- **Q3 (OQ-403)** Count: proposal the number in the question (1–20), else 10 in text; the card lists all green shares
  (≤100). Alternative: card shows only the first N.
- **Q4 (OQ-404)** Extra filters (liquidity, P/E outliers): proposal none beyond F184's 7-day price rule; backlog.
  Alternative: minimum trading value of the last 20 days.
- **Q5 (OQ-405)** Generic «سهام ارزان / زیر ارزش» paraphrases (no buyer, no share) go to this answer through F189:
  proposal yes. Alternative: only questions that say «سه‌سبز» or «عقربه».
