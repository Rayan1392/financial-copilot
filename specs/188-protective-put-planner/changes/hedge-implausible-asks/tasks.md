# BUG-143 tasks

Status: Approved — Gate B, owner card «تأیید طرح و برنامه» 2026-12-10 20:31Z

- [x] 1. Row(): plausible ask levels only (OptionComparisonPolicy rule); state `implausible_ask`.
- [x] 2. Emptiness `only_implausible_asks` (code, text composer, frontend map); reworded `no_put_lowers_loss`.
- [x] 3. Row label «قیمت عرضهٔ غیرعادی» in text and card.
- [x] 4. Tests (use case, composer, card); bugs.md BUG-143, OQ-468; PR → develop.

The text answer lists no row states, so the label is in the card only (AC-2 text part: the emptiness sentence names it).
Hedge unit tests 224/224, card 18/18, tsc 37 (baseline).
