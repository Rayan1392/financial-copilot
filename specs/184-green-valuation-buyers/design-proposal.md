# Design Proposal: Buyers Of All-Green Shares («کدام صندوق‌ها / سهامداران عمده سهام سه‌سبز خریدند؟»)

Status: Gate A: Approved by Kamran on 2026-12-05 (decision card «تأیید با پیشنهادها»: Q1–Q4 = OQ-375–OQ-378 as proposed)

## Feature Folder

`184-green-valuation-buyers`

## Layers / Area

Layers: backend · frontend · telegram-gateway (text answer only)
Area: AI · FinancialData · Conversations

## Priority / Complexity

P1 · L (two slices: funds, then major shareholders)

## Depends On

- 148-cyclicalwaves-v2-independent-financial-data-provider (P/E, P/S gauges and equilibrium range, latest state)
- 159 change `equilibrium-intraday-price` (`ValuationGaugeQuoteSelection`, the price compared with the range)
- 179-fund-portfolio-answers and 180-fund-holders-answers (monthly fund reports, share identity, purchase/sale amounts)
- 181-tsetmc-major-shareholders and 182-major-shareholders-answers (daily lists, `ShareholdingComparison`, windows)
- 178-chat-question-understanding (capability registry, interpreter)

## Goal

The owner's idea (2026-12-05, with the اخابر gauge picture): Sapio answers

- «کدام صندوق‌ها در آخرین دوره سهامی خریدند که هر سه عقربه‌اش سبز است؟»
- «کدام سهامداران عمده سهام سه‌سبز خریدند؟»

A share is **all-green** when its P/E gauge, its P/S gauge and its equilibrium range all sit below their middle
(on 1405/09/14 اخابر: P/E 10.44 < mean 14.22, P/S 3.76 < mean 6.08, price 1,647 < range median 4,713).

## Owner's answers in the brainstorm (2026-12-05)

| # | Question | Answer |
|---|---|---|
| 1 | Green = below the mean, «below the lower bound» included; equal to the mean is not green; a share without a P/E (loss) is out | Yes |
| 2 | Valuation date | Today (latest stored gauges; there is no gauge history) |
| 3 | Fund net buy = purchase amount (bonus shares of a capital increase excluded) − sale amount > 0; new entries and increases both count | Yes |
| 4 | Funds that have not filed the latest month are left out | Yes |
| 5 | A share missing any of the three gauges is left out; the card says how many were left out | Yes |
| 6 | Output by share or by fund | Both |
| — | The same screen for major shareholders | Requested |

## Discovery

- **Gauges are local.** `CyclicalWavesV2GaugeDetails` (PE, PS: Close, Min, Avg, Max, provider `Status`),
  `CyclicalWavesV2GaugeAvailability` and `CyclicalWavesV2EquilibriumRanges` (Min, Avg, Max) hold the latest state of
  every vendor ticker. `CyclicalWavesV2SyncWorker` runs a Full sync at 02:30 and 15:30 UTC. Screening every share is
  one database read; no vendor call is made at question time.
- **Ratio position.** `ValuationGaugeProjector.PositionFor(status)`: 1 BelowMin, 2 MinToAverage, 3 AverageToMax,
  4 AboveMax, other Unranked. Below the mean = 1 or 2. The card's «بین حد پایین و میانگین» is status 2.
- **Equilibrium position.** The projector compares a canonical price (`ValuationGaugeQuoteSelection`: today's intraday
  trade or the daily row) with Min/Avg/Max. Below the median = `BelowRange` or `LowerHalf`.
- **Vendor ticker → our share.** `ValuationGaugeTickerMatcher` matches one company to a vendor ticker (cw2 external id,
  or unique active ticker with the same ISIN). The screen needs the reverse, in bulk: vendor ticker → `Companies.Id`.
- **Funds.** `FundEquityPositionSnapshots` and `FundEquityPeriodActivities` hold per fund, month and instrument the
  beginning/ending quantity, purchase cost, sale proceeds; `FundHoldingChange.IsBonusShares` marks bonus lines.
  Feature 180 maps a company to its ordinary-share instruments (IRO1/IRO3, all boards) and applies governed mappings
  to unresolved lines; it reads one share at a time.
- **Major shareholders.** Daily lists per instrument; `ShareholdingComparison.Compare(base, current)` gives
  Entered / Increased / Decreased / Left with share counts; Feature 182 builds window bases (latest, 7, 30, 90 days)
  and flags `capitalChanged` when the company's share count changed (changes are then read in percent).
  Holders are names only; they are not linked to funds or symbols (owner, 2026-12-04).
- **No gauge history.** Only the latest gauge state is stored, so «green at the end of Aban» cannot be computed.

## Proposed Design

### 1. Domain: one owner of «all-green»

`ValuationVerdict` (Domain, `FinancialCopilot.Domain.Financial.Valuation`): a value object built from the P/E status,
the P/S status, the price and the equilibrium median. It answers `IsAllGreen` and, per gauge, `Green | NotGreen |
Missing`. Rules: ratio green when status ∈ {1, 2}; equilibrium green when price < median (strict); any missing input
→ `Missing`. The single gauge card keeps its own projector; both use the same position mapping so the colours cannot
disagree.

### 2. Application: the green screen (shared by both slices)

Port `IGreenValuationScreen.ReadAsync(ct)` → `GreenValuationScreenResult`:
- `Shares`: company id, display symbol (main board), P/E today and mean, P/S today and mean, price and median, price
  date, gauge fetch time;
- `Coverage`: vendor tickers read, matched to our shares, left out for a missing gauge, left out for no recent price.

Infrastructure: one query over the three gauge tables joined to `CyclicalWavesV2Tickers` and our companies (cw2 id or
unique ISIN, the matcher's rule, extracted so the two paths share it), plus a bulk price read with the same
`ValuationGaugeQuoteSelection`. Result cached in memory for 10 minutes and dropped after each gauge sync.
Expected size: a few hundred green shares out of ~700 covered tickers.

### 3. Slice 1 — funds (`green_value_fund_buyers`)

1. **Month.** The latest Jalali report month any fund has filed (Feature 180 rule). Only funds that filed that month.
2. **Net buy.** Per fund and share (all ordinary boards of the company merged, governed mappings applied, rights
   excluded): purchase cost without bonus lines − sale proceeds. A row counts when it is > 0.
3. **By share** (default view): each green share with funds buying it — number of funds, total net buy, its three gauge
   values (today vs mean); sorted by total net buy. Opening a share lists its funds with net buy and weight at month end.
4. **By fund** (second tab): each fund with the green shares it bought — count, total net buy; opening a fund lists its
   shares. Sorted by total net buy.
5. **Tiles.** Green shares today, green shares bought by at least one fund, funds buying, total net buy (میلیارد تومان);
   the coverage line («n سهم به‌دلیل نداشتن یکی از سه عقربه بررسی نشد»), the report month and «ارزش‌گذاری: امروز، {time}».
6. **Bounds.** One aggregate SQL over the latest month for the green instrument set; the payload carries at most 50 shares
   and 50 funds per view (more → «و n مورد دیگر»).

### 4. Slice 2 — major shareholders (`green_value_major_holder_buyers`)

1. **Window.** Feature 182 windows; default 30 days (see Q1), «آخرین تغییر», 7 and 90 days by the question's words.
2. **Buy.** Per instrument (main board), the base and current lists of the window; `Entered` and `Increased` rows count
   as buys. When `capitalChanged`, a row counts only when its percent rose (Feature 182 rule, OQ-335).
3. **Value.** Share delta × today's price ÷ 10 (toman), the same approximation as change `holder-holdings`.
4. **Views.** By share (holders buying it, total value) and by holder (shares bought). Holders are matched by their
   folded name key only (no link to funds).

### 5. Chat, card, text, billing

- Two registry capabilities with Persian aliases (سه‌سبز، هر سه عقربه سبز، زیر میانگین P/E و P/S و قیمت تعادلی), plus
  fixed rules for the fallback (fund / major-shareholder word + three-gauge word + buy word).
- Card `GreenValueBuyersCard` (payload computed on read, schema version 1) with `buyerKind = Funds | MajorHolders`;
  one React component, two tabs (by share / by buyer), mobile at 375 px, light and dark.
- Text answer for Telegram and history: top 10 shares with buyer count and amount, the coverage line, the date lines.
- Billing: 1 credit when the card has at least one row; free otherwise. Switch per capability in
  `ChatCapabilityAvailability`, off by default until the owner checks production.
- Wording: «این فهرست توصیهٔ خرید یا فروش نیست» (same line as the gauge cards).
- Log: one line per answer (kind, month/window, green shares, buyers, rows, duration, correlation id).

## Alternatives Considered

- **Daily snapshot of gauge verdicts** (to ask «green at month end»): left for later (backlog); it cannot rebuild Aban.
- **A general «three-green» screener question** («کدام سهم‌ها سه‌سبزند؟»): the screen of section 2 makes it cheap;
  out of scope now (backlog) unless the owner wants it in (Q3).
- **Vendor calls at question time**: rejected; the data is already stored twice a day.

## Risks

- Gauges and prices are from today, the fund month is past: the card states both dates so nobody reads it as «the fund
  bought because it was green».
- Vendor ticker ↔ company mismatches leave shares out silently → the coverage counts are shown and logged.
- Unresolved fund lines without a governed mapping are not counted (as in Feature 180); the card states the count.

## Open Questions (for Gate A)

- **Q1 (OQ-375)** Major-shareholder default window: proposal 30 days. Alternative: «آخرین تغییر» or 90 days.
- **Q2 (OQ-376)** One feature with two slices (funds first, then major shareholders, two PRs). Alternative: both in one PR.
- **Q3 (OQ-377)** Include the plain screener question «کدام سهم‌ها سه‌سبزند؟» now? Proposal: no, backlog.
- **Q4 (OQ-378)** Ordering of the by-share view: total net buy (proposal) or number of buyers.
