# User Story: Sales-growth list for a named month, and «بیشترین رشد فروش» without a list word

## Feature Folder

`116-ai-sales-growth-symbol-scanner/changes/named-month-top-growth`

## Layers / Area

Layers: backend
Area: Scanner, AI

## Priority

P1

## Complexity

S

## Depends On

None (Feature 116 is live; BUG-156 routing fix is in v1.115.0)

## References

- `specs/116-ai-sales-growth-symbol-scanner/changes/named-month-top-growth/design-proposal.md` (approved at Gate A)
- `specs/116-ai-sales-growth-symbol-scanner/user-story.md` (baselines, default sort, common evaluation period)
- Code: `SalesGrowthSymbolScannerIntentRules`, `DeterministicCapabilityInterpreter` (V2, `feature-116-sales-growth-list`), `LlmScannerQueryParser.TryBuildFeature116SalesGrowthPlan`, `SalesGrowthScannerPlan.TargetCommonPeriod`, `EfCoreScannerExecutionService` (sales-growth branch), `ExplainableAnswerServices.BuildSalesGrowthExplanation`, `IntentValueParsers.JalaliMonths`
- `specs/bugs.md` BUG-157, `specs/open-questions.md` OQ-550

## Story

As a market user I want to ask «بیشترین رشد فروش در آبان» and get the shares ranked by sales growth for Aban, so that I see the best monthly reports of the month I named, not of whatever month is newest.

## Context

Today the bare question goes to the product revenue mix (wrong answer, BUG-157). With a list word it reaches the Feature 116 list, but the month name is ignored: the list always uses the newest month that 70% of companies reported. `TargetCommonPeriod` exists in the plan and the executor honours it, but no parser sets it.

## Scope

- Routing: a superlative over sales growth («بیشترین/بالاترین رشد فروش», «رشد فروش ... بیشتر از همه», «top sales growth») with no company left in the text → `stock_screening` (Feature 116).
- Named month: the Feature 116 parser reads a Jalali month name, with an optional year (digits Persian or Latin, «امسال», «پارسال»), into `TargetCommonPeriod`. No year → the latest such month not after today's Tehran date.
- Ambiguous month words («مهر», «تیر», «دی») count as a month only after «در», «ماه», «برج» or before a year; the others count anywhere.
- Honest coverage: for a named month the coverage of that month is reported. If no company reported it, or coverage is under `MinimumCommonPeriodCoveragePercent`, the answer says so («گزارش ماهانهٔ آذر ۱۴۰۵ هنوز کامل نیامده؛ X از Y شرکت») and still lists those that reported only when coverage is above zero, marked partial; a chip offers the newest complete month.
- Answer text names the month and the basis in words: «رشد فروش آبان ۱۴۰۵ نسبت به آبان ۱۴۰۴» / «… نسبت به مهر ۱۴۰۵».
- Basis default stays same month last year (OQ-550); when the basis was not named the answer offers a chip «نسبت به ماه قبل».

## Out Of Scope

- Product-level growth, YTD growth, industry filter, a month range («از مهر تا آبان»).
- Frontend changes beyond the existing chip/suggestion contract.
- The MCP filter language (F204), which has no monthly sales fields.

## Acceptance Criteria

1. «بیشترین رشد فروش در آبان», «بیشترین رشد فروش آبان نسبت به ماه قبل», «بالاترین رشد فروش آبان ۱۴۰۵» route to `stock_screening` (V2 interpreter); «بیشترین رشد فروش فولاد» and «رشد فروش کچاد چقدر است؟» keep their current routes; «ترکیب فروش محصولات فولاد» stays the revenue mix.
2. «سهم‌هایی که در آبان بیشترین رشد فروش را داشتند» on 2026-12-15 builds a plan with `TargetCommonPeriod` = 1405/08 and baseline same month last year, sorted by growth % descending; with «نسبت به ماه قبل» the baseline is the previous month.
3. Year handling: «آبان» asked on 1405/09/24 → 1405/08; «دی» asked on 1405/09/24 → 1404/10; «آبان پارسال» → 1404/08; «آبان ۱۴۰۴» / «آبان 1404» → 1404/08. «مهر» in «سهم‌هایی که فروش مهر و موم…» is not read as a month unless cued.
4. Named month with coverage under the policy (or zero) → the answer says the month is not fully reported, with the counts, and offers the newest complete month as a chip; no silent switch to another month.
5. With no month named, behaviour is unchanged (newest common period).
6. The explanation names the target month and the baseline month in Persian words.
7. No change to non-sales-growth scanner plans; BUG-156 and existing Feature 116 tests stay green.

## Assumptions

- Monthly activity snapshots carry Jalali `CalendarYear/CalendarMonth` (or report year/month), as the executor already assumes.
- Today's Jalali date is taken from the injected `TimeProvider` in Tehran time.
