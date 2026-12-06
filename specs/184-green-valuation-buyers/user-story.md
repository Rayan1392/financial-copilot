# User Story: Buyers Of All-Green Shares

## Feature Folder

`184-green-valuation-buyers`

## Layers / Area

Layers: backend · frontend · telegram-gateway (text answer only)
Area: AI · FinancialData · Conversations

## Priority

P1

## Complexity

L (slice 1 funds: M; slice 2 major shareholders: M)

## Depends On

148-cyclicalwaves-v2-independent-financial-data-provider, 159 change `equilibrium-intraday-price`,
179-fund-portfolio-answers, 180-fund-holders-answers, 181-tsetmc-major-shareholders, 182-major-shareholders-answers,
178-chat-question-understanding (all released)

## References

- `specs/184-green-valuation-buyers/design-proposal.md` (Gate A approved 2026-12-05; OQ-375 – OQ-378)
- `specs/180-fund-holders-answers/user-story.md` (share identity, month rule, purchase/sale amounts, card language)
- `specs/182-major-shareholders-answers/user-story.md` and change `holder-holdings` (windows, change sets, value)
- Code: `ValuationGaugeSnapshotReader` / `ValuationGaugeTickerMatcher`, `ValuationGaugeProjector.PositionFor`,
  `ValuationGaugeQuoteSelection`, `FundHoldingChange` (Domain), `EfCoreFundHoldersQuery`, `ShareholdingComparison`
  (Domain), `EfCoreMajorShareholdersReader`, `ChatCapabilityAvailability`, `InitialConversationalCapabilityCatalog`,
  `AskableQuestionCatalogContent`, `TelegramAssistantResponseRenderer`
- Data: `FinancialIngestionDbContext` (CyclicalWavesV2 gauge tables, tickers, companies, trades, shareholder lists);
  `FinancialProviderDbContext` (fund reports, snapshots, period activities, governed mappings)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user looking for undervalued shares,
I want to ask which funds or major shareholders bought shares whose P/E, P/S and equilibrium gauges are all green,
so that I see where informed money went among shares that look cheap by all three measures.

## Scope

- Domain rule «all-green» (one owner) and a bulk green screen over the stored gauges and prices.
- Slice 1: capability `green_value_fund_buyers`, card, text answer, billing, switch.
- Slice 2: capability `green_value_major_holder_buyers` on the same card and screen.

## Out Of Scope

- The plain question «کدام سهم‌ها سه‌سبزند؟» (OQ-377 → backlog).
- Gauge history or «green at the end of the month» (backlog).
- Vendor calls at question time; changes to gauge sync, fund import or shareholder sync.
- Rights, fund units, bonds; linking holder names to funds or symbols.

## Functional Requirements

1. **All-green (Domain).** `ValuationVerdict.Create(peStatus, psStatus, price, equilibriumMedian)`: each ratio is
   `Green` when the provider status is 1 or 2, `NotGreen` for 3 or 4, `Missing` otherwise or when the gauge is absent;
   equilibrium is `Green` when price < median (strict), `NotGreen` when ≥, `Missing` when price or median is absent or
   the range has `HasRange = false`. `IsAllGreen` only when all three are `Green`. `ValuationGaugeProjector` uses the
   same ratio mapping (one owner).
2. **Screen.** `IGreenValuationScreen.ReadAsync` returns the all-green shares (company id, main-board symbol, company
   name, P/E today/mean, P/S today/mean, price, price date, median, gauge fetch time) and coverage counts (tickers read,
   matched, missing a gauge, no price). Vendor ticker ↔ company uses the existing matcher's rule (cw2 id, else unique
   active ticker with the same ISIN), extracted to one shared function. Price per `ValuationGaugeQuoteSelection`; a
   price older than 7 days counts as no price. Result cached 10 minutes; one structured log line per read.
3. **Funds — month.** The latest Jalali report month any active fund has filed; funds without a report for that month
   are left out; the card names the month and the number of funds that filed it.
4. **Funds — net buy.** Per fund and green company (all ordinary-share instruments IRO1/IRO3 of the company, governed
   mappings applied as in Feature 180, rights excluded): purchase cost without bonus lines − sale proceeds of that month.
   Counted when > 0. Unresolved lines without a mapping are not counted; their number is shown.
5. **Funds — views.** By share (default): share, its three values vs mean, buyer count, total net buy, ordered by total
   net buy (OQ-378); opening it lists funds (symbol, name, net buy, month-end weight). By fund: fund, green shares bought,
   total net buy; opening it lists shares. At most 50 rows per view, then «و n مورد دیگر».
6. **Major shareholders — window.** Default 30 days (OQ-375); «آخرین تغییر», 7 and 90 days from the question's words
   (Feature 182 window words and bases).
7. **Major shareholders — buy.** Per green company's main-board instrument, `ShareholdingComparison` between the window
   base and the newest list; `Entered` and `Increased` count. With `capitalChanged`, only rows whose percent rose count.
   Value = share delta × today's price ÷ 10 (toman); no value when no price.
8. **Major shareholders — views.** By share (holders, total value) and by holder (shares, total value); holders grouped
   by folded name key. Same limits as requirement 5.
9. **Card.** `GreenValueBuyersCard` schema version 1: `buyerKind` (`Funds` | `MajorHolders`), month or window and its
   dates, valuation time, tiles (green shares today, green shares bought, buyers, total amount), both views, coverage
   line, the no-advice line «این فهرست توصیهٔ خرید یا فروش نیست». Payload computed on read. Frontend: one component,
   two tabs, expandable rows, symbols large, light/dark, no sideways scroll at 375 px.
10. **Empty states.** No green share today; no buyer in the month/window; no fund report; no shareholder list. Each a
    free sentence without a card.
11. **Understanding.** Two registry capabilities with Persian aliases and examples («سه‌سبز»، «هر سه عقربه سبز»،
    «زیر میانگین P/E و P/S و قیمت تعادلی») and fixed fallback rules: (fund word | major-shareholder word) + three-gauge
    word + buy word. Neither steals the questions of `fund_holders`, `fund_portfolio`, `major_shareholders`,
    `valuation_gauges` (their examples still route as before). One example each in the askable-question catalog.
12. **Text answer.** Title, month/window and valuation time lines, top 10 of the by-share view (symbol, buyers, amount),
    coverage line, no-advice line; used for Telegram, history and copy.
13. **Billing and switch.** 1 credit when the card has at least one row; otherwise free. Switches
    `GreenValueBuyers:FundsEnabled` and `GreenValueBuyers:MajorHoldersEnabled`, default false.
14. **Log.** One line per answer: kind, month/window, green shares, buyers, rows, outcome, duration, correlation id.
    No user text.

## Acceptance Criteria

- [x] AC-01 `ValuationVerdict` table tests: every status 1–4/other × price below/equal/above median/missing; اخابر
      1405/09/14 values give all-green.
- [x] AC-02 Projector and verdict agree on every ratio status (unit test over both).
- [x] AC-03 Screen: a ticker missing P/S, one with `HasRange=false`, one with a 10-day-old price and one unmatched ticker
      are counted in the right coverage bucket and left out (PostgreSQL integration test).
- [x] AC-04 Funds net buy: purchase with a bonus line, a buy-and-sell month with net < 0, a new entry, IRO1+IRO3 of one
      company merged, rights line ignored, a fund that did not file the latest month left out (integration test).
- [x] AC-05 Both fund views ordered and truncated as requirement 5 (unit test).
- [x] AC-06 Major holders: entered, increased, decreased, `capitalChanged` with percent up and with percent down, 30-day
      default and «۷ روز» window (unit + integration test).
- [x] AC-07 Routing: the examples of both capabilities route to them; the existing examples of `fund_holders`,
      `fund_portfolio`, `major_shareholders` and `valuation_gauges` keep their routes (unit tests).
- [x] AC-08 Billing: card with rows settles 1 credit; every empty state is free (unit test).
- [~] AC-09 Card renders both tabs, expansion, empty coverage line and 375 px without sideways scroll (frontend tests).
- [x] AC-10 Text answer matches requirement 12 (unit test).
- [ ] AC-11 Owner check on production before each switch is turned on: the answer for Aban lists اخابر among the green
      shares and its buying funds match the fund cards of those funds.

Slice 1 status (2026-12-05): AC-01, AC-02, AC-05, AC-07 (funds), AC-08, AC-10 in `GreenValueBuyers184Tests`; AC-03 split
between `GreenValueBuyers184PostgreSqlTests` (what the reader returns for a missing P/S, `HasRange=false`, duplicate and
missing ISINs) and the unit screen test (the coverage buckets, the 10-day-old price); AC-04 in the PostgreSQL test (bonus
line, IRO1+IRO3, rights, late fund) plus the builder unit test (net < 0 left out). AC-09: tabs, expansion and coverage
in `green-value-buyers-card.test.tsx`; the 375 px check is by layout (rows wrap, names truncate), not by a browser test.
AC-06 and the holder half of AC-07 belong to slice 2.

Slice 2 status (2026-12-06): AC-06 in `GreenValueBuyers184Tests` (entered, increased, sold, capital change with percent up,
equal and down; 30-day default, 7- and 90-day windows, the latest-change window with a confirmed unchanged list) and in
`GreenValueBuyers184HoldersPostgreSqlTests` (the reader loads only the newest list and the window's base of each green
share). AC-07 holders: the holder examples route to `green_value_major_holder_buyers` with their window; fund, holder and
`major_shareholders` questions keep their routes. AC-08 holders: one credit with rows, empty states free. Frontend holder
card in `green-value-buyers-card.test.tsx`.

## Implementation Notes (slice 1)

- Routing: `green_value_fund_buyers` is gate-routed only (`GateRoutedOnly`): the fixed rules in
  `GreenValueBuyersIntentRules` route the question before the model, and the model is not offered the capability. The
  registry still lists it with its aliases and example. A wording the rules miss falls to the normal routes.
- Screen cache: a 10-minute memory cache (`GreenValuationScreenCache`); it is not dropped on each gauge sync, so an answer
  can be up to 10 minutes behind a sync. The card shows the gauge fetch time.
- The vendor ticker ↔ share rule is applied in reverse in `EfCoreGreenValuationSourceReader` (a ticker stands for one share
  when no other active ticker has its ISIN); it shares `ValuationGaugeSnapshotReader.NormalizeIsin` with the single-company
  matcher instead of a new extracted function.

## Implementation Notes (slice 2)

- A holder buys when it entered the list or raised its holding in the window. An entry has no value (the holding below 1%
  is not published), so its value is not counted; the card says so. When the share count changed (capital increase) the
  rise is read in percent and carries no value either.
- Value of a raise = share delta × today's canonical price (rial). Holders are grouped by the folded holder key; holder
  rows are ordered by value, then by the number of shares bought.
- The window base is chosen by Feature 182's `ShareholdingWindowBases.Choose` (the list in force at the window start); a
  share tracked for less than the window is compared from its oldest list and counted as partial; a share with fewer than
  two lists is counted as «without lists».
- `EfCoreGreenValueMajorHolderBuyersQuery` reads at most 500 days back and only two lists per green share (the newest and
  the base), for the active instrument of each ISIN with the newest list. Switch `GreenValueBuyers:MajorHoldersEnabled`
  (default false).

## Assumptions

- The provider status of the P/E and P/S gauges is current after each Full sync; a stale gauge (> 3 days) is still used
  and the card shows its fetch time.
- Few hundred green shares × ~300 funds is one aggregate SQL per answer; no new index unless the integration test on a
  copy of production data shows > 1 s (then `(PeriodEndDate, TradingInstrumentId)` on activities, a separate task).
