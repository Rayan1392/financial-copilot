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
- [ ] 8. Owner retests the four questions locally (≤ 6 live questions).

Not changed: task-state expiry (20 min), «صندوق اهرم» (PR 110), Latin TSE symbols in develop answer titles.
