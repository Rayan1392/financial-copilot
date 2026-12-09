# BUG-140 local test fixes — tasks

Status: Gate B approved 2026-12-09 17:34Z (with Gate A, card «تأیید طرح و برنامه»). Scope: `design-proposal.md` in this folder.

- [x] 1. `IOptionMarketSnapshotReader.IsListedUnderlyingAsync` (default member + EF by instrument or TSE symbol); used by
  `HasListedOptionsAsync`. PG test `IsListedUnderlying_MatchesTheInstrumentSymbol_WhenTheCompanySymbolIsLatin`; gate test
  with «BMLT».
- [x] 2. Detector: «در اختیار خرید/فروش/معامله» is an option word; corpus q212–q214.
- [x] 3. Handover keeps the handed request as the turn's option request; gate test `Handover_ContractSelection_KeepsTheSelectionInputsInTheFrame`.
- [x] 4. `shares_held` on contract_selection/position_sizing; `shares_to_acquire` through reading, frame, plan (acquisition goal),
  spec (`sta=`), query, `SelectionRequest`, `BudgetFill` (`FillStop.SharesTarget`), payload, text and card.
- [x] 5. Trading date beside the spot; data time = book time when current, else «پایان روز …» (text + card).
- [x] 6. One reading per turn: the handover reuses a Planned/ShadowQueued decision of the same turn.
- [x] 7. Defaults `TimeoutMilliseconds` 6000, `MaxOutputTokens` 1200; `docs/ai-semantic-intent-layer.md`.
- [x] 8. Owner's local retest (6 live): وبملت card, Azar filter, capital, 500k shares, data time, one call per turn OK.
- [x] 9. Retest findings: `appsettings.json` still had 2500 ms / 800 (now 6000 / 1200); a follow-up of a selection lost the
  months and money (frame from a selection slot now carries side, months, money, move, goal, shares) and the fixed-rule
  reading never marked follow-ups (now: previous frame + no underlying/contract named). Gate test
  `FollowUp_OfASelection_KeepsItsMonthsAndMoney` (model and fallback).
- [x] 10. Owner retest (3 live, 24/30 total): Azar only, follow-up keeps Azar + capital (even on a 6 s timeout), 200M budget read, appsettings 6000 ms.
- [x] 11. Owner decision 2026-12-09 19:16Z: «سررسید بعدی» keeps every listed expiry; the nearest one is marked as the one asked
  (`OptionSelectionSpec.NextExpiryAsked` slot `snx=1`, payload `expiries[].asked`, card highlight + badge, text «سررسید بعدی که پرسیدید»).

Not changed: task-state expiry (20 min), «صندوق اهرم» (PR 110), Latin TSE symbols in answer titles («اختیار خرید BMLT», develop too), a follow-up costing the full 3 credits (approved price), an unknown-role amount not used by the fixed-rule reading (G3).
