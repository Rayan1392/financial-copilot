# User story: RSI oversold questions in chat (BUG-167)

## Feature Folder   `199-technical-analysis/changes/rsi-oversold-routing`
## Layers / Area    backend · AI, Scanner
## Priority         P1
## Complexity       S
## Depends On       199 phase 1 (technical screen), 204 phase 4 (chat screener expressions)
## References       [design proposal](design-proposal.md), `docs/technical-analysis.md`, `docs/sapio-data-tools-mcp.md`, `src/backend/FinancialCopilot.Application/AI/Orchestration/TechnicalOverview/TechnicalScreenIntentRules.cs`, `src/backend/FinancialCopilot.Application/AI/Orchestration/MarketScreenPhrasing.cs`, `src/backend/FinancialCopilot.Application/Scanner/MarketExpressionPromptGuide.cs`

## Story

As a chat user asking for oversold shares, I want short questions such as «RSI اشباع فروش» to give the technical
list, and longer questions with extra conditions to apply every condition I wrote (or say which one was not read), so
that I never get «نماد rsi پیدا نکردم» or an answer to a narrower question than mine.

## Context

Owner report 2026-12-16 (prod data 1405/09/25); causes and the read-only check that 0 rows was correct are in the
[design proposal](design-proposal.md). Gate A approved 2026-12-16 with the default reading «رشد ≥ ۳۰٪، اکنون ≥ ۱۵٪ زیر سقف».

## Scope

- F1 «RSI اشباع فروش/خرید» (optionally «روزانه/هفتگی») and a message made only of «اشباع فروش/خرید» go to the technical screen.
- F2 a technical-screen phrasing that also holds market-condition words the rules do not read is not answered by the
  F199 rules; it goes to the chat screener expression parser (F204 phase 4).
- F3 the parser gets one fixed reading for «رشد شارپ/تند/شدید/قوی» + «اصلاح/پولبک/ریزش بعد از رشد», and the answer lists the reading.
- F4 an empty list with an RSI-below condition adds one line naming the lowest daily RSI of the day.
- F5 an indicator word (RSI, MACD, MFI, ATR, «اشباع») with no real symbol is never answered «نماد … را پیدا نکردم».

## Out of Scope

- A new F199 engine condition for rally-then-pullback (alternative in the proposal, kept for later).
- Other vague words beyond F3's list.
- Weekly reading of the rise/pullback (daily bars only).

## Acceptance Criteria

- [x] AC-1 «Rsi اشباع فروش», «RSI هفتگی اشباع خرید» and «اشباع فروش» match the technical screen with RSI < 30 / > 70 on the stated timeframe; billing unchanged (2 credits, empty free).
- [x] AC-2 «نمادهایی که بعد رشد شارپ ، اصلاح قیمتی کرده و rsi الان در اشباع فروش هست» does not match the F199 rules and is routed to `stock_screening` with expressions on.
- [x] AC-3 With the switch `ChatScreener:ExpressionsEnabled` off, the AC-2 message gets the technical screen's not-understood reply naming the unread part, not an RSI-only list.
- [~] AC-4 (prompt and eval gold done; live parse checked after release) The parser prompt states the fixed reading; for the AC-2 message the expected expression is `max(close,20) > 1.3*min(close,40)[20] and close < 0.85*max(close,20) and ta.rsi14 < 30` (adjusted basis), recorded in the eval set.
- [x] AC-5 The answer to AC-2 lists the reading in plain Persian (rise ≥ ۳۰٪, now ≥ ۱۵٪ below the 20-day high, RSI below ۳۰).
- [x] AC-6 An empty technical list with an RSI-below condition shows «پایین‌ترین RSI روزانه در این روز: X با Y» on web and Telegram; no extra credit.
- [x] AC-7 «rsi» / «macd» alone or with «اشباع» never produce `entity_not_found`; existing phrasings («RSI زیر ۳۰», «سهم‌های بالای میانگین ۲۰۰ روزه», «RSI فولاد» if it already routes) are unchanged.
- [x] AC-8 Both owner messages are in `tests/fixtures/chat-screener-eval/questions.json`.

## Assumptions

- Owner answers OQ-592 (30% / 15%), OQ-593 (unchanged billing), OQ-594 (F4 line on web and Telegram) as recommended at Gate A.
- 20-day high and the low of days 21–60 back are a fair reading of «بعد رشد … اصلاح»; adjusted prices (chat default, OQ-551).
