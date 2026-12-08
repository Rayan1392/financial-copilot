# Change 188 «hedge-answer-clarity» — expiry reason, per-plan card, cash vs loss (BUG-130)

Status: **Approved 2026-12-08** (Gates A and B together, card «تأیید طرح و برنامه»; OQ-443/444 as proposed). Implemented: all plan steps; release v1.82.0.

## Feature Folder   `188-protective-put-planner/changes/hedge-answer-clarity`
## Layers / Area    backend (Domain assessment, payload v2 additive) · frontend (hedge card v2) · AI (text answer)
## Priority         P1
## Complexity       M
## Depends On       188 change investor-centric-hedge-answer (v1.71.0), hedge-guide (v1.80.0)
## References       src/backend/FinancialCopilot.Domain/Financial/Options/Hedging/HedgeAssessment.cs, HedgePresentation.cs,
                    src/frontend/src/components/app/option-hedge-insight.tsx, src/frontend/src/lib/chat/option-hedge-insight.ts,
                    src/backend/FinancialCopilot.Application/AI/Orchestration/OptionAnalytics/OptionHedgeTextComposer.cs

## Trigger (owner, 2026-12-08)

«پوشش ریسک ۱۰٬۰۰۰ سهم اهرم با اختیار فروش». Default expiry 30 Dey (43 days): cash 22,813,991 toman, max loss 6,202,991
toman. 25 Azar (8 days): cash 19,409,390 toman, max loss 799,390 toman. The investor must see: cash needed today, until
which date, and the maximum loss at expiry. Budget stays optional.

## Causes found in the code

| # | Symptom | Cause |
|---|---|---|
| 1 | No visible reason why 30 Dey is the default and 25 Azar is not | `HedgePresentation.DisplayExpiryOf` picks the nearest expiry with ≥ 14 days (`MinimumDisplayDays`) and an effective/limited verdict; the reason lives only in «جزئیات محاسبه». |
| 2a | «ارزان‌تر» keeps the 47% warning and the old reasons | `VerdictBanner` and the reasons read `expiry.verdict` / `expiry.shortfalls` (the main plan's), not the selected plan's. Each plan already carries its own verdict and shortfall codes. |
| 2b | Hedged loss 14.8M > unhedged 11.1M shows «کاهش زیان ۳۳٪» | `Reduction` is correctly −0.33, but `formatPercentShort` drops the sign (`Math.abs`). |
| 3 | 22.8M cash vs 6.2M loss look contradictory | The puts are in the money at today's price; at an unchanged price exercise returns ~16.6M. No breakdown is shown. «سهام تحت پوشش ۱۰۰٪» reads like «no loss». اهرم is a fund but the card says «سهم». |

No engine or optimizer change. No billing change.

## Design

D1 — Expiry reason (server-owned). `HedgePresentationResult` gains `DisplayReason`
(`nearest_effective_min_days`, `nearest_limited_min_days`, `nearest_effective`, `nearest_limited`) and the insight payload
gets `displayReason` + `minimumDisplayDays`. Under the verdict the card shows one line, e.g. «این سررسید نشان داده شده چون
نزدیک‌ترین سررسید با دست‌کم ۱۴ روز مانده است که پوشش آن مؤثر یا محدود است.» Every nearer expiry that has a plan is
shown beside it as «سررسید کوتاه‌تر: ۲۵ آذر (۸ روز) · پول لازم امروز … · حداکثر زیان در سررسید …» with a button to show
it. Only facts, side by side; no «بهتر/بدتر», no ranking (OQ-443).

D2 — The selected plan owns everything. Verdict, reasons (values from the plan's own coverage, floor, annual cost and
stress reduction against the policy), the four facts, warnings, the drop table and the payoff chart all come from the
selected plan of the selected expiry. A reason that no longer holds disappears; another plan's reason is never shown.
Works for saved answers too (the plan already has its codes and figures).

D3 — Loss increase is said. A negative reduction reads «۳۳٪ افزایش زیان» (cell and text); zero reads «بدون تغییر».

D4 — Cash vs loss.
- Facts, in this order: «پول لازم امروز» (premium + trade fee), «حداکثر زیان در سررسید» (worst case vs today's price,
  from the plan's worst-case outcome), «زیان اگر قیمت ثابت بماند» (with annual rate), «کف قیمت مؤثر», «واحدهای/سهام تحت
  پوشش» with the note «تعداد تحت پوشش، نه حذف زیان».
- «جزئیات محاسبه» gets a breakdown per plan computed by `HedgeAssessor` with the engine's own fees: premium, trade fee
  (= cash today), gross exercise value at today's price, exercise fee and tax, net received, = loss if unchanged. Stated:
  «نسبت به قیمت امروز و به شرط اعمال و تسویهٔ موفق». A test pins cash − net exercise = loss if unchanged.
- Fund underlyings (`UnderlyingClass = FundUnit`) say «واحد صندوق»/«واحد» in the card and text; the input «سهم اهرم»
  stays accepted.
- Money (table, tooltips, facts, breakdown) in toman; unit price and strike in rial (already so except the breakdown).

Payload: version 2 stays; new fields are optional (`displayReason`, `minimumDisplayDays`, plan `cashBreakdown`,
`maxLossAtExpiryRial` is read from existing `worstCase`). Saved answers without them render as today minus the new lines.

## Acceptance (owner's list)

- AC-1 Fixture from this answer's figures (اهرم, 10,000 units, 25 Azar 8 d and 30 Dey 43 d, main + cheaper plan): default
  30 Dey with its reason; 25 Azar beside it with cash and max loss; no ranking word.
- AC-2 «ارزان‌تر» changes verdict, reasons, facts, warning, table and chart together; table cells equal the payoff chart
  at the same prices; switching expiry resets the plan.
- AC-3 A drop where hedged loss > unhedged shows «… افزایش زیان».
- AC-4 Breakdown identity holds for every plan in the fixture; «واحد» for funds, «سهم» for shares.
- AC-5 Saved conversation reload renders the same card (stored payload round-trip, old v2 payload still renders).
- AC-6 A failed run then a retry charges 3 credits once (integration).
- AC-7 Fixture numbers are test data only; no constant from them in code. Banned words test still green.

## Plan (Gate B)

1. Domain: `HedgeAssessment` cash breakdown; `HedgePresentation` display reason; unit tests (identity, reason cases).
2. Application: insight payload fields; text composer (reason line, loss increase, «واحد»); tests.
3. Frontend: plan-owned banner/reasons, signed reduction, facts order, shorter-expiry line, breakdown in details, unit
   word; fixture + vitest for AC-1..5; browser check `test:option-hedge-answer-browser`.
4. Integration: retry without double charge (AC-6), saved message round-trip (AC-5).
5. bugs.md BUG-130, OQ-443..444, docs, CHANGELOG Fixed line; PR, merge, release v1.82.0 (standing ask), tag command.

## Open questions

| id | question | proposal | alternative |
|---|---|---|---|
| OQ-443 | How the shorter expiry appears | one fact line per nearer expiry with a plan (cash, max loss, verdict), button to open it | only a sentence naming it |
| OQ-444 | «حداکثر زیان در سررسید» baseline | vs today's price (also vs entry price when given, already in «با قیمت خرید …») | vs entry price only |
