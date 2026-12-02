# Feature 178 — how close trading symbols are to each other (task 0.4)

Date: 2026-12-02. Source: the local development database (`Companies`, provider `NoavaranCurrentApi`), exported by
`symbol-catalog-export.sql` into `tests/FinancialCopilot.UnitTests/Fixtures/Feature178/symbol-catalog.tsv`.

## The catalog

| Measure | Value |
|---|---|
| Rows | 4,807 |
| Distinct symbols | 4,805 |
| Eligible companies (no precedency right; bourse, farabourse or base market) | 878 |
| Eligible symbols of four letters or more | 836 |
| Eligible symbols of three letters or fewer | 42 (never corrected automatically) |
| Pairs of eligible symbols one edit apart | 486 |
| Of those, one confusable-letter edit apart | 32 |

The other 3,900 rows are precedency rights («…ح»), numbered issues («…2»), funds, deposits and bonds.

## What the measurement changed

The plan's requirement 10 said: accept only when "no other catalog key is as close or within one further edit",
that is, no other symbol within two edits. Measured, almost every symbol has another one two edits away:

| Margin | One-slip typos simulated | Accepted | Accepted to another symbol |
|---|---|---|---|
| No other symbol within **two** edits (plan wording) | 4,620 | 907 (20%) | 0 |
| No other symbol within **one** edit (implemented) | 4,620 | 3,833 (83%) | 0 |

Simulation: for 250 random eligible symbols of four letters or more, every single confusable-letter substitution
and every swap of two neighbouring letters that is not itself a symbol.

With the two-edit margin the owner's own example fails: «ثبهسار» is one confusable letter from «ثبهساز», and
«غبهار» is two edits away, so it would be asked, not corrected. AC-04 requires it to be corrected. The
implemented rule therefore uses the one-edit margin:

- typed word of at least four letters, not a common or request word;
- same length as the symbol and exactly one confusable-letter substitution or one swap of neighbours;
- exactly one such symbol in the best provider tier;
- no other symbol of any tier one edit away.

Examples on the real catalog:

| Typed | Result | Why |
|---|---|---|
| ثبهسار | ثبهساز | one slip, nothing else one edit away |
| فغدبر | فغدیر | same |
| خودور | خودرو | swap of two neighbours |
| فولاذ | asked | «فولاد», «فولاژ» and «فولای» are all one edit away |
| کگهز | asked | «کگهر» and «کگاز» |
| ثبهسا, ثبهسازز | asked | a deletion or an insertion is never corrected |

## Common words

181 common Persian finance and request words were run through the rule (the unit test
`CommonWords_AreNeverCorrectedToASymbol` keeps 100 of them): none is corrected to a symbol. Ten of them are
themselves symbols («رشد», «نماد», «ارزش», «آینده», «سیمان», «خودرو», «دارو», «معدن», «پالایش», «سلام»); they
resolve exactly as they did before this feature. «سلام» was therefore left out of the request-word list.

## Limits

- The catalog is the local copy, not production. The symbols are public and change slowly; the replay on the
  production export (task 7.1) is the check on real questions.
- "Accepted to another symbol: 0" holds by construction for one-slip typos of a real symbol. A word that is two
  slips from the symbol the user meant and one slip from a different symbol would be corrected wrongly; the
  notice line in the answer is the guard for that case, and `AutoCorrectEnabled` turns the rule off.
