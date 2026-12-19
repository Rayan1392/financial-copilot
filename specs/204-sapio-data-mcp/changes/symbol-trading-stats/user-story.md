# User Story: Trading figures of one symbol in chat (BUG-172)

## Feature Folder

`204-sapio-data-mcp/changes/symbol-trading-stats`

## Layers / Area

Layers: backend
Area: AI · FinancialData · Billing

## Priority

P1

## Complexity

M

## Depends On

204-sapio-data-mcp phase 1 (`IMarketDataReader`, released)

## References

- `specs/204-sapio-data-mcp/changes/symbol-trading-stats/design-proposal.md` (Gate A approved 2026-12-18)
- `src/backend/FinancialCopilot.Application/DataTools/DataToolsContracts.cs` (`IMarketDataReader.GetLatestBarsAsync`, `DailyBar`, `MarketInstrument`)
- `src/backend/FinancialCopilot.Domain/Financial/MarketFilters/FilterLanguage.cs` (field meanings: volume = shares, value = rials, trades)
- `src/backend/FinancialCopilot.Application/AI/Orchestration/ConversationTaskStateContracts.cs` (dialogue gate; the pattern of `TryInterpretTechnicalOverviewAsync`)
- `src/backend/FinancialCopilot.Application/Scanner/LlmSymbolLookupParser.cs`, `MetricClarificationText.cs` (today's route)
- `src/backend/FinancialCopilot.Application/AI/Orchestration/AiQueryBillingOperationSelector.cs` (credits)
- `docs/domain-glossary.md`: «ارزش معاملات», «حجم معاملات»

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user,
I want to ask «ارزش معاملات اخابر» or «میانگین حجم معاملات ۳۰ روز اخیر اخابر»,
so that I get the number for that symbol instead of «معیار را نمی‌شناسم».

## Scope

- One resolved symbol (share, fund or right). The message names a trading measure: «حجم (معاملات)», «ارزش معاملات/معامله»,
  «تعداد معاملات/معامله». It may also name a statistic: «میانگین», «مجموع/جمع», «بیشترین/بیشینه/حداکثر»,
  «کمترین/کمینه/حداقل», «میانه». It may also name a window: «n روز (اخیر/گذشته)», «هفته/ماه اخیر».
- Web, Telegram and Bale (the same text answer).
- 1 credit when answered with data. Free when the symbol has no trade in the window.

## Out Of Scope

- Thresholds («ارزش معاملات اخابر بالای ۱۰ میلیارد است؟»): left to today's routes.
- Price statistics («میانگین قیمت ۳۰ روز X»), RSI and other `ta.*` values: `backlog.md`.
- Several symbols in one message: the first version takes one symbol. With more than one, today's route stays.
- Intraday (in-session) figures.

## Functional Requirements

1. FR-1 Routing. `SymbolTradingStatsIntentRules.Match(message)` returns (measure, statistic?, windowDays?) when the message
   has a trading measure word. It returns nothing when the message has a list or threshold word («سهم‌هایی»، «نمادهایی»،
   «کدام»، «فهرست»، «لیست»، «بالای»، «بیشتر از»، «کمتر از»، «زیر»), or «ارزش بازار», «ارزش صندوق» or «حجم مبنا».
   The dialogue gate tries it before the model, when there is no pending question. The rest of the text must resolve to
   exactly one symbol (the same resolver as technical overview). Otherwise the message keeps today's route.
2. FR-2 Window. «n روز» = the newest n trading days of the market, **including the latest trading day** (OQ-630).
   «هفته» = 5 trading days and «ماه» = 20 (OQ-631). The window is at most 250 days (`FilterLanguageLimits.MaxWindow`).
   Without a window and without a statistic, the answer gives the latest trading day's value and compares it with the
   average of the 20 trading days before it. Without a window but with a statistic, the window is 20 days and the answer
   says so.
3. FR-3 Values. Volume in shares, raw (not adjusted for capital increases; the answer says so when a capital increase
   falls inside the window — OQ-632). Traded value in rials, shown in billion toman like the symbol card, with the rial
   figure in the table. The number of trades is a count. Days in the window when the symbol had no trade are counted
   as missing, not as zero. The average is over traded days. The answer says «در ۳۰ روز معاملاتی، X روز معامله شد»
   when X < n (OQ-633).
4. FR-4 Answer. A Persian text answer and a small table: the statistic's value, the window (first and last date, Jalali),
   the traded-day count, the latest day's value and its ratio to the window average. Plus one line on the data source
   (end-of-day TSETMC data, after the session). Suggestions: «تحلیل تکنیکال X», «نمودار X», and the other measure
   («ارزش معاملات X» ↔ «حجم معاملات X»).
5. FR-5 No data. An unknown symbol keeps today's not-found reply. A symbol with no trade in the window gets
   «اخابر در ۳۰ روز معاملاتی اخیر معامله‌ای نداشته است», at no charge.
6. FR-6 Billing. The `symbol_trading_stats` operation costs 1 credit. The capability is listed in
   `AiQueryBillingOperationSelector` with a fixed price of 1, like other one-symbol answers. A no-data answer is free.
7. FR-7 Kill switch. `SymbolTradingStats:Enabled` (env `SYMBOL_TRADING_STATS_ENABLED`) is on by default in
   appsettings. Off, the message keeps today's route.
8. FR-8 Discoverability. One askable question in the «تحلیل تکنیکال» topic: «میانگین حجم معاملات ۳۰ روز {نماد}»
   (example اخابر). One guide bullet under «فیلتر دلخواه بازار» or the technical section.

## Data / Schema

No schema change. Reads `DailyInstrumentTrades` through `IMarketDataReader` (`GetInstrumentsAsync`, `GetLatestBarsAsync`,
`GetAdjustmentsAsync`) in the API's own DbContext (not the MCP read role).

## Acceptance Criteria

- [ ] AC-1 «میانگین حجم معاملات 30 روز اخیر اخابر چقدر بوده؟» → the average volume of اخابر over the newest 30 trading
      days with dates and traded-day count; 1 credit.
- [ ] AC-2 «ارزش معاملات اخابر؟» → the latest day's traded value (billion toman + rials) and its ratio to the 20-day average.
- [ ] AC-3 «تعداد معاملات فولاد در هفته گذشته» (no statistic word) → the daily average over 5 trading days, labelled
      «میانگین روزانه». «مجموع ارزش معاملات فولاد در ۱۰ روز» → the sum over 10 days.
- [ ] AC-4 These keep their current routes: «سهم‌هایی با ارزش معاملات بالای ۵۰۰ میلیارد ریال» (screener), «ارزش بازار اخابر»
      and «قیمت اخابر» (lookup), «حجم مبنا فولاد» («حجم مبنا» is excluded).
- [ ] AC-5 A symbol with no trade in the window → the no-trade sentence, 0 credits.
- [ ] AC-6 With `SymbolTradingStats:Enabled=false`, AC-1 gets today's reply.
- [ ] AC-7 Telegram and Bale get the same text (no picture).
- [ ] AC-8 Numbers match `get_daily_bars` (MCP) for اخابر on the same as-of date (manual check after release).

## Assumptions

- Days when the market was open but the symbol did not trade are missing days (OQ-633).
- The question's «امروز» is the latest stored trading day (end-of-day data).

## Open Questions

OQ-630 to OQ-633 in `specs/open-questions.md`, proposed answers in FR-2 and FR-3.
