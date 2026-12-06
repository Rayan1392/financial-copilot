# BUG-114 — Fund-unit lines like «صندوق سرمایه گذاری اهرمی کاریزما -عادی» get no symbol

**Status:** Approved at Gate A by Kamran on 2026-12-06 (card «تأیید با پیشنهادها», OQ-396 a)
**Change folder (after Gate A):** `specs/179-fund-portfolio-answers/changes/fund-unit-names/`
**Layers / Area:** backend · FinancialData (fund portfolio matching); no schema change

## Report

Owner, 2026-12-06: «صندوق سرمایه گذاری اهرمی کاریزما -عادی» shows no symbol; its symbol is «اهرم».

## Findings (production read-only, 2026-12-06, and code)

- The fund «اهرم» itself is registered correctly (symbol «اهرم», instrument linked, 8 months on file).
- The name is a **holding line** of another fund's portfolio (a fund unit it owns). It is in the 1.58.2 needs-review list
  under «واحد صندوق», together with 35 other fund-unit names, e.g. «صندوق س.اهرمی کاریزما-واحد عادی» (3 lines),
  «صندوق س اهرمی نارنج - واحدهای عادی صندوق», «صندوق س.مختلط کاریزما-م», «صندوق س.سهام آوای معیار-س»,
  «صندوق س.بخشی صنایع سورنا3-ب», «صندوق س.پشتوانه طلای رز» (8 lines).
- Cause, in `FundSecurityResolver.ResolveFundUnit`:
  1. The unit-class rule removes only «واحد عادی/ممتاز»; a bare «-عادی» stays, so the compact name
     «صندوقسرمایهگذاریاهرمیکاریزما-عادی» equals no fund name.
  2. TSETMC-style abbreviations are not read: «س.» / «س» for «سرمایه گذاری», and the fund-type tail «-س» (سهامی),
     «-م» (مختلط), «-ب» (بخشی), «-د» (درآمد ثابت), «-سهام». «س.اهرمی» is even one word, because names are split on
     spaces and hyphens but not on «.».
  3. The last rule (a word equal to a fund-unit symbol) fails because the name says «اهرمی», not «اهرم».
  4. The catalog's own fund-unit names (TSETMC: «صندوق س سهامي كاريزما- اهرمي») are never compared with the line.

## Proposed fix

One rule, `FundUnitName.Core(name)` (pure, Domain), used for the line, for registered funds' names/official names/aliases
and for catalog fund-unit names:

1. Normalize; split on spaces, «-», «–», «_», «.», «(», «)».
2. Drop a unit-class tail: «عادی», «واحد/واحدهای عادی (صندوق)». A **«ممتاز»** (preferred, not traded) line is left
   unresolved — see OQ-396.
3. Drop framing words anywhere: «صندوق», «س», «سرمایه», «گذاری», «سرمایه‌گذاری», «مشترک», «سهامی», and a one-letter
   type tail «س/م/ب/د».
4. The core is the **set** of remaining words («اهرمی کاریزما» = «کاریزما اهرمی»).

Matching order in `ResolveFundUnit` (first hit wins, as today):
1. A registered fund whose name / official name / alias has the same core → its instrument (here «اهرم»).
2. Exactly one catalog fund unit (`IRT…`) whose name has the same core, numbered board variants dropped
   («اهرم2/3/4» never candidates, owner rule 2026-12-05) → that unit.
3. Today's rules (compact name, symbol word).
Two or more fits → «بیش از یک نامزد» for manual pick, as today.

The same resolver serves the live import preview and «تطبیق اقلام بی‌نماد», so after release the owner runs the backfill
dry run, checks the «واحد صندوق» matches, and applies. No data migration.

## Other funds affected

All 36 «واحد صندوق» names of the needs-review list share causes 1–4. The dry run after release gives the exact count fixed
and what is left (gold funds such as «پشتوانه طلای رز» should match by catalog name; others with no catalog row stay for
manual pick).

## Tests

Unit: «صندوق سرمایه گذاری اهرمی کاریزما -عادی», «صندوق س.اهرمی کاریزما-واحد عادی», «صندوق س اهرمی نارنج - واحدهای
عادی صندوق» → «اهرم» / «نارنج اهرم» by registered fund; «صندوق س.مختلط کاریزما-م» → catalog «مختلط»; board variants
ignored; «…-ممتاز» stays unresolved; two funds with one core → several candidates; no change for share lines.

## Open question

- **OQ-396 «ممتاز» units.** (a, recommended) Leave «واحد ممتاز» lines without a symbol (they are not the traded unit;
  the admin can mark them «نماد بورسی ندارد»). (b) Map them to the fund's traded unit too.
