# User Story: Symbol card and comparison card v2

## Feature Folder

`156-symbol-snapshot-default-card/changes/card-v2` (also covers `212-symbol-comparison-card/changes/card-v2`)

## Layers / Area

Layers: backend | frontend
Area: AI | FinancialData | Billing

## Priority

P2

## Complexity

M

## Depends On

156-symbol-snapshot-default-card, 159 valuation gauge cards, 212-symbol-comparison-card

## References

- [design](design-proposal.md); OQ-595, OQ-596, OQ-597
- `ValuationGaugeCardsUseCase` (Feature 159), `AnswerPictureCharging` (change «symbol-card-enrich»)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user,
I want the symbol card and the comparison card to show the equilibrium price, P/E and P/S, quarterly amounts in
billion toman, and to copy the comparison card as a picture,
so that one card answers the valuation question without opening the gauge answers.

## Owner request (2026-12-16 21:34 UTC)

1. Picture copy for both cards. 2. Quarterly net profit in billion toman like monthly sales. 3. P/S under the P/E row.
4. Equilibrium price under the price row. 5. Card price 3 → 5 credits; two symbols 10, three 15. Picture: one symbol
1 credit, two 2, three 3.

## Scope

- One valuation read per symbol (P/E, P/S, equilibrium) inside the symbol card use case, with its own section timeout
  (a slow price cannot cut it); the comparison column takes its P/E from it.
- Quarterly amounts (sales, gross profit, net profit, bank rows) in billion toman; EPS stays in rials (OQ-595).
- Equilibrium as range + midpoint + position (OQ-596). Gauges switched off: lines hidden, price unchanged (OQ-597).
- Credits: `SymbolSnapshotBillingPolicy.CreditsPerAnswer` = 5; comparison = 5 × columns with data.
- Picture: the web sends the answer's message id; the server counts the stored comparison card's charged columns and
  charges that many credits (status `AnswerPictureCreated.N`); everything else stays one credit. Telegram pictures free.

## Out of scope

Telegram picture layout changes; the guide (it states no card tariff).

## Acceptance Criteria

- AC-01 The symbol card shows «قیمت تعادلی: L تا U ریال (میانه M) — position» right under the price, and a section
  «ارزش‌گذاری» with P/E then P/S; a missing value hides only its line.
- AC-02 The comparison card shows the row «قیمت تعادلی» right under «آخرین قیمت» and «P/S» right under «P/E».
- AC-03 Quarterly amounts show in billion toman; EPS in rials.
- AC-04 A card with data costs 5 credits; a comparison 10 / 15; no-data answers stay free.
- AC-05 Copying or sharing the comparison card's picture costs one credit per symbol with data; the button hint says so.
- AC-06 No horizontal scroll at 320–1000 px (browser checks).
- AC-07 Answers stored before this change still render (no valuation lines, old units as stored).

## Assumptions

- The server, not the web, decides the picture price; an unreadable or foreign message costs one credit.
- With no price the price section shows its notice only, so the equilibrium line is hidden too.
