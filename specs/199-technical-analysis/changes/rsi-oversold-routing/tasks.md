# Tasks: RSI oversold questions in chat (BUG-167)

Status: Gate A: Approved by Kamran on 2026-12-16 — plan proposed, Gate B not approved

## Feature Folder

`199-technical-analysis/changes/rsi-oversold-routing`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On done: 199 phase 1 and 204 phase 4 are live in prod (v2.x).
- [x] Read `user-story.md`, the design proposal and the referenced code.
- [x] No open question blocks this spec (OQ-592..594 answered at Gate A).

## Implementation Tasks

### 1. Rules (F1, F2) — `TechnicalScreenIntentRules`

- [ ] 1.1 `BareRsi` also accepts «اشباع فروش/خرید» after the RSI word (with optional «روزانه/هفتگی»); a message made only of «اشباع فروش/خرید» (+ optional timeframe, «سهام/نمادهای» already works) matches too.
- [ ] 1.2 Unread-condition check: after the conditions are read, remove the read spans and known filler words; if the rest still holds a market-condition word (`MarketScreenPhrasing.MarketTerms` + «اصلاح», «پولبک», «رشد شارپ/تند/شدید/قوی», «رشد کرده», «بالا رفته», «ریخته») `TryMatch` returns null. Exposed as `UnreadMarketPart(message)` for the reply in 1.3.
- [ ] 1.3 `TechnicalScreenCapabilityExecutor`: when called for such a message (expressions off), reply «بخش «…» را نخواندم» with examples instead of the narrowed list (new reason code `technical_screen_unread_condition`).
- [ ] 1.4 `MarketScreenPhrasing.MarketTerms`: add «اصلاح», «پولبک», «رشد شارپ», «اشباع فروش», «اشباع خرید» so AC-2 reaches `stock_screening`.

### 2. Parser reading (F3) — `MarketExpressionPromptGuide`

- [ ] 2.1 Add a "fixed readings" block: «رشد شارپ/تند… سپس اصلاح» → `max(close,20) > 1.3*min(close,40)[20] and close < 0.85*max(close,20)`; «اشباع فروش» → `ta.rsi14 < 30`, «اشباع خرید» → `ta.rsi14 > 70`. These are exceptions to "never invent a threshold"; one owner of the numbers: constants in a small `MarketExpressionReadings` class used by the guide and the composer.
- [ ] 2.2 `MarketScreenTextComposer`: when the expression contains a fixed reading, print its Persian line («رشد دست‌کم ۳۰٪ تا سقف ۲۰ روز اخیر»، «اکنون دست‌کم ۱۵٪ زیر آن سقف») instead of the raw sub-expression.

### 3. Empty list line (F4)

- [ ] 3.1 `TechnicalScreenQuery`: for a Ready result with 0 rows and an RSI-below condition, compute the lowest daily RSI among evaluated snapshots of the as-of day (`LowestRsi` symbol + value on `TechnicalScreenResult`), from the data already loaded (no new query).
- [ ] 3.2 `TechnicalScreenCard` / `TechnicalScreenTextComposer` / web card / Telegram text: one line «پایین‌ترین RSI روزانهٔ این روز: ولکار با ۴۲٫۳».

### 4. Indicator words are not symbols (F5)

- [ ] 4.1 At the point where a symbol mention becomes `entity_not_found` (`CanonicalQueryEntityContracts`), a mention that `TechnicalScreenIntentRules.IsTechnicalTerm` recognises is dropped as a symbol; with no other symbol the turn gets the technical screen's not-understood reply with examples (no LLM agent, no 26 s wait).

### 5. Docs and eval

- [ ] 5.1 `tests/fixtures/chat-screener-eval/questions.json`: both owner messages with expected route / expression.
- [ ] 5.2 `docs/technical-analysis.md` (phrasings) and `docs/sapio-data-tools-mcp.md` (fixed readings) updated; `specs/bugs.md` BUG-167 status.
- [ ] 5.3 `CHANGELOG.md` `[Unreleased]` Fixed line (Persian).

## Tests

- [ ] Unit: rules (AC-1, AC-2, AC-7 unchanged phrasings), unread part, prompt guide block, composer reading lines, lowest-RSI line, F5 routing.
- [ ] Integration: technical screen empty with lowest RSI on a seeded day.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md` (known: 2 Renderer089, 2 Feature141DeveloperUat).
- [ ] Frontend `npm run lint`, `npm run test`, `npm run build` green if the web card changes.
- [ ] Acceptance criteria in `user-story.md` all checked (AC-4/AC-5 live after release with the owner).
- [ ] Reference docs updated; CHANGELOG line.
