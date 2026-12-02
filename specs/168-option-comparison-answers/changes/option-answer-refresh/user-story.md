# User Story: Refresh of option answer cards without a charge

## Feature Folder

`168-option-comparison-answers/changes/option-answer-refresh`

## Layers / Area

Layers: backend, frontend
Area: AI, FinancialData, Conversations

## Priority

P2

## Complexity

M

## Depends On

168-option-comparison-answers, 170-option-contract-analytics, 171-option-scenarios, 172-option-screening-and-iv-history. All four are
released; their `tasks.md` still have open rows (owner checks and deferred items). See `tasks.md`, "Before Starting".

## References

- `design-proposal.md` in this folder (approved at Gate A on 2026-12-02); OQ-296 to OQ-299 (answered)
- 168 `user-story.md`; 168 `changes/option-card-no-sideways-scroll`, `changes/option-volume-columns`
- `docs/domain-glossary.md`: "Option Market (Feature 167)", option comparison, fill price
- Code: `AiFacadeController` (`api/ai/v1`, `conversations/{conversationId}/messages`), `IConversationRepository`, `IMessageRepository`,
  `AssistantMessagePayload`, `OptionComparisonContracts.cs`, `OptionComparisonPolicy.cs`, `OptionAnalyticsContracts.cs`,
  `OptionScreenUseCase.cs`, `OptionScreen.cs` (`OptionScreenRequestValues`, `OptionScreenCriteria.TryCreate`),
  `OptionScenarioContracts.cs`, `OptionAnswersOptions`, `AiFacadeContracts.cs` (capability availability),
  `message-list.tsx`, `option-comparison-card.tsx`, `option-analytics-card.tsx`, `option-screen-card.tsx`, `option-scenario-card.tsx`,
  `lib/chat.functions.ts`, `lib/chat/option-comparison.ts`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a user who asked about the options of a symbol,
I want to bring the card of that answer up to date with one button and without paying again,
so that I can follow the same table during the session.

## Business Context

An option card shows the figures of the moment it was answered. During the session the order book changes every minute, and the only
way to see it is to ask again for one credit. The owner wants the table to be refreshable without a charge (request of 2026-12-02).

## Scope

- A read that returns the saved option answer of one message computed from the data stored now.
- A «به‌روزرسانی» button on the option cards of the web chat and `/m`.
- Delivery in three steps (OQ-296): (1) comparison; (2) contract analysis, volatility, screen; (3) scenario.

## Out Of Scope

- Telegram and the Android app. Automatic refresh. Saving refreshed figures into the conversation.
- Changing the question from the card. The practice page. Cards that are not option cards.
- Any change to what an option answer costs.

## Functional Requirements

1. **Read.** `GET api/ai/v1/conversations/{conversationId}/messages/{messageId}/option-refresh` returns the option payload of that
   message, in its current version, computed by the existing use case from stored data.
2. **No side effect.** The read writes no message, no usage row and no credit hold, calls no model and no market data provider, and
   leaves the saved message unchanged.
3. **Owner only.** Conversation, tenant and actor are checked as in `Messages`; the message must belong to that conversation and be an
   assistant message. Anything else is 404.
4. **Rebuild rules** (one place, in Application):
   - comparison: `UnderlyingSymbol`, `RequestedView`, `QuantityInContracts`; the contract of the row with `IsRequestedContract`; the
     expiry from `RequestedExpiryDate`, and for a payload below version 3, the single shown expiry when `AvailableExpiryDates` lists
     more than one;
   - contract analysis: `ContractSymbol`, `Quantity`; volatility: `UnderlyingSymbol`;
   - screen: `UnderlyingSymbol`, `Filters`, `SortKey`, `SortDirection`, `Limit`, through `OptionScreenRequestValues` and
     `OptionScreenCriteria.TryCreate`;
   - scenario (step 3): contract, stance, quantity, `EntryPrice` only when `EntryPriceSource` is `user`, `RequestedDays`,
     `RequestedVolatilityShifts`, and `RequestedTargetPrices` when present, else `RequestedMoves`.
5. **Payload.** `OptionComparison` gets the optional `RequestedExpiryDate` (version 3), set whenever the query named an expiry. Step 3
   adds the optional `RequestedTargetPrices` to `OptionScenarioAnalysis` (`OptionAnalytics` version 5). Saved answers stay readable.
6. **Outcomes.** 200 with the payload; 404 (requirement 3); 409 with a code: `no_option_answer` (the message has no option payload or
   its question cannot be rebuilt), `no_option_contracts`, `expiry_not_listed`, `no_underlying_price`; 503 when refresh or the card's
   own capability is switched off; 429 from the existing rate limit.
7. **Switch.** `OptionAnswers:RefreshEnabled` (default true) and `OptionAnswers:RefreshMinimumGapSeconds` (default 15, 5 to 300), both
   sent to the client with the capability availability.
8. **Button.** In the card header beside the price of the underlying, with «داده: <date and time>» next to it and the hint
   «به‌روزرسانی اعتباری کم نمی‌کند.» It is absent in read-only views and while refresh is off.
9. **While loading** the card keeps its figures; the button is busy and not pressable. One request at a time; after an answer the
   button stays unavailable for the gap of requirement 7. The client stops waiting after 10 seconds.
10. **After the answer** the card shows the new payload. The chosen view, expiry and «نمایش بدون سفارش‌ها» stay; an expiry that is gone
    falls back as on first render. One status line:
    - same data time as before: «دادهٔ تازه‌تری ثبت نشده است.»
    - failure, timeout, 503: «به‌روزرسانی انجام نشد؛ داده‌های قبلی نمایش داده می‌شود.»
    - 429: «کمی بعد دوباره امتحان کنید.»
    - `expiry_not_listed`: «این سررسید دیگر در فهرست نیست.»; `no_option_contracts`: «برای این نماد دیگر قرارداد فعالی فهرست نیست.»
    The figures before the request stay on every outcome but success.
11. **Lifetime.** The refreshed payload lives in the page, per message, until the page is reloaded or the user signs out (OQ-297).
12. **Wording.** The new strings join the wording list of the card; none contains «بهترین», «مناسب», «پیشنهاد» or «فرصت».
    «به‌روزرسانی» is spelled as in the rest of the product.

## Data / Schema

Reads `Messages` (one row by id and conversation) and the tables the option use cases already read. No migration.

## API (if any)

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| GET | `api/ai/v1/conversations/{conversationId}/messages/{messageId}/option-refresh` | none | `{ optionComparison?, optionAnalytics? }` | Not charged; outcomes in requirement 6 |
| GET | `api/ai/v1/capabilities/availability` | none | two more members: `optionAnswerRefresh`, `optionAnswerRefreshGapSeconds` | Absent on an older API means no button |
| GET | `api/v1/market/options/comparison` | unchanged | one more optional member, version 3 | |

## AI Query Path (if any)

Unchanged. The refresh is not a turn: no dialogue gate, no routing, no prompt, no billing status.

## UI (if any)

`option-comparison-card.tsx` (step 1), `option-analytics-card.tsx` and `option-screen-card.tsx` (step 2), `option-scenario-card.tsx`
(step 3); a shared refresh control and hook. Desktop chat and `/m` (compact density). RTL; touch target of at least 44 px on phones.

## Non-Functional Requirements

- Authorization as in requirement 3; the existing `AuthenticatedActor` rate limit applies.
- Cost: one message read by key plus the use case of the card. Measured on PostgreSQL with 200 contracts: under 100 ms on the server.
- Cancellation flows from the request to every query. No retry on the server or the client.
- One structured log line per refresh: card kind, outcome, duration; no figures and no question text.
- The read is safe to repeat.

## Acceptance Criteria

- [x] AC-01: after a refresh the credit balance, the usage rows and the messages of the conversation are what they were before.
- [x] AC-02: with a newer stored order book the comparison card shows the new prices, measures, highlights, underlying price and
  data time.
- [x] AC-03: with the same data the card says «دادهٔ تازه‌تری ثبت نشده است.» and keeps its figures.
- [x] AC-04: an answer asked for one expiry, for one contract or for several contracts is refreshed for the same expiry, mark and
  quantity; saved version 1 and version 2 answers too.
- [x] AC-05: failure, timeout, 429 and 503 keep the shown figures and show the line of requirement 10.
- [x] AC-06: a message of another user or tenant, a user message and an unknown id are 404; a message without an option payload is
  409 `no_option_answer`.
- [x] AC-07: read-only views and a switched-off refresh show no button; an older API without the availability members shows none.
- [x] AC-08: view tab, expiry tab and «نمایش بدون سفارش‌ها» survive a refresh; a vanished expiry falls back.
- [x] AC-09: 320, 360, 390, 412, 640, 768, 1024, 1366 and 1440 px, both themes, table and contract-card layouts: no sideways scroll;
  the button is reachable by keyboard, has a name for screen readers and announces its result. Checked for the comparison card
  (`npm run test:option-answer-refresh-browser`, 42 cases); the announcement is a `role="status"` line, not heard on a screen reader.
- [x] AC-10: the button cannot be pressed again before the gap has passed, and two presses send one request.
- [x] AC-11: the use case has no billing, model or provider dependency (architecture test or constructor check).
- [ ] AC-12 (step 2): contract analysis, volatility and screen cards refresh; every screen filter field survives the rebuild.
- [ ] AC-13 (step 3): a scenario asked with a target price keeps that price after a refresh; one asked with a user entry price keeps it.
- [ ] AC-14 (owner): during the session a refreshed card and the source site agree at the same time.

## Assumptions

- The option reads stay uncharged (`MarketOptionsController` documents them so).
- `OptionOrderBookIntervalSeconds` on production is near its default of 60 s; the gap of 15 s does not depend on it.
- A scenario saved before step 3 that was asked with a target price cannot be told from one asked with a change; it is refreshed with
  the saved changes, and this is stated in the step's result.
