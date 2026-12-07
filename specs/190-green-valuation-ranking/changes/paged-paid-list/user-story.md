# User story: paged, paid list of all-green shares

## Feature Folder   `190-green-valuation-ranking/changes/paged-paid-list`
## Layers / Area    backend, frontend · AI, Billing
## Priority         P1
## Complexity       M
## Depends On       190-green-valuation-ranking (merged, v1.68.0, switch off)
## References       specs/190-green-valuation-ranking/user-story.md, design-proposal.md (this folder),
                    specs/open-questions.md OQ-193, OQ-413–OQ-417, OQ-422–OQ-425, change «valuation-gauge-per-card-credits» (OQ-140)

## Story

As a user who asks «کدام سهم‌ها سه‌سبزند؟», I see five all-green shares for 3 credits, and I can pay 3 more credits
for each next five, so the full list is not given away in one cheap answer.

## Scope

1. **Page size 5.** `GreenRankingRequest(Order, Offset, Size)`; `PageSize = 5`. Without a count or range: rows 1–5.
2. **Count in the question (OQ-422).** «سه سهم سه‌سبز اول» → rows 1–3; a count above 5 → rows 1–5 (with «بیشتر»).
3. **Range in the question.** «ردیف ۶ تا ۱۰» / «۶ تا ۱۰» next to the green phrase (Persian, Arabic or Latin digits) →
   offset 5, size ≤ 5 (a wider range is cut to 5 from its start). A range counts as a list signal for routing.
   «سه‌تا سبز» is still never a count.
4. **Server pages.** The use case orders all green shares as today and returns only the page's rows, with their global
   ranks, `Total`, `Offset` and `HasNext`. The card no longer carries the other rows (schema version 2).
5. **Price (OQ-425).** 3 credits (`CreditsPerPage`, one constant) for any page with at least one row. No green share, or
   an offset past the end, is free («ردیف‌های ۲۱ تا ۲۵ وجود ندارد؛ امروز ۲۰ سهم سه‌سبز است.»).
6. **Hold before the read.** Like OQ-140, the turn holds 3 credits before reading the screen, so a short balance gets
   the existing insufficient-credit outcome and no rows.
7. **Card.** The page's rows; the line «ردیف ۶ تا ۱۰ از ۲۳»; the button «۵ سهم بعدی (۳ اعتبار)» (OQ-424) while
   `HasNext`, which asks «سهام سه‌سبز، ردیف ۶ تا ۱۰» (plus the order words when not the default).
8. **Order chips (OQ-423).** The sort selector becomes chips that ask a new question for page 1 in that order
   (3 credits; the chip shows the price). The current order is marked and not clickable.
9. **Text / Telegram.** The page's rows, then «برای ۵ سهم بعدی بنویسید: سهام سه‌سبز، ردیف ۶ تا ۱۰ (۳ اعتبار)».
10. **Picture.** The page's rows, without buttons or chips.
11. **Rewrite (Feature 189).** The rewrite hints keep a range as it is (never into a count).
12. **Guide/help text.** Any place that states this answer's price follows `CreditsPerPage`.
13. Neutral wording (OQ-193) unchanged; follow-ups to Feature 184 unchanged.

## Out of scope

Turning the switch on (owner, Feature 190 AC-10); stored snapshots for consistent paging; a «show all» purchase.

## Acceptance criteria

- [x] AC-01 «کدام سهم‌ها سه‌سبزند؟» with 23 green shares → rows 1–5, «ردیف ۱ تا ۵ از ۲۳», next button; 3 credits.
- [x] AC-02 «سه سهم سه‌سبز اول» → rows 1–3; 3 credits. «ده سهم سه‌سبز» → rows 1–5 with next button.
- [x] AC-03 «سهام سه‌سبز، ردیف ۶ تا ۱۰» → rows ranked 6–10; 3 credits; the last page (21–23) has no next button and costs 3.
- [x] AC-04 Offset past the end, or no green share → no charge, the sentence above.
- [x] AC-05 Balance under 3 → insufficient-credit outcome, no rows, no charge.
- [x] AC-06 The card payload holds only the page's rows (≤ 5).
- [x] AC-07 Order chip asks page 1 in that order; next button keeps the order in its question.
- [x] AC-08 Telegram/text answer ends with the next-page sentence while more rows exist.
- [x] AC-09 No forbidden wording (OQ-193); existing Feature 190/184/189 tests updated and green.
- [ ] AC-10 Owner's production check after the switch is on.

## Assumptions

- Gauges may refresh between pages (10-minute screen cache); a share can move between pages. The card shows the
  valuation time. Accepted at Gate A.
