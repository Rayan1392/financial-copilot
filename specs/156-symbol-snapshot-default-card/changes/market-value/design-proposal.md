# ارزش بازار در کارت نماد و کارت مقایسه — design

Status: Approved — Gate A and Gate B approved together by Kamran 2026-12-16 18:27 UTC (card «بله، به میلیارد تومان»; OQ-580, OQ-581).

Change: `156-symbol-snapshot-default-card/changes/market-value` (also shown by Feature 212's comparison card)

## What exists
- `TradingInstruments.TotalShares` + `TotalSharesObservedAt`: the share count from the TSETMC market watch (Feature 177,
  `InstrumentShareCountWriter`; written on every full market-watch read when it changes; option/futures rows left out).
- `EfCoreIssuedShareCountReader` already picks the company's main instrument by its own instrument code + ISIN (never
  the rights instrument), with a 2 s bound. It is registered only when `QuarterlyFinancialReports:MarketShareBasis:Enabled`
  is on (off on prod), so the card needs its own registration of the same reader.
- The card already reads the last price (`IMarketQuoteResolver`).

## Proposal
- Market value = the card's last price × the main instrument's share count. Shown in toman, «میلیارد تومان»
  (rial ÷ 10 ÷ 10⁹), with thousands separators, e.g. «۸۹٬۵۰۰ میلیارد تومان» — the same unit the monthly sales use.
- Symbol card: one line under the price, «ارزش بازار: ۸۹٬۵۰۰ میلیارد تومان».
- Comparison card: a new row «ارزش بازار» right after «آخرین قیمت».
- Telegram/Bale text: the same line.
- No value when there is no price or no single positive share count (row/line hidden; no zero, no guess).
- Funds and rights are not in scope (the symbol card is for company shares).
- No extra credits (part of the 3-credit card). No migration. No new provider call (reads stored data only).

## Open questions (provisional)
- OQ-a: unit «میلیارد تومان» (recommended) or «همت» (هزار میلیارد تومان).
- OQ-b: show the share count date when older than 30 days? (recommended: no, the count changes only on capital
  increases and the feed writes it on change).

## Check before Gate B
- How many active shares on prod have `TotalShares > 0` (owner query below).
