# BUG-143: hedge answer says «no put lowers the loss» when the only put offers are implausible

Status: Approved — Gates A + B, owner card «تأیید طرح و برنامه» 2026-12-10 20:31Z (OQ-468 as proposed)

## Feature Folder   `188-protective-put-planner`
## Layers / Area    backend · frontend · Options
## Depends On       188 (hedge), 168 change implausible-quotes (BUG-137)

## What happened (owner, prod v1.88.0, 2026-12-10 20:25Z)

«پوشش ریسک ۶٬۰۰۰٬۰۰۰ سهم اخابر با اختیار فروش» → route `semantic:option_hedge`, 0 credits, answer
«هیچ اختیار فروشی با قیمت امروز زیان را کم نمی‌کند». The same day «اختیار فروش اخابر» (168) shows the nearest expiry
with no fillable order, 16 rows without orders and the «قیمت عرضهٔ غیرعادی» note: the only put offers are above the
strike (the BUG-137 kind, e.g. strike 600, ask 100,000).

## Cause

`ProtectivePutHedgeUseCase.Row` turns every ask level of a tradable put with a current book into an optimizer item.
BUG-137 taught the 168 comparison to set aside an ask above the contract's maximum value
(`OptionComparisonPolicy.MaxPlausiblePrice` / `IsPlausible`), but the hedge path does not use that rule. Implausible
asks reach the optimizer, their net floor F − p(1+f) is negative, so no item can lower the loss and
`HedgeEmptiness.NoPutLowersLoss` is reported. The sentence reads as «hedging does not help», while the truth is
«there is no usable put offer right now».

## Proposed fix

1. **One rule:** the hedge row uses `OptionComparisonPolicy.IsPlausible` / `MaxPlausiblePrice` (put: strike). An
   implausible ask level is not a quote level; a put whose asks are all implausible gets row state `implausible_ask`
   (card and text label «قیمت عرضهٔ غیرعادی», same as 168) and no quote.
2. **New emptiness `only_implausible_asks`** (no usable quote left, at least one row `implausible_ask`):
   «اختیار فروش‌های {نماد} الان عرضهٔ قابل استفاده ندارند: تنها عرضه‌ها قیمتی بالاتر از قیمت اعمال دارند («قیمت عرضهٔ
   غیرعادی») و در محاسبه نیامدند. وقتی عرضهٔ معقولی ثبت شود، پاسخ تغییر می‌کند.» Precedence: after `no_put`, before
   `no_current_book`.
3. **Clearer `no_put_lowers_loss`** (the remaining case: plausible asks below the strike but above the net floor after
   fees): «قیمت عرضهٔ همهٔ اختیار فروش‌ها از قیمت اعمال پس از کارمزد بیشتر است؛ خرید هیچ‌کدام کف زیان را پایین نمی‌آورد.»
4. Frontend labels (`option-hedge.ts`) for the new emptiness and row state; text composer the same; 0 credits unchanged
   (empty answers are free, B.4.7).

Tests: use case with only implausible put asks → `only_implausible_asks`, rows labelled, no quote; mixed plausible and
implausible levels of one put → only plausible levels reach the optimizer; plausible-but-too-dear asks →
`no_put_lowers_loss` with the new sentence; card test for the label; existing hedge goldens unchanged.

## Open question

- OQ-468: wording of the two sentences above (proposed as written).

## Out of scope

Hedge solver service (it receives only plausible quotes; no contract change), 168 comparison, selection answer.
