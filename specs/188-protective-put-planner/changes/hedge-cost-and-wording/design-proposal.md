# Change 188 «hedge-cost-and-wording» — protection vs cost, fair price, lost upside, clearer terms

Status: **Gate A approved 2026-12-14 by Kamran** (card «تأیید طرح (OQها طبق پیشنهاد)», OQ-537 to OQ-540 as proposed). Gate B approved 2026-12-14 21:29Z (project chat «گیت A و B مورد تایید است»).

## Feature Folder   `188-protective-put-planner/changes/hedge-cost-and-wording`
## Layers / Area    backend (Domain assessment, payload v2 additive) · frontend (hedge card, hedge guide) · AI (text answer) · Options
## Priority         P2
## Complexity       M
## Depends On       188 changes investor-centric-hedge-answer (v1.71.0), hedge-answer-clarity (v1.82.0), hedge-targets (v1.83.0)
## References       src/backend/FinancialCopilot.Domain/Financial/Options/Hedging/HedgeAssessment.cs, HedgePresentation.cs,
                    src/backend/FinancialCopilot.Domain/Financial/Options/Pricing/BlackScholesMerton.cs,
                    src/backend/FinancialCopilot.Application/FinancialData/Options/Hedging/ProtectivePutHedgeUseCase.cs,
                    src/backend/FinancialCopilot.Application/AI/Orchestration/OptionAnalytics/OptionHedgeTextComposer.cs,
                    src/frontend/src/lib/chat/option-hedge-insight.ts, src/frontend/src/lib/chat/option-hedge.ts,
                    src/frontend/src/lib/hedge-guide/content.ts, specs/open-questions.md (OQ-402, OQ-428–431, OQ-443)

## Trigger (owner, 2026-12-11 / 2026-12-14)

An outside expert review (ChatGPT) of the answer to «پوشش ریسک ۱۷٬۱۰۰ سهم اهرم با اختیار فروش» and Claude's opinion on
it. The owner asked for a Gate A proposal for the five items Claude found worth pursuing. The numbers of that answer were
re-checked and are right; the engine, the optimizer and the no-over-hedge rule (OQ-402) are not touched.

The case (30 Dey, 42 days): value 199,042,290 toman; 17 contracts cover 17,000 of 17,100 units; cash today 22,034,472;
max loss at expiry 17,178,762 (8.63%); loss if unchanged ≈ 16.01M (8.05%), annualised 70%; breakeven drop 8.09%; loss
removed in a 30% drop 73%, in a 50% drop 83%. Verdict «محدود», only because of G3 (annual cost > 30%).

## Findings

| # | Finding | Where |
|---|---|---|
| F1 | One verdict mixes protection (G1 coverage, G2 floor, G4 effect) with price (G3). A strong but costly hedge reads «محدود», as if it protected weakly. | `HedgeAssessor.Assess` |
| F2 | G3 is a fixed 30%/year. For a high-volatility underlying (اهرم, a leveraged fund) a fairly priced at-the-money put costs more than that (≈ 0.4·σ·√T: σ≈60%, 42 days → ≈8%), so every expiry is «محدود» even when the market price is fair. The answer cannot tell «expensive because the market overprices it» from «expensive because the asset is volatile». | `HedgeEffectivenessPolicy.MaximumAnnualCost` |
| F3 | The puts here are ≈3% in the money: the effective floor is at or above today's price. The hedged loss is then the same ≈8% for every drop, and the position gains only above the floor. Price is in effect locked for 42 days; the answer never says the upside is given up. | no field |
| F4 | «پوشش از ریزش بیش از ۸٫۱٪ به بعد سود می‌دهد» reads as «the position makes money». It means «the puts pay back their cost», so the hedged loss is smaller than the unhedged one. | `OptionHedgeWording.Breakeven`, `option-hedge-insight.ts` |
| F5 | «هزینهٔ سالانه ۷۰٪» reads as money paid in a year. It is the loss if unchanged × 365 ÷ days: the cost of rolling the same hedge at the same price. | composer, card, guide |
| F6 | «قابل اجرا» on a contract row means «tradable, current book, plausible ask», not «can fill the whole hedge». A row with one contract on offer shows the same word as one with 34. | `option-hedge.ts` |
| F7 | The 14-day minimum for the default expiry (`MinimumDisplayDays`) is a fixed rule with no recorded reason. | `HedgePresentation`, specs |

## Design

**D1 — Protection and cost as two lines (F1, OQ-537).** The verdict keeps its three words but is computed from G1, G2
and G4 only («قدرت پوشش: مؤثر / محدود / مؤثر نیست»). G3 becomes a separate line «هزینهٔ پوشش: معقول / بالا» against the
same configurable threshold, with its figure. The main-plan and default-expiry rules (D3/D4 of
investor-centric-hedge-answer, OQ-429/430) keep working on the new verdict; cost still orders ties (lower loss if
unchanged first). Effect in the case: «قدرت پوشش: مؤثر · هزینهٔ پوشش: بالا (معادل سالانه ۷۰٪، آستانه ۳۰٪)».

**D2 — Fair price at today's volatility (F2, OQ-538).** For the plan's own legs, a reference price per put from
Black–Scholes–Merton with the underlying's 90-day historical volatility and the configured risk-free rate (the inputs
the 171 scenario already uses). Shown as one line under the cost: «قیمت این اختیارها حدود X٪ بالاتر/پایین‌تر از ارزش
نظری با نوسان ۹۰روزه (Y٪) است». Reference only: never an executable price, never an optimizer input (Gate A rule
«BSM never executable» stays). Omitted when HV90 or the rate is missing. The cost threshold itself stays fixed.

**D3 — Lost upside (F3).** Two new assessment figures: the upward breakeven of the whole position (price at expiry
where shares + puts break even against today) and a flag when the effective floor is ≥ 97% of today's price (OQ-539).
When flagged, the answer adds: «کف این ترکیب نزدیک یا بالای قیمت امروز است: تا سررسید زیان شما در هر ریزشی حدود Z
می‌ماند و سود فقط بالای قیمت W (+V٪) شروع می‌شود؛ عملاً قیمت را تا {date} قفل کرده‌اید.» Without the flag, only the
upward breakeven line is shown in «جزئیات محاسبه».

**D4 — Wording (F4–F6).**
- Breakeven: «اگر قیمت تا سررسید بیش از ۸٫۱٪ پایین بیاید، زیان شما با پوشش کمتر از حالت بدون پوشش است.»
- Annual cost: label «معادل سالانه»; first use in the text answer and the guide adds «اگر همین پوشش با همین قیمت
  تمدید شود». Variable and code names unchanged.
- Row status «قابل اجرا» → «قابل خرید», and a row's offered contracts read «قابل خرید (۱ قرارداد)». No full/partial
  three-level label (judged not worth the extra UI).
- Guide page sections for verdict, cost and breakeven updated to the same words.

**D5 — Record the 14-day rule (F7).** No behaviour change. A short rationale in this change and in the 188 design:
a protection of a few days covers almost none of an investor's horizon; it leaves no time to act before exercise and
settlement; and its annualised cost is not comparable with longer ones. Nearer expiries keep their fact line (OQ-443).

## Payload and compatibility

Insight payload v2, additive only: `protectionVerdict`, `costLevel`, `fairPremiumRatio?`, `historicalVolatility?`,
`upsideBreakevenRial?`, `upsideBreakevenRise?`, `priceLocked`. The old `verdict`/`shortfalls` stay and keep their meaning
for old clients during one release, then `verdict` follows D1. Text/Telegram answer stays within 14 lines (AC-9 of the
investor-centric change): the D2/D3 lines replace the breakeven line when space is short.

## Out of scope

Optimizer objective, over-hedging (OQ-402 stays), expiry ranking (OQ-443 stays), volatility-scaled threshold (D2 shows
the comparison instead), billing.

## Acceptance (draft, finalised at Gate B)

- AC-1 The اهرم case reads «قدرت پوشش: مؤثر» and «هزینهٔ پوشش: بالا (معادل سالانه ۷۰٪)».
- AC-2 With HV90 and rate present, the fair-price line appears with the ratio; without them it does not.
- AC-3 With floor ≥ 97% of today, the locked-price sentence appears with the hedged loss and the upward breakeven; with
  an out-of-the-money hedge it does not.
- AC-4 No answer text contains «سود می‌دهد» for the breakeven, «هزینهٔ سالانه» without «معادل», or «قابل اجرا» on rows.
- AC-5 Engine goldens G1–G11 and property tests unchanged; numbers of every existing answer unchanged except labels.

## Open questions

| OQ | Question | Proposal | Alternative |
|---|---|---|---|
| OQ-537 | Split the verdict into protection and cost? | Yes, D1: verdict from G1/G2/G4; cost as its own line | Keep one verdict, add the fair-price line only |
| OQ-538 | How to treat volatility in the cost judgement? | Show the fair-price ratio (D2); threshold stays fixed | Scale the threshold by HV90 (e.g. max(30%, 1.25 × fair annual cost)) |
| OQ-539 | When is the price «locked»? | Effective floor ≥ 97% of today's price | Floor ≥ 100% of today's price only |
| OQ-540 | Rename row status «قابل اجرا»? | «قابل خرید (N قرارداد)» | Keep the word, add the count only |
