# User Story: Comparison wording, clickable symbols, honest unavailable cells

## Feature Folder

`212-symbol-comparison-card/changes/comparison-wording`

## Layers / Area

Layers: backend | frontend
Area: AI | Conversations

## Priority

P1

## Complexity

S

## Depends On

212-symbol-comparison-card

## References

- `specs/212-symbol-comparison-card/user-story.md`, OQ-573 (revised), BUG-165
- Code: `SymbolComparison/SymbolComparisonIntentRules.cs`, `symbol-comparison-card.tsx`, `symbol-actions-menu.tsx`, `message-list.tsx`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user,
I want «مقایسه شپاکسا و شگل و ساینا» to give the comparison card, and each symbol name in the card to open that symbol's menu,
so that the natural wording works and I can go deeper on one symbol from the card.

## Business Context

On prod v2.1.0 (2026-12-16 17:55 UTC) «مقایسه شپاکسا و شگل و ساینا» and «مقایسه شپاکسا و شگل؟» were taken by the model to
`symbol_pair_within_industry`, whose route is retired, and got «این قابلیت به‌دلیل توقف منبع دادهٔ قبلی غیرفعال شده است».
OQ-573 had kept «مقایسه» wording off the card because the industry comparison was assumed to answer it. The owner chose
(card 2026-12-16 17:57 UTC) to send it to the comparison card at the same price.

## Scope

- The gate rule accepts one comparison wording around the list: leading «مقایسه / مقایسهٔ / مقایسه‌ی (بین)» or trailing
  «(را/رو) مقایسه کن(ید)»; «؟» was already ignored. Any other word still leaves the list rule.
- Web card: each symbol name is a button that opens the symbol menu (first item «کارت خلاصهٔ X», then the menu prompts);
  the prompts are asked in the same conversation.
- Web card: a cell whose read failed or ran out of time says «فعلاً در دسترس نیست», not «… ثبت نشده» (BUG-165).

## Out Of Scope

- «X با صنعتش مقایسه کن» (peer comparison) and the other retired relative-valuation wordings.
- Why the price read can exceed the 2 s section timeout in the evening (investigated separately, needs prod timings).

## Acceptance Criteria

- [x] «مقایسه بجهرم و بپیوند»، «… و بکهنوج»، «… ؟»، «مقایسهٔ بجهرم با بپیوند»، «مقایسه‌ی بین …»، «مقایسه نمادهای …»،
      «بجهرم و بپیوند را مقایسه کن»، «بجهرم با بپیوند مقایسه کن» route to `symbol_comparison` with zero model calls.
- [x] «مقایسه بجهرم»، «مقایسه بجهرم با صنعتش»، «بجهرم مقایسه بپیوند»، a doubled wording do not.
- [x] Clicking a symbol name opens its menu; «کارت خلاصهٔ X» and the prompts are asked in the same chat.
- [x] An unavailable price, P/E, monthly or quarterly cell says «فعلاً در دسترس نیست».
- [x] Browser check: 2 and 3 columns at 320–1000 px, no horizontal overflow.
