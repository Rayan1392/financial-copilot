# Change to Feature 116: «بیشترین رشد فروش در آبان» (named month + bare superlative)

Status: Gate A: Approved by Kamran on 2026-12-15 (card «تأیید، پایه پیش‌فرض: آبان پارسال») — Gate B: Approved by Kamran on 2026-12-15 (card «تأیید Gate B، پیاده کن»)
Layers / Area: backend · Scanner, AI routing
Feature folder (after Gate A): `specs/116-ai-sales-growth-symbol-scanner/changes/named-month-top-growth/`

## What happens today (develop 3926516 = v1.115.0)

Checked with the real `DeterministicCapabilityInterpreter` (V2) and `LlmScannerQueryParser` code:

| Question | Route today | Result |
|---|---|---|
| «بیشترین رشد فروش در آبان» | `product_revenue_mix` | Wrong answer (no list word, so the Feature 116 rule does not fire; same family as BUG-156) |
| «بیشترین رشد فروش آبان نسبت به ماه قبل» | `product_revenue_mix` | Wrong answer |
| «سهم‌هایی که بیشترین رشد فروش را در آبان داشتند» | `stock_screening` (F116) | List works, but «آبان» is ignored |
| «لیست سهم‌های با بیشترین رشد فروش در آبان» | `stock_screening` | Same |
| «کدام سهم‌ها در آبان بیشترین رشد فروش را داشتند» | `stock_screening` | Same |

Facts of the F116 list:
- Month: the newest month that ≥70% of companies have reported (`SalesGrowthCommonPeriodSelector`). The plan has `TargetCommonPeriod`, and the executor honours it, but no parser ever sets it. Today the newest month is Aban 1405, so the list is Aban by luck; from Dey on, the same question would silently answer Azar.
- Basis: «نسبت به ماه قبل» → previous month; «سال قبل/پارسال/ماه مشابه» → same month last year; «میانگین» → 12-month average; nothing named → same month last year (`SalesGrowthScannerOptions.DefaultComparisonBaseline`).
- Ranking: growth > 0, sorted by growth % descending, 20 per page (max 100). So «بیشترین» is already the default order.
- There is no separate /scanner page in the frontend; the scanner is the chat. The MCP «Market Filter Expression» (F204 screen_market) covers only daily price/volume fields, not Codal monthly sales.

## Proposed change (smallest)

1. Routing: a superlative over sales growth with no symbol («بیشترین/بالاترین/مهم‌ترین رشد فروش», «رشد فروش ... بیشترین») is a market list → `stock_screening` (F116), not the revenue mix. A symbol in the question keeps today's single-symbol route («بیشترین رشد فروش فولاد کدام ماه بود» stays per-symbol).
2. Named month: the F116 parser reads a Persian month name (فروردین…اسفند), optionally with a year («آبان ۱۴۰۵», «آبان امسال», «آبان پارسال»), into `TargetCommonPeriod`. With no year: the latest such month not after today (Tehran calendar).
3. Honest coverage: when the named month is set, the answer states how many companies reported it («۲۱۰ از ۲۸۰ شرکت»). If the month has not been reported yet (e.g. «آذر» today) or coverage is under the policy, say so and offer the newest complete month as a chip instead of quietly answering another month.
4. The answer header names the month and the basis («رشد فروش آبان ۱۴۰۵ نسبت به آبان ۱۴۰۴»), with a chip for the other basis («نسبت به ماه قبل»).

No migration, no config change, no new endpoint. Tests: routing cases above, month parsing (with/without year, Arabic/Persian digits, «پارسال»), executor with a named month and low coverage.

## Open question for the owner

OQ-550: with no basis named, compare with the same month last year or the previous month? **Answered by Kamran 2026-12-15: same month last year (default kept), with a chip for previous month.**

## Out of scope
- Product-level growth, YTD growth, sector filters (backlog).
