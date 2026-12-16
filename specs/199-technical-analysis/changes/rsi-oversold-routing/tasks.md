# Tasks: RSI oversold questions in chat (BUG-167)

Status: Gate A: Approved by Kamran on 2026-12-16; Gate B: Approved by Kamran on 2026-12-16 (card, 21:34 UTC)

## Feature Folder

`199-technical-analysis/changes/rsi-oversold-routing`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On done: 199 phase 1 and 204 phase 4 are live in prod (v2.x).
- [x] Read `user-story.md`, the design proposal and the referenced code.
- [x] No open question blocks this spec (OQ-592..594 answered at Gate A).

## Implementation Tasks

### 1. Rules (F1, F2) — `TechnicalScreenIntentRules`

- [x] 1.1 `BareRsi` also accepts «اشباع فروش/خرید» after the RSI word (with optional «روزانه/هفتگی»); a message made only of «اشباع فروش/خرید» (+ optional timeframe, «سهام/نمادهای» already works) matches too.
- [x] 1.2 Unread-condition check: after the conditions are read, remove the read spans and known filler words; if the rest still holds a market-condition word (`MarketScreenPhrasing.MarketTerms` + «اصلاح», «پولبک», «رشد شارپ/تند/شدید/قوی», «رشد کرده», «بالا رفته», «ریخته») `TryMatch` returns null. Exposed as `UnreadMarketPart(message)` for the reply in 1.3.
- [x] 1.3 `TechnicalScreenCapabilityExecutor`: when called for such a message (expressions off), reply «بخش «…» را نخواندم» with examples instead of the narrowed list (new reason code `technical_screen_unread_condition`).
- [x] 1.4 `MarketScreenPhrasing.MarketTerms`: add «اصلاح», «پولبک», «رشد شارپ», «اشباع فروش», «اشباع خرید» so AC-2 reaches `stock_screening`.

### 2. Parser reading (F3) — `MarketExpressionPromptGuide`

- [x] 2.1 Add a "fixed readings" block: «رشد شارپ/تند… سپس اصلاح» → `max(close,20) > 1.3*min(close,40)[20] and close < 0.85*max(close,20)`; «اشباع فروش» → `ta.rsi14 < 30`, «اشباع خرید» → `ta.rsi14 > 70`. These are exceptions to "never invent a threshold"; one owner of the numbers: constants in a small `MarketExpressionReadings` class used by the guide and the composer.
- [x] 2.2 `MarketScreenTextComposer`: when the expression contains a fixed reading, print its Persian line («رشد دست‌کم ۳۰٪ تا سقف ۲۰ روز اخیر»، «اکنون دست‌کم ۱۵٪ زیر آن سقف») instead of the raw sub-expression.

### 3. Empty list line (F4)

- [x] 3.1 `TechnicalScreenQuery`: for a Ready result with 0 rows and an RSI-below condition, compute the lowest daily RSI among evaluated snapshots of the as-of day (`LowestRsi` symbol + value on `TechnicalScreenResult`), from the data already loaded (no new query).
- [x] 3.2 `TechnicalScreenCard` / `TechnicalScreenTextComposer` / web card / Telegram text: one line «پایین‌ترین RSI روزانهٔ این روز: ولکار با ۴۲٫۳».

### 4. Indicator words are not symbols (F5)

- [x] 4.1 A message made only of indicator words (`TechnicalScreenIntentRules.IsIndicatorOnly`: RSI/MACD/MFI/ATR/«اشباع» + timeframe/filler words) is taken by the technical screen gate before symbol resolution, so it never reaches `entity_not_found`; the screen answers it or gives its not-understood reply with examples. Deviation: done at the gate, not inside `CanonicalQueryEntityContracts`, because a message with any other word may still name a real symbol («RSI فولاد»).

### 5. Docs and eval

- [x] 5.1 `tests/fixtures/chat-screener-eval/questions.json`: both owner messages with expected route / expression.
- [x] 5.2 `docs/technical-analysis.md` (phrasings) and `docs/sapio-data-tools-mcp.md` (fixed readings) updated; `specs/bugs.md` BUG-167 status.
- [x] 5.3 `CHANGELOG.md` `[Unreleased]` Fixed line (Persian).

## Tests

- [x] Unit: rules (AC-1, AC-2, AC-7 unchanged phrasings), unread part, prompt guide block, composer reading lines, lowest-RSI line, F5 routing.
- [x] Integration: technical screen empty with lowest RSI on a seeded day (unit test over the fake reader; no DB query changed).

## Definition Of Done

- [x] `dotnet test` unit suite Release: 9486/9490, the 4 failures are the known Renderer089 (2) + Feature141DeveloperUat (2), also red on develop.
- [x] Frontend: eslint on touched files clean, card test 8/8, changelog test green; `tsc` 39 errors before and after (pre-existing); fa-terminology test red on develop too (not touched).
- [~] Acceptance criteria in `user-story.md` all checked (AC-4 live parse after release).
- [x] Reference docs updated; CHANGELOG line.

## Notes

- 1.2: «درصد» is not an unread word when the question has «نزدیک» (near-average rule) or a fundamental part (the scanner reads it).
- 1.4: «اشباع فروش/خرید» are removed before the sales/buying exclusion words are checked.
- 2.1: plan cache tag gets `-r1` (`ChatScreenerOptions.ReadingsVersion`) so plans parsed before the readings are not reused.
