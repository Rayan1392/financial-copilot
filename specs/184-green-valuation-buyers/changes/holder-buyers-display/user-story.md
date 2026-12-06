# User Story: Major holder buyers — unnamed individuals per share and small values

## Feature Folder

`184-green-valuation-buyers/changes/holder-buyers-display`

## Layers / Area

Layers: backend | frontend
Area: FinancialData

## Priority

P1

## Complexity

S

## Depends On

184-green-valuation-buyers (slice 2, v1.64.0)

## References

- `specs/184-green-valuation-buyers/user-story.md` (requirements 7–9)
- `docs/domain-glossary.md` terms used: Holder buyer, Holder key
- `specs/bugs.md` BUG-112

## Approval

Owner 2026-12-06, decision card «کدام اصلاح را برای کارت سهامداران عمدهٔ سه‌سبز انجام دهم؟» → «هر دو اصلاح» (both
fixes: small values and one «شخص حقیقی» row per share). The card stated the design, the plan (short spec, PR, release)
and covers Gates A and B for this small bug fix.

## Story

As a user reading the major-holder buyers card, I want each unnamed individual («شخص حقیقی») shown as a separate buyer per
share and a small buy shown as small, not zero, so that the card does not merge different people or read as «no buy».

## Requirements

1. In «به تفکیک سهامدار», a holder whose key is the folded «شخص حقیقی» is one row per share, named «شخص حقیقی (‹نماد›)».
   Named holders are still one row across shares. The «به تفکیک سهم» view does not change. The buyers tile counts rows.
2. A positive buy value below 0.05 billion toman (500,000,000 rial) reads «کمتر از ۰٫۱» on the card (tiles, rows, chips)
   and «کمتر از ۰٫۱ میلیارد تومان» in the text answer instead of «۰» / «حدود ۰».
3. The expanded buyer row names its unit under the chips («ارزش خرید به میلیارد تومان یا نوع تغییر»; funds: «خرید خالص
   به میلیارد تومان»).

## Out Of Scope

- Merging rows within one share's list (Feature 182 compares holders by key; several «شخص حقیقی» rows in one list stay
  as Feature 181 stores them).

## Acceptance Criteria

- [x] AC-01 Two shares each with a «شخص حقیقی» buy give two holder rows with the share in the name; a named holder in both
      shares stays one row (unit test).
- [x] AC-02 300,000,000 rial reads «کمتر از ۰٫۱» on the card and in the text; 1,000,000,000 reads «۰٫۱» (unit + frontend).
- [ ] AC-03 Owner check on production: «شخص حقیقی» rows carry their share and «بزاگرس» no longer shows «۰».
