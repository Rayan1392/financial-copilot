# Tasks: holder-buyers-display

Status: Approved (owner decision card «هر دو اصلاح», 2026-12-06)

- [x] Domain `ShareholderName.IsUnnamedIndividual(key)` (folded «شخص حقیقی»).
- [x] `GreenValueBuyersCardBuilder.BuildForHolders`: group an unnamed individual by key + ISIN, name «شخص حقیقی (‹نماد›)».
- [x] `GreenValueBuyersTextComposer.About`: «کمتر از ۰٫۱» below 500,000,000 rial.
- [x] Frontend `buyAmountText` on every card amount; unit caption under the buyer chips.
- [x] Tests: `GreenValueBuyers184Tests.AnUnnamedIndividual_IsOneHolderRowPerShare_AndASmallValueIsNotZero`,
      `green-value-buyers-card.test.tsx` «buyAmountText».
- [x] Unit suite (4 baseline failures only), frontend build, typecheck 37 = baseline, touched files lint-clean.
- [x] `specs/bugs.md` BUG-112, CHANGELOG `### Fixed`.
