# User Story: Market value on the symbol card and the comparison card

## Feature Folder

`156-symbol-snapshot-default-card/changes/market-value`

## Layers / Area

Layers: backend | frontend
Area: AI | FinancialData

## Priority

P2

## Complexity

S

## Depends On

156-symbol-snapshot-default-card, 177-tsetmc-market-watch-feed, 212-symbol-comparison-card

## References

- [design](design-proposal.md); OQ-580, OQ-581
- `TradingInstruments.TotalShares` (Feature 177 `InstrumentShareCountWriter`), `EfCoreIssuedShareCountReader` (Feature 144 change «market-share-count-eps-basis»)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user,
I want the symbol card and the comparison card to show each share's market value,
so that I can see a company's size next to its price and ratios.

## Business Context

Owner ask 2026-12-16 18:25 UTC: «امکان نمایش ارزش بازار Market Value هر نماد بر اساس دیتای TSETMC (مارکت واچ)». On prod
2,687 active instruments carry a positive share count (latest written 2026-12-16 09:14 UTC).

## Scope

- Market value = the card's last price × the share count of the company's main instrument (own instrument code and
  ISIN; never the rights instrument; one positive count only). Shown in «میلیارد تومان», whole billions.
- Symbol card: line «ارزش بازار: X میلیارد تومان» under the price. Comparison card: row «ارزش بازار» after the price,
  hidden when no column has a value. Telegram/Bale text: the same line.
- Read only when the price is there, as its own small section inside the card's turn budget; a failure hides the value.
- Port `ISymbolShareCountReader`, registered on its own (the quarterly market share basis switch stays independent).

## Out Of Scope

- Funds, rights, a share-count date, market value in screeners or other answers.

## Acceptance Criteria

- [x] Price 3,450 rial × 26,000,000,000 shares shows «ارزش بازار: ۸٬۹۷۰ میلیارد تومان» (card, text).
- [x] No count, a failed read or no price → no line, the price unchanged; the count is not read without a price.
- [x] The comparison card shows the row with «ارزش بازار ثبت نشده» for a column without a value, and no row when none has one.
- [x] No extra credits, no migration, no provider call.
- [x] Browser checks: comparison 2/3 columns and symbol card, 320–1000 px, no horizontal overflow.
