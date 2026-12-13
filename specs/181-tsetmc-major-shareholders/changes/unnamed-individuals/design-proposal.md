# Design proposal: different «شخص حقیقی» holders merged into one (provisional BUG-149)

**Status: Gate A approved by Kamran on 2026-12-13 (card, option A: fix + repair history)**
Layers: backend · Area: FinancialData (Feature 181 storage, Feature 182 card, Feature 184 green buyers)
Change folder (after Gate A): `specs/181-tsetmc-major-shareholders/changes/unnamed-individuals/`

## What the owner saw

The خزر card (after session 1405/09/21, against the list of 14 Azar) shows «شخص حقیقی» 9.29%, 835.95M shares, **sold 167.54M** (~55.8bn toman). TSETMC's history for that holder shows 835.946M unchanged since 1405/08/17.

## Cause (checked on TSETMC, 2026-12-13)

TSETMC lists every natural person as «شخص حقیقی» with `shareHolderID = 0`; there is no holder id. خزر's dated lists from `cdn.tsetmc.com/api/Shareholder/32821908911812078/<date>`:

| dEven | Individual A | Individual B | SFC مفید-خودران |
|---|---|---|---|
| 20261201 | 835,945,811 (9.288%) | 207,537,674 (2.305%) | — |
| 20261205 (14 Azar) | 835,945,811 | 197,537,674 | — |
| 20261206 | 835,945,811 | 167,537,674 (1.861%) | — |
| 20261207 | 835,945,811 | 157,537,674 | — |
| 20261208 | 835,945,811 | 117,537,674 (1.305%) | 102,542,764 (entered) |
| 20261209 → 20261213 | 835,945,811 | below 1% (left) | 103,864,193 |

`ShareholderList.From` merges rows whose names fold to the same key by summing (OQ-328, decided for duplicate *named* holders). So two different people became one «شخص حقیقی» of 1,003.5M, and B leaving the list was shown as A selling 167.54M. The real story: A did not trade; a second individual sold down from 2.3% and left the list (still may hold < 1%).

## Other shares affected

Scan of today's list (dEven 20261213) for all 1,151 ordinary shares in the TSETMC market watch: **416 shares (36%) have two or more «شخص حقیقی» rows**, up to 24 in one share (2 rows: 100 shares, 3: 91, 4: 45, 5+: 180). `shareHolderID` is 0 on every one. In all of them any individual's trade, entry or exit is shown as one merged «شخص حقیقی» buying or selling, and the stored percent/shares of «شخص حقیقی» is a sum. It reaches:

- Feature 182 card and chat text (changes, 7/30/90-day windows, top-holders bar).
- Feature 184 green-valuation buyers («شخص حقیقی (نماد)» rows can be a new person entering, shown as a buyer).
- Instagram pictures made from those cards.

The reverse question (holder → shares) already ignores «شخص حقیقی», so it is not affected.

## Proposed fix

1. **Store unnamed individuals as separate rows.** `ShareholderList.From` keeps merging duplicate *named* holders (OQ-328 unchanged) but never merges «شخص حقیقی» rows. The table already allows several rows with one key per snapshot (no unique index), so no migration. The fingerprint stays «key|shares» per row.
2. **Match individuals between two lists by share count** in `ShareholdingComparison` (domain, one owner of the rule):
   - first pair rows with exactly the same share count (an individual who did not trade; the usual case);
   - then pair what is left by nearest share count (minimum total difference, sorted pairing);
   - rows left unpaired are «ورود به فهرست» / «خروج از فهرست».
   For خزر: A pairs exactly (no change), B is «خروج از فهرست», SFC «ورود به فهرست». Card: no «فروش» row.
3. **Show them apart**: each individual is its own row «شخص حقیقی» (the card already shows percent and shares next to it). Every reader that groups or keys by `HolderNameKey` (EF readers, green buyers query, card builder, text composer) is checked at Gate B so duplicates don't throw or re-merge.
4. **Repair stored history**: snapshots stored so far hold merged sums. Re-read the stored days of every share whose stored lists hold a «شخص حقیقی» row from TSETMC's dated endpoint and rewrite those snapshots (dry-run first with counts, then the real run on the owner's OK, like the BUG-126 repair).

## Decision for the owner

- **A (recommended): steps 1–4.** Correct today and in the 7/30/90-day windows; costs one repair run.
- B: steps 1–3 only, no repair. Correct from the next stored list; windows reaching back before the fix keep mixed sums for up to 90 days.
- C: no matching; never show «خرید/فروش» for «شخص حقیقی» when a list holds several of them, only the net change of all individuals labelled «مجموع اشخاص حقیقی». Simplest, but hides real single-person trades.

## Risks and assumptions

- Matching is a heuristic: two individuals who both trade on the same day can be paired the wrong way. Exact-count pairing is right whenever only one of them traded, which is the common case.
- Over a 90-day window more individuals change, so nearest pairing is weaker; the card still never merges two people.
- Feature 184's green buyers will show fewer «شخص حقیقی» buyers once entries stop looking like buys.
