# BUG-137 Implausible option quotes in the comparison — Design Proposal

**Status: Gate A approved by Kamran on 2026-12-09 (Option A)**

## Feature Folder   `168-option-comparison-answers/changes/implausible-quotes`
## Layers / Area    backend|frontend · FinancialData (options)
## Priority         P1
## Complexity       S
## Depends On       168, 171
## References       `OptionComparisonPolicy.cs`, `OptionScenarioUseCase.EntryPrice`, `ConditionalTrackerEvaluationProcessor.ResolveOptionDiscountAsync`, `option-comparison-card.tsx`, `lib/chat/option-comparison.ts`

## Report (owner, 2026-12-09, اخابر, data 1405/09/17 12:45)

Put view, expiry 1405/10/23 (36 days): `طمخا۱۰۴۳` strike 600, ask **100,000** (top volume 3), spot 1,673:
effective sale price **−99,503**, «۶۰۴۷٫۶٪ پایین‌تر», hedge cost **5983.3%**. It was the only fillable row of that expiry,
so it was presented as a normal result.

## Root cause

`OptionComparisonPolicy.Fill` accepts any positive order price. There is no plausibility rule, so a fat-finger /
placeholder order flows into every measure:
`PutEffectiveSalePrice(600, 100000) = 600·(1 − 0.0005 − 0.005) − 100000·1.001 = −99,503.3`; `paid/spot = 59.83`.

The same gap exists for calls (an ask at or above the share price) and for the covered-call bid side, and `Fill` is
shared by the scenario entry price (171) and, through the comparison, the call discount alert.

## Other items in the same paste (checked, not bugs)

| Item | Finding |
|---|---|
| `ضمخا۹۰۲۸` leverage 167.3, ask 10, theoretical 4 | Correct by definition: simple leverage = spot / premium = 1673 / 10. A 1-day, 27-rial out-of-the-money call is a lottery ticket; the number is real. |
| Negative time value (e.g. `ضمخا۹۰۲۳` −13) | Ask 460 is below intrinsic 473: buying via the call really is 0.7% cheaper than the share (stale last price / 1 day left). The «کمترین هزینهٔ مؤثر» pick on it is correct. |
| Implied vol «—» on most 1-day calls | The ask is outside Black–Scholes bounds (e.g. 460 < S − K·e^{−rT} ≈ 474; or 1190 needs an extreme vol for a 1-day deep ITM call). No volatility fits, so «—» is honest. |

## Proposed rule (model-free upper bound)

An order is **implausible** when it can never be worth its price:
- **put**: price ≥ strike (a put pays at most the strike; effective sale price ≤ 0);
- **call**: price ≥ underlying price (a call is never worth more than the share). Applies to ask (call view) and bid
  (covered-call view).

Lower-bound violations (below intrinsic) stay: they are real cheap paths for the buyer.

### Option A (recommended) — skip implausible levels in the fill
`Fill` takes the bound and skips implausible levels (also in `TopVolume`). Result:
- plausible levels cover the quantity → `Fillable` from those levels only;
- plausible levels exist but too few → `NotFillable` (available = plausible volume);
- only implausible levels → new state **`ImplausibleOrder`** («قیمت عرضهٔ غیرعادی»): row shown with the quoted
  best price and its volume, no measures, never highlighted, never used by the discount alert or scenario entry.

Nothing is dropped silently: the row stays, labelled, and the footnote says why.

### Option B — flag the row only
Keep `Fill` as is; when the fill price breaks the bound, mark the row `ImplausibleOrder`. Simpler, but a large
quantity whose second level is absurd flags the whole row instead of reporting the plausible volume.

## Affected areas (Option A)
- `OptionComparisonPolicy.Fill/TopVolume/BuildRow` + `OptionRowState.ImplausibleOrder`.
- `OptionScenarioUseCase.EntryPrice` passes the same bound (falls back to market basis).
- Discount alert: unchanged code; implausible rows already have no `EffectivePurchaseCost`.
- Web card + Telegram text: label «قیمت عرضهٔ غیرعادی», included in the «بدون سفارش‌ها» toggle group, one-line footnote.
- Payload version 3 → 4 (new enum value).

## Acceptance criteria (draft)
1. اخابر golden: `طمخا۱۰۴۳` ask 100,000 → `ImplausibleOrder`, no sale price / hedge cost / %, no highlight.
2. Put: level 1 plausible ×3, level 2 implausible ×7, quantity 5 → `NotFillable`, available 3.
3. Call ask ≥ spot and covered-call bid ≥ spot → `ImplausibleOrder`.
4. Price exactly at the bound counts as implausible; one rial below is plausible.
5. Scenario entry for a long put on an implausible-only book uses the market basis, not the ask fill.
6. Existing 168/171 tests green; no failure outside `specs/test-baseline.md`.

## Out of scope
- F188 hedge optimizer (an implausible put never lowers the max loss, so it is never chosen); its contract table can
  get the same label later (backlog row).
- Any change to leverage, time value or IV display.
