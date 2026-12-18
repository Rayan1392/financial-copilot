# Design Proposal: Trading figures of one symbol in chat (BUG-172)

Status: Approved at Gate A by Kamran on 2026-12-18 (decision card, 15:42 UTC): option «پاسخ تک‌نماد با موتور فیلتر، ۱ اعتبار».

Superseded 2026-12-18: owner rejected the fixed-rule approach; see `../llm-first-market-questions/design-proposal.md`.

## Problem

The owner asked on prod (2026-12-18):

- «میانگین حجم معاملات 30 روز اخیر اخابر چقدر بوده؟»
- «ارزش معاملات اخابر؟» (three times)

Each answer was «معیار «…» را نمی‌شناسم؛ مثلاً قیمت، P/E یا ارزش بازار را بپرسید».

## Cause

One named symbol plus a metric word goes to `symbol_lookup` (`LlmSymbolLookupParser`). That parser resolves the metric
word only in the metric alias catalog (`IMetricAliasResolver`), and the catalog has no trading metric: no volume, traded
value, number of trades or average over a window. The text comes from `MetricClarificationText.NotRecognized`.

The Feature 204 Market Filter Expression has these fields (`volume`, `value`, `trades`) and window functions (`avg`,
`sum`, `max`, `min`, `median`), but chat uses them only for whole-market screens (`stock_screening`). Nothing answers
them for one symbol.

## Decision (Gate A)

A new, gate-routed single-symbol answer «آمار معاملات نماد» (`symbol_trading_stats`) built on the same daily bars as
the filter engine (`IMarketDataReader`, Feature 204). It costs 1 credit and is free when there is no data. A deterministic
rule picks the question before `symbol_lookup`, so no model call is needed.

## Alternatives rejected

- Add trading metrics to the alias catalog and `symbol_lookup`: that route reads `DerivedMetrics` (period values). It
  has no window functions and no daily bars.
- Send the question to the screener with a one-symbol universe: the screener answers yes/no on a condition, not a number.
- Only a better refusal message (option 3 on the card): not chosen.
