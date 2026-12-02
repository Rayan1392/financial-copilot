# Refresh of option answer cards without a charge

Status: Gate A: Approved by the owner on 2026-12-02 («گیت A و B مورد تایید است»), with the proposals of OQ-296 to OQ-299

## Feature Folder   `168-option-comparison-answers/changes/option-answer-refresh`
## Layers / Area    backend, frontend · AI, FinancialData, Conversations
## Priority         P2
## Complexity       M
## Depends On       168-option-comparison-answers (released); 170, 171, 172 for their cards (released)
## References       168 `user-story.md`, 170/171/172 `user-story.md`, `docs/domain-glossary.md` ("Option Market"), `specs/POLICY-V1-FREEZE.md`

Drafted 2026-12-02.

## Request

Owner, 2026-12-02, with a screenshot of the call comparison card of اخابر: «در جداول مربوط به اختیارها امکان رفرش گذاشته بشه
بدون اینکه اعتباری از کاربر کسر بشه اطلاعات بروز بشه.»

## 1. Findings

1. An option card shows the figures saved with the message (`AssistantMessagePayload.OptionComparison` / `.OptionAnalytics`). It
   never loads again. To see newer figures the user must ask again, which costs one credit (`OptionComparisonBillingPolicy`, OQ-173).
2. The same figures can already be read without a charge: `MarketOptionsController` serves `comparison`,
   `contracts/{symbol}/analytics`, `volatility`, `scenarios` and `screener` from stored data, for any signed-in user. The web client
   calls none of them today (only `underlyings`).
3. These reads never call the market data provider. The worker stores the option order book at most every
   `TsetmcPolling:OptionOrderBookIntervalSeconds` (code default 60 s; the production value is in the server `.env`, not checked) and
   only inside the session, plus one read after the close. A refresh more often than that returns the same data.
4. A saved answer does not carry the whole question:
   - comparison: underlying, view and quantity are there; a named contract is the row with `isRequestedContract`; an asked expiry
     is not stored as such (it shows as one expiry while `availableExpiryDates` lists more);
   - contract analysis: contract and quantity; volatility: underlying; screen: filters, sort, limit and underlying are there;
   - scenario: `OptionScenarioQuery.TargetPrices` («اگر به ۳۰۰۰ برسد») is turned into changes against the price of that moment and
     only the changes are saved. Asked again from the saved answer, the target would move with the price.
5. The practice page (Feature 174) already loads its chain on its own and is open to all users, so a live option table without a
   charge exists in the product.
6. `RateLimitPolicies.AuthenticatedActor` is one fixed window per user (default 60 requests per 60 s) shared by all API calls of that
   user, chat included.
7. `message-list.tsx` renders the cards with a `readOnly` mode (admin conversation logs and other views of someone else's answer).
8. Telegram gets the text of the same answer (`TelegramAssistantResponseRenderer`); the Android app (Feature 176) is native.

## 2. Proposed design

### D1. One read on the server: "this answer, with current data"

A new read next to the conversation messages API: for one assistant message of the caller, return the same kind of payload computed
from the data stored now. The exact route is a planning item.

- The server reads the saved payload of that message, rebuilds the question from it (D2), runs the existing use case
  (`IOptionComparisonUseCase`, `IOptionContractAnalyticsUseCase`, `IUnderlyingVolatilityUseCase`, `IOptionScreenerUseCase`,
  `IOptionScenarioUseCase`) and returns the payload in its current version.
- It writes nothing: no message, no usage row, no credit hold. It calls no model and no provider. It is not an assistant turn and
  does not appear in the conversation.
- Only the owner of the conversation can call it (tenant, actor, conversation and message are checked together; anything else is 404).
- Outcomes are typed: refreshed; no option payload in the message; underlying no longer has listed contracts; asked expiry no longer
  listed; no underlying price; switched off. None is charged.

### D2. Rebuilding the question (one owner, in Application)

| Card | Rebuilt from the saved answer |
|---|---|
| Comparison (168) | underlying, requested view, quantity, the marked contract; the asked expiry from a new optional member `requestedExpiryDate` (payload version 3). For answers saved before: one shown expiry while more are listed means that expiry was asked. |
| Contract analysis (170) | contract, quantity |
| Volatility (170) | underlying |
| Screen (172) | underlying, filters, sort, direction, limit |
| Scenario (171) | contract, position, quantity, the entry price only when the user gave it, the asked days and volatility shifts. Target prices need a new optional member; see delivery step 3. |

The clients send only the message identity. They do not rebuild anything, so web, `/m` and later clients cannot disagree.

### D3. Card

- A «به‌روزرسانی» button in the card header, beside the price of the underlying, with the time of the data next to it
  («داده: ۱۴۰۵/۰۹/۱۱ ۱۲:۲۴»). Its hint says «به‌روزرسانی اعتباری کم نمی‌کند.»
- While loading the card keeps its figures and the button is busy. On success the card shows the new payload; the chosen view tab,
  expiry tab and «نمایش بدون سفارش‌ها» stay as the user left them (an expiry that is gone falls back to the nearest).
- The answer tells what happened, in one line under the header:
  - newer data: no extra line, the data time changes;
  - same data time: «دادهٔ تازه‌تری ثبت نشده است.»
  - failure or timeout: «به‌روزرسانی انجام نشد؛ داده‌های قبلی نمایش داده می‌شود.»
  - too many requests: «کمی بعد دوباره امتحان کنید.»
  - expiry or contracts gone: «این سررسید دیگر در فهرست نیست.» / «برای این نماد دیگر قرارداد فعالی فهرست نیست.»
- The button is not shown in `readOnly` views or while refresh is switched off (D5).
- The refreshed figures live in the page for the session, per message (OQ-297). The saved message, its text (copy, Telegram,
  history) and the admin conversation log stay what was answered and charged.
- Phone layout (`/m`, compact density): same button, touch target of at least 44 px, no sideways scroll (168 change
  `option-card-no-sideways-scroll` stays true).

### D4. Limits

- The client leaves at least `RefreshMinimumGapSeconds` (proposed 15) between two refreshes of one card and sends one request at a time.
- The server keeps the shared per-user rate limit (finding 6) and answers 429 beyond it; the client does not retry on its own.
- The request has a client timeout (proposed 10 s); the server read is bounded by the existing queries of each use case.

### D5. Switch and observability

- `OptionAnswers:RefreshEnabled`, on by default, as a stop switch; sent to the client with the capability availability. A card is
  refreshable only while its own capability is available.
- One structured log line and counters per refresh: card kind, outcome, duration. No symbol-level user data beyond what the
  market endpoints log today.

## 3. Out of scope

- Telegram answers (OQ-299) and the Android app.
- Automatic refresh (OQ-298).
- Changing the question from the card (other quantity, other underlying).
- The practice page, valuation gauge cards and every non-option card.
- Any change to what an option answer costs.

## 4. Alternatives considered

- **The client calls the existing market endpoints.** Smallest backend change. Declined as the recommendation: every client would
  rebuild the question itself (screen filters back to query parameters, the expiry rule, target prices), and the free read would not
  be tied to an answer of the user.
- **Save the refreshed payload into the message.** A reload would show the newest figures, but the saved text and the charged answer
  would no longer match the card, and the admin log would show figures the user was not answered with. Left to OQ-297.
- **Ask again without a charge (a free assistant turn).** Adds a turn to the conversation for every refresh and goes through the
  dialogue gate again.
- **Poll automatically.** Most load for the least certain benefit; data changes once a minute at most. Left to OQ-298.

## 5. Risks

| Risk | Mitigation |
|---|---|
| One credit buys a table that can be refreshed all day | The owner's stated intent; bound to the user's own answers, the gap of D4 and the rate limit; the practice page already shows a live chain |
| Refresh taps use the user's shared request budget and block their own chat for the rest of the minute | Client gap of D4; one request at a time; no automatic retry |
| The user takes old figures for current ones after a reload | Data time beside the button on every card |
| Follow-up questions and the copied text use the saved figures, not the refreshed ones | Stated here; the data time shows which is which |
| An answer saved in an older payload version gets today's columns after a refresh | Accepted; covered by a test with version 1 and 2 fixtures |
| Scenario target prices move with the price | Scenario is the last step and waits for its payload member |
| Load from many users on one underlying | Reads are indexed and already public; counters of D5; a short server cache can be added if the counters ask for it |

## 6. Assumptions and open questions

- A-01: the endpoints in finding 2 stay uncharged; this change adds no charge anywhere.
- A-02: `IMessageRepository` can serve one message of a conversation with its payload for the owner; to be confirmed at planning.
- A-03: 15 s gap and 10 s timeout are proposals; both are configuration.
- OQ-296 (answered 2026-12-02, proposal): comparison; then contract analysis, volatility and screen; then scenario.
- OQ-297 (answered 2026-12-02, proposal): the refreshed figures stay in the open page only.
- OQ-298 (answered 2026-12-02, proposal): button only.
- OQ-299 (answered 2026-12-02, proposal): no Telegram in this change.

## 7. Acceptance criteria (draft)

- AC-01: after a refresh the credit balance, the usage rows and the conversation's messages are unchanged.
- AC-02: with a newer stored order book, the comparison card shows the new prices, measures, highlights, underlying price and data time.
- AC-03: with no newer data the card says so and keeps its figures.
- AC-04: an answer asked for one expiry, one contract or several contracts is refreshed for the same expiry, mark and quantity.
- AC-05: a failed, timed-out or limited refresh keeps the shown figures and says what happened; nothing is lost.
- AC-06: a message of another user or tenant is 404; a message without an option payload is refused.
- AC-07: `readOnly` views and a switched-off refresh show no button.
- AC-08: tabs and the «بدون سفارش» choice survive a refresh; a vanished expiry falls back.
- AC-09: 320 to 1440 px, both themes, table and contract-card layouts: no sideways scroll, button reachable by keyboard and named for
  screen readers.
- AC-10: version 1 and version 2 saved answers refresh into the current payload.
- AC-11 (owner): during the session, a refreshed card and the source site agree at the same time.

## 8. Delivery after Gate A

1. Comparison card end to end (server read, rebuild rule, payload version 3, button, tests).
2. Contract analysis, volatility and screen cards.
3. Scenario card, with the asked target prices saved in its payload.

Each step is usable on its own. No migration, no provider call, no model call, no prompt change.
