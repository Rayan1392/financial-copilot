# Option Comparison Answers (Feature 168)

Assistant answers that compare the listed options of one share: calls bought for exercise, puts
bought for exercise, and calls written against a held share (covered call). The answer compares;
it never names a best position. Spec: `specs/168-option-comparison-answers/`.

Data comes from Feature 167 (`docs/tsetmc-webservice-datasource.md`): stored option contracts,
open interest and the five-level order book. The answer path reads stored data only; it never
calls the provider and makes no model call.

## Questions

Matched by `OptionComparisonIntentRules` in the V2 dialogue gate, before generic symbol routing.

| Wording | View |
|---|---|
| «اختیار خرید اخابر», «اختیار معامله اخابر», «آپشن‌های اخابر», «زنجیره اختیار اخابر» | Call |
| «اختیار فروش اخابر» | Put |
| «کاورد کال اخابر», «فروش اختیار خرید اخابر» | Covered call |
| «اختیار خرید ضمخا9021» (a contract symbol) | The contract's side and expiry, its row marked |

Optional in the question: «۵ قرارداد» (quantity, 1 to 100,000), «سررسید دی» (Jalali month),
«سررسید 1405/09/18», «نزدیک‌ترین سررسید». Defaults: one contract, the three nearest expiries.

Not matched, so they keep their own route: advice wording («بخرم», «توصیه», «سیگنال»,
«پیشنهاد»), analysis requests, alert requests («خبر بده», «هشدار»), several symbols.

## Measures

Per share, with fees, for the requested quantity. Definitions are in
`OptionComparisonPolicy`.

- **Fill price**: volume-weighted price over order-book levels 1 to 5; ask side for a buyer, bid
  side for a writer. A row is `Fillable`, `NotFillable` (orders exist but fewer contracts than
  asked), `NoOrder`, or `ImplausibleOrder` (BUG-137, payload version 4). An order at or above the
  plausibility bound (put: the strike; call: the underlying price, ask and bid alike) is skipped in
  the fill and in the top volume; a row whose only orders are such shows the best of them as its
  price, «قیمت عرضهٔ غیرعادی», and no measures, highlight or implied volatility (the theoretical
  price stays). The scenario entry price (171) applies the same bound.
- The exercise figures assume physical settlement on the holder's request (OQ-237); cash settlement is not modelled.
- **Call**: effective purchase cost = strike × (1 + exercise fee) + fill ask × (1 + trade fee);
  break-even distance from the underlying price; intrinsic value; time value; implied annual rate
  = time value ÷ strike × 365 ÷ days, only for in-the-money calls; simple leverage («اهرم ساده»,
  renamed by Feature 170) = underlying price ÷ fill ask; cash now and cash at expiry. Greeks and
  effective leverage of one contract are in the Feature 170 answer (`docs/option-contract-analytics.md`).
- **Put**: effective sale price = strike × (1 − exercise fee − transfer tax) − fill ask × (1 +
  trade fee); distance from the underlying price; protection cost.
- **Covered call**: premium income = fill bid × (1 − trade fee); yield if exercised and if not
  exercised, also annualized; downside cushion.
- **Annualized figures** appear only with at least `AnnualizationFloorDays` (3) days to expiry.
- **Highlights**, only when two or more rows are fillable: lowest effective purchase cost and
  lowest implied annual rate (calls), highest effective sale price (puts), highest annualized yield
  if exercised (covered call). Ties go to the larger fillable volume, then the symbol.
- **Theoretical price and implied volatility**: Black–Scholes (European, no dividends) from the
  shared pricing kernel (`Domain/Financial/Options/Pricing`, Feature 169) with the risk-free rate
  and the underlying's historical volatility (daily log returns over `VolatilityWindowDays`,
  annualized with `TradingDaysPerYear`). Absent when no rate is known, fewer than 20 returns
  exist, or expiry is today. When the fill price sits at or below the no-arbitrage floor, implied
  volatility is shown as the solver's lower bound (1%) instead of an arbitrary figure (Feature 169).
- **Risk-free rate** (Feature 169): the governed rate in force on the underlying's trading date,
  from the `RiskFreeRates` history (seeded 0.415 from 2026-11-28; an administrator appends a new
  row with `PUT /api/v1/admin/options/risk-free-rate`). `RiskFreeAnnualRate` is used only when the
  history has no rate for that date.
- **Historical volatility closes** (Feature 169 stage 2, OQ-199) are the shared adjusted closes
  (`IAdjustedPriceService`) as of the underlying's trading date, so a capital increase or dividend
  inside the window does not inflate the figure. An event TSETMC has not listed yet is covered by a
  provisional factor for up to 10 trading days.

## Fees

Source named by the owner (OQ-172): optionbaaz.ir, «کارمزد معاملات اختیار معامله», updated
1405/07/14. A secondary source; it gives no caps or minimums.

| Fee | Default | Base | Paid by |
|---|---|---|---|
| Trade | 0.00103 | premium | each side of every option trade (0.103% since BUG-137, owner's fee file; IFB buy 0.102% not applied, no market flag) |
| Exercise | 0.0005 | strike | both sides of an exercised contract |
| Transfer tax | 0.005 | strike | the side delivering a share at exercise; none for fund units |

The underlying is a fund unit when its ISIN starts with `IRT`, a share when it starts with `IRO`
(OQ-177); anything else is treated as a share and the answer says so.

## Freshness

Measures that need the order book are computed only when the last successful order-book sync is
not older than the trading session of the underlying's latest quote. Otherwise rows carry the last
trade price and open interest only and the answer is marked "order book not current".

## Refresh of a saved answer (change `option-answer-refresh`, not charged)

A saved answer shows the figures of the moment it was given. In the viewer's own conversation the
card has a «به‌روزرسانی» button that asks the server for the same answer with the data stored now.

- **Read**: `GET /api/ai/v1/conversations/{conversationId}/messages/{messageId}/option-refresh`
  (`OptionAnswerRefreshController`, `OptionAnswerRefreshUseCase`). The server rebuilds the question
  from the saved payload (`OptionAnswerRefreshRequest`: underlying, view, quantity, the marked
  contract, and the asked expiry from `RequestedExpiryDate`, payload version 3) and runs
  `IOptionComparisonUseCase`. Since step 2 it also rebuilds a contract analysis (contract and
  quantity), a volatility answer (underlying) and a screen (underlying, every filter as applied,
  sort key unless it was the default, direction and size, checked again by
  `OptionScreenCriteria.TryCreate`) and runs the Feature 170 and 172 use cases. Since step 3 it
  rebuilds a scenario too (contract, stance, quantity, the entry price only when the person gave it,
  the asked changes, target prices, days and volatility shifts) and runs the Feature 171 use case;
  an entry price that came from the market is taken from the order book again. Clients send only
  the identity of the message.
- **Scenario target prices**: payload version 5 keeps the target prices of a scenario as asked
  (`RequestedTargetPrices`, «اگر به ۳۰۰۰ برسد»); a refresh asks for the same prices, not the change
  they were against the share price of that moment. A scenario saved before version 5 kept only
  that change, so its refresh asks for the same change from the new price.
- **No side effect**: no message, usage row or credit hold is written; no model or market data
  provider is called; the saved message stays as it was answered. It is not an assistant turn.
- **Owner only**: tenant, actor and conversation are checked together, and the message must be an
  assistant message of that conversation; anything else is 404.
- **Outcomes**: 200 `{ optionComparison }` or `{ optionAnalytics }` (current version); 409 with the
  code in `detail` (`no_option_answer`, `no_option_contracts`, `expiry_not_listed`,
  `no_underlying_price`); 503 `switched_off` while the refresh or the card's own capability
  (`OptionAnswers:Enabled`, `OptionAnalytics:ContractAnalysisEnabled`, `VolatilityEnabled`,
  `ScreenEnabled`, `ScenarioEnabled`) is off; 429 from the shared per-user rate limit. A contract that expired or is no
  longer listed answers `no_option_contracts`; a screen whose saved filters no longer pass the
  screener's bounds answers `no_option_answer`; a screen that no contract passes now is a 200 with
  no rows.
- **Card**: the refreshed payload lives in the open page, per message, until a reload or sign-out.
  A status line names every outcome but a plain success; the figures on screen stay unless the
  refresh succeeded. One request at a time, a gap of `RefreshMinimumGapSeconds` after every answer,
  and the client stops waiting after 10 seconds. Read-only views (admin conversation logs) and
  answer pictures have no button. A card shows the button only while its own capability is on.
  The time beside the button is the order book's for the comparison, contract analysis and scenario
  cards and the underlying price's for the volatility card; the screen keeps its own group of data
  times. The screen's own order, expanded rows and «show all» stay through a refresh; so do the
  scenario's volatility tab, percent or amount, and the price under the chart cursor (held inside
  the range of the new curves). Browser check: `npm run test:option-answer-refresh-browser`.
- **Freshness**: the worker stores the order book about once a minute in the session, so a refresh
  more often than that returns the same data and the card says «دادهٔ تازه‌تری ثبت نشده است.»

## Outcomes without a comparison (not charged)

Unknown symbol → the existing unknown-symbol answer. Symbol without unexpired listed options, an
expiry that is not listed, or no stored underlying price → one sentence each. An answered
comparison with rows costs one credit (`OptionComparisonAnswered`, OQ-173).

## Channels

- **Web**: `OptionComparisonCard` (desktop chat and `/m`), from the `optionComparison` payload on
  the assistant response and on persisted messages (`OptionComparison`, versioned). Nothing scrolls
  sideways (change `option-card-no-sideways-scroll`): the layout follows the card's own width
  (container query) — a table at ≥ 40rem, one card per contract below that and always in the phone
  workspace (three main figures as tiles, the rest on detail lines). The stale-book view keeps its
  four-column table at every width. Browser check: `npm run test:option-comparison-browser`.
- **Telegram and text fallback**: `OptionComparisonTextComposer` — the asked view, nearest expiry,
  at most eight fillable rows nearest to the money.
- **API**: `GET /api/v1/market/options/comparison?underlying=&view=&expiry=&quantity=` returns the
  same payload without a chat turn; `GET /api/v1/market/options/underlyings` lists symbols with
  listed options.
- **Entry points**: the option questions of the askable question catalog (Feature 183: «اختیار خرید ‹نماد›»,
  «تحلیل ‹قرارداد›», «نوسان ضمنی و تاریخی ‹نماد›», «سود و زیان ‹قرارداد› در سررسید») on the new-chat pages and
  in the Telegram bot, and a symbol-menu item for symbols that have listed options. All are hidden while their
  capability is unavailable. The catalog questions also need `OptionAnswers:StarterCardEnabled` (change
  `option-starter-card-switch`, default off; OQ-350); typed questions and the symbol-menu item do not depend on it.
  The availability endpoint (`GET /api/ai/v1/capabilities/availability`) still reports it as
  `optionComparisonStarterCard`.

All Persian labels live in `OptionComparisonWording` (backend) and
`src/frontend/src/lib/chat/option-comparison.ts` (web). Neither may contain «بهترین», «مناسب»,
«پیشنهاد» or «فرصت»; tests check both.

## Discount alert

Conditional tracker rule type `OptionDiscount`, governed code `OPTION_CALL_DISCOUNT_PCT`, unit
percent. The observed value is the largest discount at which one contract of any call of the
company can be bought and exercised: (underlying price − effective purchase cost) ÷ underlying
price × 100, with fees and at the fillable ask. A rule such as "≥ 0" fires when a call prices the
share at or below the market.

There is no observation, and so no trigger, while `OptionAnswers:Enabled` is off, the company has
no fillable call, or the order book is not current; an observation older than 20 minutes is stale.
Evaluation runs on the tracker worker's timer; cooldown, re-arm and plan limits are those of every
tracker rule. The trigger's evidence names the contract, expiry, strike, ask, effective purchase
cost, underlying price and fillable volume.

Today the rule can only be created through `POST /api/v1/trackers/me`; there is no web or chat
path and no dedicated notification text; the owner decided on 2026-11-28 to keep it API-only
until trackers get a web surface (OQ-186).

## Options guide link (Feature 173)

Spec: `specs/173-options-learning-guide/`. Every option answer points to the public guide `/options-guide`
(«راهنما و آموزش اختیار معامله»).

- **Cards.** On the web and the phone, the last footer line of every option card links to the guide section that
  matches the card:

  | Card | Section |
  |---|---|
  | Comparison | `buying-through-options` |
  | Contract analysis | `black-scholes` |
  | Volatility | `implied-volatility` |
  | Scenario | `scenarios` |
  | Screen | `screening` |

- **Telegram.** With `OptionAnswers:GuideUrl` set, `TelegramAssistantResponseRenderer` adds the line «راهنما و آموزش
  اختیار معامله: ‹address›#‹section›». It comes after the composed comparison or analytics text and before usage and
  suggested actions. The address is bare (no MarkdownV2 link syntax) and is escaped with the rest of the text.
- **No-data and clarifying option answers.** These texts are the answer on both web and Telegram. The workflow adds the
  same line to them, without a section.
- **One owner.** `OptionGuideLine` (`Application/AI/Orchestration/`) builds the line and holds the section names. The
  frontend pins the same list in `src/frontend/src/lib/options-guide/navigation.ts`, and a test on each side holds them
  equal.

## Configuration (`OptionAnswers`)

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `false` | Master switch of the capability |
| `StarterCardEnabled` | `false` | Lists the four option questions in the askable question catalog (new-chat pages, Telegram `/ask`, help reply); only with `Enabled` on |
| `TradeFeeRate`, `ExerciseFeeRate`, `ShareTransferTaxRate` | 0.00103, 0.0005, 0.005 | Fee rates, each 0 to 0.05 |
| `AnnualizationFloorDays` | 3 | Minimum days to expiry for annualized figures |
| `MaxExpiries` | 3 | Expiries per answer when none is asked |
| `RiskFreeAnnualRate` | none in code; 0.415 in `appsettings.json` and `docker-compose.yml` | Fallback effective annual rate (OQ-178: compounded yearly yield of fixed-income funds), used only when `RiskFreeRates` has no rate for the date |
| `VolatilityWindowDays`, `TradingDaysPerYear` | 90, 240 | Historical volatility inputs |
| `GuideUrl` | empty | Feature 173: public address of the options guide (`https://sapioai.ir/options-guide` on production). Added as the last line of every option text answer; empty adds none. Must be absolute https, no query or fragment, at most 200 characters, or the API does not start |

| `RefreshEnabled` | `true` | Change `option-answer-refresh`: the «به‌روزرسانی» button of option cards and the read behind it. A stop switch; with `Enabled` off the comparison card is not refreshable either |
| `RefreshMinimumGapSeconds` | 15 | Seconds a card waits after an answer before it offers the next refresh; 5 to 300, or the API does not start |

Compose variables: `OPTION_ANSWERS_ENABLED`, `OPTION_ANSWERS_STARTER_CARD_ENABLED`,
`OPTION_ANSWERS_RISK_FREE_ANNUAL_RATE`, `OPTION_GUIDE_URL`, `OPTION_ANSWERS_REFRESH_ENABLED`,
`OPTION_ANSWERS_REFRESH_MINIMUM_GAP_SECONDS`. A change takes effect when the API restarts.

Rollout: Feature 167 polling switches on and one session checked; then `OptionAnswers:Enabled`.
Rollback: turn `OptionAnswers:Enabled` off; stored answers stay readable.
