# Design: Scenario Direct Answer, Feasibility and Interactive Chart

Status: Gate A: Approved by the owner on 2026-11-29 («Gate A تأیید، با پیشنهادهای OQها موافقم»; OQ-215 to OQ-218 accepted
as the agent's proposals; the full-loss threshold was added by the owner in the same message)

## Feature Folder

`171-option-scenarios/changes/scenario-direct-answer-and-feasibility`

## Problem

The owner tested «اگر اخابر ۱۰٪ بالا برود ضمخا۹۰۲۳ چقدر سود می‌دهد؟» on the Feature 171 card (2026-11-29) and found:

1. The question is not answered directly: the user must find the requested row and choose a column.
2. The entry price is the mid of the best bid and ask (375.5) but shows as 376, so 376 × 1,000 + fee does not give
   the card's −375,876. The owner does not want decimals in prices.
3. The best-result tile (+432,913) is a "today, +30%, +10 volatility points" node: unreachable today under the daily
   price band, and not in the table the user is looking at.
4. The footer shows the 90-day historical volatility (40%) next to the scenario volatility (158.6%), which confuses.
5. Cells that the daily price band makes unreachable (most of the "today" column) look like any other cell.
6. No percentage return; the user cannot read "how much on what I paid".
7. The owner also asked for the price at expiry below which the whole premium paid is lost, in the table and the chart,
   and for an interactive chart where the user moves the share price and reads the result live.

## Decisions

### D1. Entry price is an executable whole-rial price

When the user gives no entry price: a buyer (long) enters at the five-level fill of the ask side for the quantity
(Feature 168's `OptionComparisonPolicy.Fill`); a seller (short, covered call) at the bid side. A fill average is rounded
up to whole rial for a buyer and down for a seller. When the book cannot fill the quantity, the Feature 170 basis is used
(last trade; a mid is rounded the same way). A price the user gives is used as given. The source code in the payload says
which one was used (`ask_fill`, `bid_fill`, `market_basis`, `user`).

Effect: "today, no change" now shows the spread as well as the two fees.

### D2. Feasibility of a grid cell under the daily price band

With the band of the trading date (`L`, `U`) and its width `b = (U − L) ÷ (U + L)`:

- Today (offset 0): feasible when `L ≤ price ≤ U`.
- A later date with `n` trading sessions after the valuation date up to and including that date: feasible when
  `L × (1 − b)ⁿ ≤ price ≤ U × (1 + b)ⁿ`.
- Trading sessions are Saturday to Wednesday; official holidays are not counted (OQ-217). The card says so.
- When only an older band is stored, today's limits are `spot × (1 − b)` and `spot × (1 + b)`, and the card says the band
  is from an earlier day. When no band is stored every cell is feasible and the card says feasibility is unknown.

The Domain returns, per valuation date, the reachable price range; each node carries `Feasible`.

### D3. Summary tiles from feasible cells, per volatility shift

Best and worst result are chosen among feasible nodes, separately for each volatility shift; the tiles follow the
volatility tabs, so their value is always in the table on screen.

### D4. Footer

The scenario card and the scenario text show the scenario volatility and its source, the rate, the model and the fees.
The 90-day historical volatility line of Feature 170 is not shown in a scenario answer.

### D5. Direct answer

A headline above the tiles, and the first lines of the text answer, answer the question:

> اگر اخابر ۱۰٪ بالا برود (۱٬۶۸۶ ریال)، ۱ قرارداد ضمخا۹۰۲۳ (۱٬۰۰۰ سهم) با ۳۷۶٬۳۷۶ ریال هزینه:
> در سررسید ۱۰۹٬۳۲۴ ریال سود (۲۹٫۰٪) · اگر تا ۱۴۰۵/۰۹/۱۵ برسد ۱۱۳٬۴۳۱ ریال (۳۰٫۱٪).
> رسیدن به این قیمت دست‌کم ۴ جلسهٔ معاملاتی طول می‌کشد، پس امروز شدنی نیست.

(Figures illustrative.) Rules:

- One line per requested change or target price (the grid caps them). Each line lists expiry and every earlier date that
  is feasible; an infeasible date is left out and the minimum sessions are stated. A date the user named is always listed.
- With no requested change: the result at expiry with no change, the break-even and the full-loss threshold.
- Percent basis (OQ-215): long → total paid (premium × contract size × quantity + trade fee); covered call → net capital
  (share price × shares − premium received + fees); short → premium received, labelled «نسبت به پریمیوم دریافتی».
- Rounding (OQ-216): P&L in whole rial rounded down (towards −∞); percent with one decimal rounded down.

The Application layer chooses the headline items; the card and the text composer only word them.

### D6. Full-loss threshold

The underlying price at expiry at or beyond which the contract is not exercised: call `K × (1 + exercise rate)`, put
`K × (1 − exercise rate − transfer tax)`. Shown in whole rial: a call's threshold rounded down («۱٬۲۰۰ ریال یا کمتر»), a
put's rounded up («… یا بیشتر»), with its distance from today's price.

- Long: «زیان کامل در سررسید» — the whole amount paid is lost.
- Short: «کل پریمیوم برای شما می‌ماند»; covered call: «قرارداد اعمال نمی‌شود؛ سهم نزد شما می‌ماند» (OQ-219).
- Card: a tile; in the table a marker row at the threshold position and a «زیان کامل» mark on the expiry cells beyond it;
  in the chart a labelled vertical line and a light shaded area beyond it.

### D7. Interactive chart

The payload carries dense P&L curves: 1% steps over the grid's change range (at most 101 points) for every valuation
date and volatility shift. The chart has a draggable vertical handle (pointer and touch) and a range slider under it
(touch-friendly, keyboard arrows); both move the same cursor. A live readout shows the share price and change, and for
each date the P&L in rial and percent, whether that price is reachable by that date (from D2's ranges) and, at expiry,
full loss or break-even. Values between curve points are interpolated linearly; the expiry curve is piecewise linear, so
the error comes only from the curves before expiry and stays under one rial per share per 1% step for typical inputs.

Rejected: Black–Scholes in the browser (a second owner of the pricing rule); a server call per move (latency, load and
billing).

## Alternatives Considered

- Keep the mid as entry price and show one decimal: rejected by the owner.
- Hide infeasible cells: rejected; dimmed cells keep the grid regular and still show the "what if".
- Percent in every table cell: crowded on phones; a «ریال / درصد» toggle above the table instead (OQ-218).

## Risks

- Payload grows (curves): about 25 curves × 101 integers in the worst case; persisted with the message. Acceptable.
- Two owners of the percent rounding rule (C# for grid and headline, TypeScript for interpolated readouts): both tested
  against the same fixture figures.
- Holidays make D2 slightly optimistic; stated on the card.
- Payload version moves from 2 to 3; version-2 messages keep rendering without the new parts.
