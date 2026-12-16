# Design proposal: RSI oversold questions in chat (BUG-167)

Status: Gate A: Approved by Kamran on 2026-12-16 (card, 21:30 UTC; default reading 30% / 15%)

## Feature Folder   `199-technical-analysis/changes/rsi-oversold-routing`
## Layers / Area    backend · AI, Scanner
## Priority         P1
## Complexity       S
## Depends On       199 phase 1 (technical screen), 204 phase 4 (chat screener expressions)
## References       `src/backend/FinancialCopilot.Application/AI/Orchestration/TechnicalOverview/TechnicalScreenIntentRules.cs`, `.../MarketScreenPhrasing.cs`, `docs/technical-analysis.md`, `docs/sapio-data-tools-mcp.md`

## Owner report (2026-12-16, prod data 1405/09/25)

1. «Rsi اشباع فروش» → `semantic:symbol_metric_lookup`, 32.6 s, «نماد «rsi» را در فهرست نمادها پیدا نکردم».
2. «نمادهایی که بعد رشد شارپ، اصلاح قیمتی کرده و rsi الان در اشباع فروش هست» → `technical_screen`, only
   «RSI روزانه زیر ۳۰», 0 symbols. The rise-then-pullback part was dropped without a word.

## Findings

- **(1) cause.** `TechnicalScreenIntentRules.TryMatch` needs a list word (سهم, نماد, کدام …) or the `BareRsi` form, and
  `BareRsi` needs a number («RSI زیر ۳۰»). «RSI اشباع فروش» has neither, so the F199 fast path is skipped and the
  semantic interpreter reads «rsi» as a symbol.
- **(2) cause.** With a list word, the rules read «rsi … اشباع فروش» as RSI < 30 and never look at the rest of the
  message. Nothing checks that every condition in the message was read.
- **(2) is 0 really right?** Yes. Checked read-only with the MCP `screen_market` on 1405/09/25: of 756 evaluated shares
  none has daily RSI 14 below 40, only 8 below 50 (lowest ولکار 42.3). ولکار RSI recomputed independently from its 80
  raw bars (Wilder, no adjustment in range) = 42.24, matching the snapshot. The market is after a strong rally, so an
  empty oversold list is the true answer that day, not a data or filter bug.
- **The rise-then-pullback condition can be expressed** with the F204 market expression language, e.g.
  `max(close,20) > 1.3*min(close,40)[20] and close < 0.85*max(close,20) and ta.rsi14 < 30` (adjusted basis).
  With RSI < 50 instead of < 30 it returns 4 shares that day (فسوژ, شتوکا, ولکار, آباد), so the shape works.

## Proposed fix

- **F1 bare oversold/overbought.** `BareRsi` also accepts «RSI اشباع فروش/خرید» (and «RSI روزانه/هفتگی …»), and a
  message that is only «اشباع فروش» / «اشباع خرید» (optionally «سهام/نمادهای …» already works). Goes to the technical
  screen, 2 credits, empty list free (unchanged billing).
- **F2 never drop a condition.** After `TryMatch` reads its conditions, check the rest of the message for market
  condition words it did not read (رشد, اصلاح, ریزش, افت, سقف, کف, حجم, ارزش معاملات, درصد, روز پیاپی …, the list
  `MarketScreenPhrasing.MarketTerms` plus «اصلاح», «رشد شارپ/تند», «پولبک»). If any remain, the fast path steps
  aside and the message goes to the stock screener's expression parser (F204 phase 4, already live), which can read
  RSI (`ta.rsi14`) and window conditions together. If the expression parser cannot read it either, the answer says
  which part it could not read instead of answering a narrower question.
- **F3 vague words get stated defaults.** For «رشد شارپ/تند» and «اصلاح» the parser prompt gets one fixed reading
  (OQ below), and the answer lists the reading in plain Persian under the count («رشد دست‌کم ۳۰٪ در ۴۰ روز تا سقف
  ۲۰ روز اخیر»، «اکنون دست‌کم ۱۵٪ زیر آن سقف»، «RSI روزانه زیر ۳۰»), so the user can ask again with other numbers.
- **F4 empty oversold list says why.** When an RSI-below list is empty, add one line with the lowest RSI of the day
  («پایین‌ترین RSI روزانه امروز: ولکار ۴۲٫۳»), so 0 does not look like a fault. No extra credit.
- **F5 indicator names are never symbols.** Symbol resolution treats RSI/MACD/MFI/ATR/«اشباع» as technical words: a
  message with one of them and no real symbol is not answered with «نماد … را پیدا نکردم».

## Open questions (OQ-592..594, answered at Gate A)

- OQ-A default reading of «رشد شارپ … اصلاح»: rise ≥ 30% (low of days 21–60 back → high of last 20 days) and close
  now ≥ 15% below that high. Recommended as written; alternatives: 20%/10%.
- OQ-A2 credits when the expression parser takes the question: unchanged MarketScreen billing (2 credits, empty free).
- OQ-A3 F4 extra line: shown on web and Telegram. Recommended yes.

## Alternatives considered

- A new deterministic engine condition «PullbackAfterRally» in the F199 screen: faster and fully predictable, but a new
  condition kind, new Persian rules and tests for one phrasing; the expression parser already covers it and any other
  extra condition. Kept as a later option if the parser's readings vary.
- Only telling the user «this part is not supported»: honest but useless when the data can answer it.

## Tests

- Unit: `TechnicalScreenIntentRules` — «Rsi اشباع فروش», «RSI هفتگی اشباع خرید», «اشباع فروش» match; the owner's
  second message does not match (leftover rise/pullback words); existing phrasings unchanged.
- Routing: the second message reaches `stock_screening` with expressions on; F5 «rsi» not a symbol.
- Composer: empty RSI list line; reading lines for the default rise/pullback.
- Live eval set (`tests/fixtures/chat-screener-eval/questions.json`): add both owner messages.
