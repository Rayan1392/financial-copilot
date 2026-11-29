# Design Proposal: Options Analytics (valuation, volatility, Greeks, scenarios, screening)

Status: Gate A: Approved by the owner on 2026-11-29 («گیت A تأیید، با پیشنهادهای OQها موافقم»)

## Feature Folder

`169-options-analytics` (umbrella; see Phasing for the proposed split into separate feature folders, OQ-195)

## Layers / Area

database, backend, frontend, telegram-gateway (text only) · FinancialData, AI, Scanner

## Request (owner, 2026-11-29)

Add an Options Analytics module that helps investors value listed calls and puts and judge their risk and
return:

- Black–Scholes theoretical value and its difference from the market price.
- Historical volatility (HV) over 30, 60 and 90 days, and implied volatility (IV).
- Greeks: Delta, Gamma, Theta, Vega, Rho.
- Intrinsic value, time value, break-even and effective leverage.
- Profit and loss scenarios for changes in the underlying price, the passage of time and volatility, before and at
  expiry.
- Screening, ranking and comparison of contracts on these measures, including liquidity and bid–ask spread.
- Conversational questions in the Sapio chat, answered with tables, charts and analysis cards.

Constraints from the request:

- Every financial figure is computed deterministically in the backend, is testable, and does not depend on an LLM.
- The language model only understands the request, calls the analytics services and explains their results.
- The design must handle Iranian market rules: price limits, liquidity, trading halts, capital increases, cash
  dividends, exercise style and the risk-free rate.

Update (owner, 2026-11-29): use TSETMC's `AdjPrice` SOAP method as the source of adjusted prices; reuse the
existing SOAP client; store adjustment history in its own table with an idempotent sync; validate the factor
PClosing ÷ PClosingNoAdj and its date boundary; build backward-adjusted series from `DailyInstrumentTrades` without
overwriting raw prices; handle several rows per symbol and date, factors above 1, corrections and duplicates; a
shared `AdjustedPriceService` usable outside options; adjusted HV 30/60/90 and in Feature 168; reference-symbol
tests for capital increases and cash dividends; no look-ahead bias.

No code or database changes in this step.

## 1. What exists today

Features 167 (option chain data) and 168 (option comparison answers) already provide most of the plumbing. Paths are
relative to `src/backend` unless stated.

### 1.1 Data

| Data | Where | State |
|---|---|---|
| Contract terms: side, strike, expiry, begin date, contract size, underlying | `OptionContracts` (`OptionContractRow`, `Infrastructure/Financial/Ingestion/Persistence/OptionMarketRows.cs`), migration `20261128095025_Feature167OptionMarket` | Latest only; a change of terms is logged and overwritten |
| Open interest | `OptionContracts.OpenInterest`, `PreviousOpenInterest` | Today and yesterday only, no history |
| Order book, 5 levels | `OptionOrderBookLevels` | Latest only (OQ-170 still open) |
| Daily option prices | `DailyInstrumentTrades` (flow 3 included) | Close, last, change, yesterday, trade count, volume, value. **First, high and low are received but not stored.** |
| Intraday option and underlying quotes | `IntradayTradeSnapshots` (appended), `LatestMarketQuotes` (overwritten) | Exists |
| Underlying daily closes | `DailyInstrumentTrades.ClosingPrice` via `EfCoreOptionChainReader.GetUnderlyingDailyClosesAsync` | **Raw, not adjusted for capital increases or dividends** |
| Exercise style, settlement type, writer margin factors | — | Not stored (code assumes European) |
| Risk-free rate | Config `OptionAnswers:RiskFreeAnnualRate` = 0.415 effective annual (OQ-178) | Single value, no history, no source |

Market data around the options:

- **Price history.** The direct TSETMC feed starts on 2026-08-04 (`TsetmcWebService:DailyTradeFromDate` in the
  Worker). Older daily rows exist only where the StockMarketDB bridge imported them. Price readers must not filter
  on `ProviderName` (spec 054). The production coverage of 90+ trading days per underlying is unverified.
- **Adjusted prices and corporate actions: none.** There is no adjustment factor, no capital-increase or dividend
  event feed. CodalDB holds `Capitals`, `CapitalIncreaseLicense`, `RegisterCapitalIncrease`, `Meeting`,
  `MeetingItems`, `MeetingItemAmounts` (`docs/codaldb-datasource.md` §6), but none is ingested.
  `NoKnownFundEquityCorporateActionAdjustmentProvider` is a stub.
- **TSETMC `AdjPrice` (owner, 2026-11-29).** The same SOAP service (`TsePublicV2.asmx`, action `AdjPrice`,
  parameter `Flow`: 1 TSE, 2 IFB, 3 derivatives, 4 IFB base market) returns one row per price adjustment:
  `InsCode`, `DEven` (yyyyMMdd), `PClosing` (adjusted price), `PClosingNoAdj` (price before adjustment). The
  owner's sample for flow 1 has 8,805 rows for 648 instruments (about 14 events per instrument), so the response
  is the full event history, not a price series. Sample row: `85474012727019`, `20081126`, 2444, 2444 (factor 1).
  This is the source for adjusted prices (section 5.6).
- **Reusable client.** `TsetmcWebServiceClient` (`Infrastructure/Financial/Providers/Tsetmc/`) already streams
  DataSet diffgram responses row by row (`InvokeStreamedAsync` + `ReadRowsAsync`, used by `Option` and
  `BestLimitsAllIns`), with the shared retry count, timeout, credentials and error mapping
  (`FinancialProviderException`: `Timeout`, `RemoteUnavailable`; an HTML 403 page is a failure, never an empty
  result). `AdjPrice` needs one more method and one row mapper, no new HTTP stack. Note that flow numbers differ by
  method (`InstrumentFlows` use 5–7; `AdjPrice` uses 1, 2, 4).
- **`DailyInstrumentTrades.PriceYesterday`** is stored. TSETMC sets it to the adjusted base price on the first
  trading day after an adjustment, so `PriceYesterday(t) ÷ ClosingPrice(t−1)` is an independent cross-check of
  each `AdjPrice` event and a provisional factor before the event appears in `AdjPrice` (section 5.6).
- **Price band, trading status, base volume: not stored.** `PSGelStaMax/Min` («دامنه نوسان») and `CEtaVal`
  («وضعیت نماد») are not read from TSETMC.
- **Calendar.** No trading-holiday service; trading days are Saturday–Wednesday by weekday only. Tehran time is
  hard-coded in several places.
- **Risk-free rate.** Config only, no history, no source table.
- **Screening.** The NL scanner and professional filters are tied to company metric codes
  (`ScannerCondition`, `GovernedProfessionalFilterCatalog`). Option screening fits a dedicated use case, as Feature
  167's `CallExerciseRankingUseCase` already does.
- **Chat.** Gate-routed capabilities (`ConversationDialogueGate`), then `HybridCapabilityInterpreter`
  (deterministic + LLM proposal), `SemanticCapabilityDispatcher`, executors registered in
  `CyclicalWavesV2ServiceCollectionExtensions`. One nullable field per card type on `AssistantMessagePayload`.
  Billing through a policy class per completion status in `AiFacadeBillingHook`.
- **Frontend.** recharts 2.15 wrapped by `components/ui/chart.tsx` and `use-chart-theme.ts`; phone workspace
  density `compact`; answer image share (`answer-image.ts`).
- **Architecture tests.** `CleanArchitectureDependencyTests` (project boundaries, no AI SDKs in business assemblies).

### 1.2 Calculations (`Application/FinancialData/Options/`)

- `BlackScholes` (static, in `OptionComparisonPolicy.cs`): European price without dividends; normal CDF by
  Abramowitz–Stegun 7.1.26; implied volatility by bisection in [0.01, 5.0], at most 100 iterations, price
  tolerance 1e-4; historical volatility from daily log returns, sample variance, × √240, at least 21 closes.
- `OptionComparisonUseCase`: one HV window of 90 trading days on raw closes; T = calendar days ÷ 365;
  r = ln(1 + 0.415).
- `OptionComparisonPolicy`: five-level fill with fees, intrinsic value, time value, break-even distance, implied
  annual rate, simple leverage (S ÷ premium), put protection cost, covered-call yields, highlights.
- `CallExerciseRankingPolicy` (Feature 167): strike + level-1 ask, no fees.
- **Not present:** Greeks, dividend yield in the model, HV 30/60, adjusted prices, scenarios, screening across
  underlyings, IV history, charts for options.

### 1.3 APIs, chat and UI

- `MarketOptionsController` (`api/v1/market/options`): `chain`, `call-exercise-ranking`, `comparison`, `underlyings`.
- Admin sync endpoints under `api/v1/admin/tsetmc` (DataAdmin).
- Chat: `OptionComparisonIntentRules` → gate-routed capability `option_comparison` → `OptionComparisonCapabilityExecutor`;
  payload `OptionComparison` (versioned) persisted on messages; `OptionComparisonTextComposer` for Telegram and text
  fallback; billing status `OptionComparisonAnswered` (1 credit); availability flag `OptionAnswers:Enabled`.
- Web: `OptionComparisonCard` (table ≥ 40rem, one card per contract below, change `option-card-no-sideways-scroll`).
- Tests: `OptionMarket167Tests`, `OptionComparison168Tests` (Black–Scholes reference values, IV round trip),
  `OptionMarket167PostgreSqlTests`, `OptionComparison168E2ETests`, frontend card tests and browser check.

## 2. Data gap analysis

| # | Need | Today | Gap | Proposal | Phase |
|---|---|---|---|---|---|
| G1 | Underlying price S (live) | `LatestMarketQuotes`, intraday snapshots | Freshness and halt status unknown | Reuse 168 freshness rule; add trading status (G6) | P0 |
| G2 | Adjusted daily closes for HV | Raw closes only; `AdjPrice` not ingested | Jumps at capital increases and dividends inflate HV | Ingest `AdjPrice` events into their own table; shared `AdjustedPriceService` builds backward-adjusted series from raw `DailyInstrumentTrades`; `PriceYesterday` as cross-check and provisional factor (5.6) | P0 |
| G2b | Adjustment boundary (which dates a factor applies to) | Unknown semantics of `DEven` | Off-by-one day puts the jump inside the series | Read-only validation of `DEven` against daily rows before coding the rule (5.6, OQ-203) | P0 |
| G3 | History length ≥ 91 closes | Direct feed since 2026-08-04 + bridge rows | Coverage unknown per underlying | Read-only coverage query in production (task); HV window omitted when short, with a note | P0 |
| G4 | Option market price basis (bid, ask, mid, last) | Book level 1–5, daily close/last | None for latest; first/high/low not stored | Store `PriceFirst/Min/Max` on `DailyInstrumentTrades` (additive, nullable) | P0 |
| G5 | Daily price band of S and options | Not stored | Scenario realism, queue detection | Read `PSGelStaMax/Min` into a trading-state row | P0 |
| G6 | Trading halt status | Not stored | Stale S or option price looks live | Read `CEtaVal` into the same trading-state row | P0 |
| G7 | Contract adjustments (strike, size) | Overwritten with a warning | No audit; history of IV breaks silently | `OptionContractTermChanges` log | P0 |
| G8 | Exercise style, settlement | Assumed European | Not explicit | Constant `European`, physical settlement, in the model's inputs (OQ-189) | P0 |
| G9 | Risk-free rate | One config value | No source, no history, no reproducibility | `RiskFreeRates` governed history + admin endpoint (OQ-190) | P0 |
| G10 | Expected cash dividends before expiry | None | Needed only if contracts are not adjusted for dividends | Codal `Meeting*` ingestion only if OQ-189 says so | Later |
| G11 | IV history (IV rank, percentile) and OI history | None | Cannot compare today's IV with its past | `OptionDailyAnalytics` end-of-day snapshot | P3 |
| G12 | Order-book history | Latest only (OQ-170) | Spread history | Not needed; spread kept in the daily snapshot | — |
| G13 | Trading calendar with holidays | Weekday rule | "N trading days later" scenarios are approximate | Calendar days in scenarios (v1); holiday calendar is backlog | Later |
| G14 | Writer margin (AFactor, BFactor, CFactor) | None | Short positions' capital need | Out of scope (OQ-201) | Later |

## 3. Iranian market rules in the design

- **Exercise style and settlement.** TSE and IFB equity options are European: exercise only on the expiry date,
  physical delivery, with cash settlement only in the cases the exchange rules set. The model is European
  Black–Scholes–Merton; no early-exercise premium. To be confirmed (OQ-189).
- **Corporate actions.** The exchange adjusts strike and contract size after capital increases (and, to be
  confirmed, cash dividends). The design handles both cases: adjusted terms arrive from `Option()` and are logged
  (G7); the underlying's history is adjusted with TSETMC's own `AdjPrice` events (G2); if contracts are **not**
  adjusted for cash dividends, an
  announced dividend per share before expiry enters the model as an escrowed dividend (5.1). Until then the answer
  says when an assembly falls before expiry and the dividend is not modelled.
- **Price band («دامنه نوسان»).** A daily limit truncates returns: HV is biased low when the share sits in a
  buy or sell queue for several days. Each HV carries the share of limit-hit days in its window, and a note when
  it exceeds 20%. Scenarios state the minimum number of trading days a move needs under the current band:
  n = ⌈ln(1 + x) ÷ ln(1 + band)⌉ for a rise x, likewise for a fall.
- **Queues and liquidity.** Many contracts have one side of the book or none. The price basis rule (5.3) never
  invents a mid price from one side; wide spreads and thin depth are flags, not hidden.
- **Trading halt («توقف نماد»).** When the underlying or the contract is halted, figures use the last price and
  say so; scenarios and screening exclude halted contracts by default. HV keeps the reopening jump (it is real
  risk) but not the halted days themselves (no zero returns are invented).
- **Risk-free rate.** No liquid zero curve exists. The governed rate (OQ-178: 41.5% effective, compounded
  fixed-income fund yield) becomes a dated history with a source; the model uses r = ln(1 + rate).
- **Fees and taxes.** Reuse `OptionAnswersOptions` (trade 0.1% of premium, exercise 0.05% of strike, transfer tax
  0.5% where a share is delivered, none for fund units).
- **No short selling of the underlying.** Put–call parity cannot be arbitraged freely; calls and puts can carry
  different IVs. Answers show call and put IV separately and never "correct" one with the other.
- **Wording.** Feature 168's rule stays: answers compare and explain, never recommend; banned words «بهترین»،
  «مناسب»، «پیشنهاد»، «فرصت». The request's "trading opportunities" becomes neutral screening (OQ-193).

## 4. Proposed architecture

Bounded context: **FinancialData · Options** (the context of Features 167 and 168). Ubiquitous language extends
`docs/domain-glossary.md` (Option Market section): theoretical value, price basis, implied volatility, historical
volatility, Greeks, effective leverage, scenario, screen.

```
Domain (pure, no I/O)                      Application (use cases, ports)                 Infrastructure / API / Web
Financial/Options/Pricing                  FinancialData/Options/Analytics                EF readers, TSETMC fields, jobs
  BlackScholesMerton (price, Greeks)         OptionContractAnalyticsUseCase                MarketOptionsController (+ new routes)
  NormalDistribution                         UnderlyingVolatilityUseCase                    AdminOptionAnalyticsController
  ImpliedVolatilitySolver                    OptionScenarioUseCase                          Chat executors + intent rules
  HistoricalVolatility                       OptionScreenerUseCase                          Text composers (Telegram)
  OptionPayoff, ScenarioGrid                 OptionDailyAnalyticsSnapshotJob                Web cards and charts
  PriceBasisPolicy, DataQualityFlags         Ports: IOptionChainReader (exists),
  value objects: PricingInputs, Greeks,        IAdjustedPriceService, IRiskFreeRateProvider,
  VolatilityEstimate, ScenarioResult           IInstrumentTradingStateReader, IOptionDailyAnalyticsStore, IClock

Shared, not option-specific (context FinancialData · Market Prices)
Domain Financial/MarketPrices/Adjustments  Application FinancialData/MarketPrices          Infrastructure
  PriceAdjustmentEvent (value object)        AdjustedPriceService (IAdjustedPriceService)  TsetmcWebServiceClient.GetAdjPriceAsync
  AdjustmentEventSet: dedupe, chain,         AdjPriceSyncUseCase                            PriceAdjustmentEvents table + EF reader
    conflicts, revisions                     Ports: IPriceAdjustmentEventStore,             AdjPrice sync job (Worker)
  BackwardAdjustment: cumulative factor        IRawDailyCloseReader, IClock                 Admin sync endpoint
    as of a date (no look-ahead)
```

The adjusted-price service lives outside the options code so that HV, returns, charts, scanners and any other
Sapio analysis use one adjusted series (one owner for adjustment knowledge). Options depend on it, never the
reverse.

- **One owner for the math.** `BlackScholes` moves from `OptionComparisonPolicy.cs` into the Domain kernel; Feature
  168 calls the kernel. A behaviour-preserving test pins 168's current outputs before the move.
- **Determinism.** Math in `double`, fixed iteration limits and tolerances, no randomness, no clock inside the
  kernel (valuation instant is an input). Outputs are rounded once, at the payload boundary, with documented
  decimals. Every response carries its inputs (S, K, T, r, σ source, price basis, timestamps, model version) so a
  figure can be reproduced.
- **No LLM in any figure.** The kernel and use cases have no AI dependency (architecture test). The LLM only maps a
  free-text request to a capability and slots, and (optionally, OQ-198) words an explanation that a validator
  checks against the payload.
- **Bounded work.** Scenario grids, screener results and history windows have hard caps (section 8); the screener
  reads precomputed snapshots instead of solving IV for the whole market per request.

## 5. Formulas and assumptions

Notation: S underlying price, K strike, T years to expiry, r continuous risk-free rate, q continuous dividend
yield (0 by default), σ volatility, N standard normal CDF, n its density, m contract size.

### 5.1 Black–Scholes–Merton (European)

- d1 = [ln(S/K) + (r − q + σ²/2)T] ÷ (σ√T), d2 = d1 − σ√T
- Call = S e^(−qT) N(d1) − K e^(−rT) N(d2); Put = K e^(−rT) N(−d2) − S e^(−qT) N(−d1)
- Escrowed dividend (only if OQ-189 requires): S* = S − Σ D_i e^(−r t_i) for announced dividends with ex-date
  before expiry; then q = 0 and S* replaces S.
- T = calendar days from the valuation date to expiry ÷ 365 (existing convention, OQ-191). r = ln(1 + annual
  effective rate).
- Edge cases: T = 0 → payoff; σ√T below 1e-8 → discounted intrinsic bounds; inputs outside sane ranges → no figure
  plus a reason.
- N(x): replace Abramowitz–Stegun 7.1.26 (error ~7.5e-8) with a double-precision erfc (W. J. Cody) so Greeks and
  IV stay stable deep in or out of the money; 168's figures change only beyond the 4th decimal (pinned by test).

### 5.2 Greeks (per one underlying share; × m for one contract)

| Greek | Call | Put | Unit shown |
|---|---|---|---|
| Delta | e^(−qT) N(d1) | e^(−qT) [N(d1) − 1] | per 1 rial of S |
| Gamma | e^(−qT) n(d1) ÷ (Sσ√T) | same | per 1 rial of S |
| Theta | −S e^(−qT) n(d1) σ ÷ (2√T) − rK e^(−rT) N(d2) + qS e^(−qT) N(d1) | −S e^(−qT) n(d1) σ ÷ (2√T) + rK e^(−rT) N(−d2) − qS e^(−qT) N(−d1) | per calendar day (÷ 365) |
| Vega | S e^(−qT) n(d1) √T | same | per 1 volatility point (÷ 100) |
| Rho | K T e^(−rT) N(d2) | −K T e^(−rT) N(−d2) | per 1 percentage point of r (÷ 100) |

Analytic formulas, cross-checked by finite differences in tests.

### 5.3 Market price basis

For IV and "theoretical vs market" a single market price is chosen, in this order:

1. **Mid** = (bid₁ + ask₁) ÷ 2 when both sides exist, the book is current (168 rule) and the relative spread
   (ask₁ − bid₁) ÷ mid ≤ 10% (OQ-192).
2. **Last trade today** when the contract traded today.
3. Otherwise no market price: IV and the difference are not shown, with the reason.

The basis used is part of the payload. IV is also computed at bid₁ and ask₁ when they exist (an IV range).
Difference = (theoretical − market) ÷ market.

### 5.4 Implied volatility

- Solve BSM(σ) = market price for σ in [0.01, 5.0].
- Newton–Raphson from σ₀ = 0.5 with vega; fall back to bisection when vega < 1e-8 or a step leaves the bracket.
  At most 100 iterations, price tolerance 1e-6 rial per share, deterministic.
- No solution when the price is below the no-arbitrage floor (call: max(S e^(−qT) − K e^(−rT), 0); put:
  max(K e^(−rT) − S e^(−qT), 0)) or above the cap (S e^(−qT) for a call, K e^(−rT) for a put), or T < 1 day.
- Underlying summary: ATM IV per expiry = IV of the contract whose strike is nearest to S (calls and puts
  separately), no interpolation in v1.

### 5.5 Historical volatility

- Close-to-close log returns on the **adjusted** series from `AdjustedPriceService` as of the valuation date
  (5.6), trading days with a trade only. Feature 168's 90-day HV switches to the same series (owner,
  2026-11-29; OQ-199).
- Windows 30, 60, 90 returns; sample standard deviation × √240 (`TradingDaysPerYear`, OQ-178).
- A window is shown only when it has all its returns; otherwise "not enough history".
- Quality flags per window: share of limit-hit days (G5), halted days skipped, adjustment days inside.

### 5.6 Adjusted prices from TSETMC `AdjPrice` (shared `AdjustedPriceService`)

**Event factor.** For each `AdjPrice` row: f = PClosing ÷ PClosingNoAdj, computed in `decimal` and kept with
12 significant digits. f < 1 for a capital increase from retained earnings or cash, a rights issue or a cash
dividend; f = 1 for rows with equal prices (as in the sample; stored, no effect); f > 1 for a capital decrease or
a reverse split (rare; see the validity rules).

**Boundary (OQ-203, decided by data before coding).** Each event has an *ex-date* b: the first trading day whose
prices already reflect the event. Closes before b are multiplied by f; closes on or after b are not. Two readings
of `DEven` are possible:

- H1: `DEven` is the last trading day before the event: ClosingPrice(DEven) = PClosingNoAdj and
  PriceYesterday(next trading day) = PClosing; then b = next trading day after `DEven`.
- H2: `DEven` is the ex-date itself: PriceYesterday(DEven) = PClosing and ClosingPrice(previous trading day) =
  PClosingNoAdj; then b = `DEven`.

A read-only query over production (`AdjPrice` response joined with `DailyInstrumentTrades` by `InsCode` and date,
±1 rial tolerance) counts matches for H1 and H2 on every event inside the stored history. The rule with at least
99% matches is coded as a named constant with a test; if neither reaches 99%, the work stops and the owner decides.
Every stored event then also carries its own verification (below), so a later change on TSETMC's side is visible.

**Decided 2026-11-29 — H3 (owner, confirmed by the production check).** Neither H1 nor H2 holds: `DEven` is a day
on which the instrument does not trade (the assembly or suspension day). PClosingNoAdj = ClosingPrice of the last
trading day before `DEven`, PClosing = PriceYesterday of the first trading day after `DEven`, and b = the first
trading day of the instrument after `DEven`. Production data (467 price-changing events since 2026-06-01): none
traded on `DEven`; previous close = PClosingNoAdj in 356, next base = PClosing in 406, both in 317 (±1 rial).
The rest is explained by a few rials of rounding (for example 28,936 vs 28,940), chained events before the next
trading day, and trading days missing from the stored history; per-event verification uses max(1 rial, 0.1%)
(the AC-04 tolerance), and those cases become `PartiallyVerified`, `Unverified` or `Mismatch`, not a different
rule. Until the instrument trades after `DEven`, b is unknown and the provisional factor applies.

**Backward adjustment as of a date A (no look-ahead).**

- Adjusted close(t | A) = RawClose(t) × F(t, A), with F(t, A) = Π f_e over active events e with t < b_e ≤ A.
- Raw prices on or after the last event before A are unchanged; events after A are never applied to a series as
  of A. A historical calculation (a snapshot for date D, a backtest, a reproduced answer) passes A = D.
- Factors scale price levels; log returns are unchanged except across b_e, where the event's jump is removed:
  ln(adj(b) ÷ adj(b−1)) = ln(Raw(b) ÷ (Raw(b−1) × f)).
- Raw rows in `DailyInstrumentTrades` are never written; adjusted values are computed on read for a bounded window
  (≤ 750 trading days per request) and never stored over raw data.
- Each returned point carries RawClose, F, AdjustedClose and the events applied, so a figure can be audited.

**Several rows for one instrument and date.** Rows are grouped by (InsCode, DEven):

- Exact duplicates (same prices) count once.
- Different rows that chain (one row's PClosing equals the other's PClosingNoAdj, ±1 rial), as when a capital
  increase and a dividend take effect together, combine into one event with f = Π f_i; the order is taken from the
  chain.
- Different rows that do not chain are a conflict: the group is stored with status `Conflict`, not applied, and
  logged; `PriceYesterday ÷ previous close` on the ex-date decides only if it matches one row or the chained
  product exactly (±1 rial); otherwise the owner or an operator resolves it.

**Validity rules for an event.**

- PClosing > 0 and PClosingNoAdj > 0; otherwise `Rejected`.
- 0.01 ≤ f ≤ 1: applied when its verification passes or when no daily rows exist for its dates (history older than
  the stored series: `Unverified`, applied).
- 1 < f ≤ 20: applied only when the `PriceYesterday` cross-check confirms it (`Verified`); otherwise `Rejected`
  (OQ-204).
- Verification: under the chosen boundary rule, PClosingNoAdj matches the raw close before b and PClosing matches
  PriceYesterday(b), each within 1 rial. One side matching is `PartiallyVerified` (applied, flagged); a mismatch on
  both sides is `Mismatch` (not applied, logged with both values).

**Revisions, disappearance and duplicates across syncs.**

- Each sync reads the whole response for a flow (it is small: about 9k rows for flow 1) and reconciles it with
  the stored events of that flow by the natural key (InsCode, DEven, row ordinal within the group).
- Same values → nothing changes (idempotent; `LastSeenAt` only).
- Changed values for an existing key → a new revision; the old one becomes `Superseded` (kept for audit).
- A key missing from the response → `MissingFromSource` and no longer applied, unless the response is suspicious:
  if the row count of the flow falls by more than 20% against the last successful sync, or the response has no
  rows, nothing is marked missing and the sync fails visibly.

**Provisional factor (today's gap).** `AdjPrice` may lag on an ex-date. When PriceYesterday(t) differs from the
previous raw close by more than 0.5% and no active event covers t, the service applies a `Provisional` factor
PriceYesterday(t) ÷ RawClose(t−1) for reads as of t and flags the result; the next `AdjPrice` sync replaces it.

**Instrument identity.** `InsCode` maps to `TradingInstruments`; events of unknown instruments are stored with a
null instrument link and resolved after the next instrument sync (as Feature 167 does for contracts).

### 5.7 Value decomposition and leverage

- Intrinsic: call max(S − K, 0), put max(K − S, 0). Time value = market price − intrinsic (also theoretical −
  intrinsic).
- Break-even at expiry with fees (168 conventions): call K(1 + exercise fee) + P(1 + trade fee); put
  K(1 − exercise fee − transfer tax) − P(1 + trade fee). Distance = (break-even − S) ÷ S.
- **Effective leverage (elasticity)** Ω = Δ × S ÷ P (P = market price basis, else theoretical). Feature 168's
  "leverage" S ÷ P is renamed "simple leverage" («اهرم ساده»); both are shown with distinct names.
- Moneyness: S ÷ K and the label (in, at, out of the money with a ±2% at-the-money band).

### 5.8 Scenarios

- Position: one contract line (long or short call or put) and optionally covered call (long share + short call) in
  v1; multi-leg strategies later (OQ-200).
- Grid: underlying change x ∈ [−30%, +30%] in steps of 5% (13 points, caps: ±50%, ≤ 21 points); valuation dates
  today, +7 days, +14 days, expiry (caps: ≤ 5 dates, before or on expiry); volatility shift Δσ ∈ {−10, 0, +10}
  points (cap ≤ 5 values, σ floored at 1%).
- Value at each node: full BSM revaluation (not a Greek approximation); at expiry the payoff.
- P&L per position = (value − entry price) × m × quantity × sign − fees (trade fee in and out; exercise fee and
  transfer tax at expiry when exercised). Entry price = the price basis unless the user gives one.
- Output also: break-even(s), maximum loss and gain on the grid, minimum trading days to reach each x under the
  current band (section 3).

### 5.9 Screening and ranking

- Universe: contracts not expired, not halted, with a current book or a trade today, optionally one underlying.
- Filters (all optional, bounded): side, days to expiry range, moneyness range, delta range, minimum open interest,
  minimum trade value today, maximum relative spread, minimum depth at level 1, IV range, IV ÷ HV90 range,
  theoretical-vs-market difference range.
- Sort keys: difference %, IV ÷ HV90, effective leverage, theta ÷ price, relative spread, open interest, days to
  expiry. Tie-breaker: symbol. Result cap 50 (default 20).
- Liquidity score (shown, not hidden in ranking): open interest, trade value today, spread, level-1 depth, each
  as its own column; no opaque composite score in v1.

## 6. Data model (new and changed, all additive)

| Table | Purpose | Key fields | Retention |
|---|---|---|---|
| `DailyInstrumentTrades` (+3 columns) | Open, low, high | `PriceFirst`, `PriceMin`, `PriceMax` (nullable) | As today |
| `InstrumentTradingStates` | Band and status per instrument per day (latest row updated intraday) | InstrumentId, TradingDate, UpperLimit, LowerLimit, StatusCode, StatusText, ObservedAt | 2 years |
| `PriceAdjustmentEvents` | TSETMC `AdjPrice` rows and their state, independent of options | Id; InsCode; TradingInstrumentId (nullable until resolved); Flow; SourceDate (`DEven`); GroupOrdinal; ExDate (b, from the boundary rule); AdjustedPrice (`PClosing`); UnadjustedPrice (`PClosingNoAdj`); Factor (decimal 12 s.d.); Status (`Pending` until evaluated in stage 2, never applied; `Verified`, `PartiallyVerified`, `Unverified`, `Mismatch`, `Conflict`, `Rejected`, `Superseded`, `MissingFromSource`); Revision; SupersedesId; VerificationNote; FirstSeenAt; LastSeenAt; Source = `TsetmcAdjPrice`. Unique (Source, Flow, InsCode, SourceDate, GroupOrdinal, Revision) — Flow added in implementation, each flow is reconciled on its own; index (TradingInstrumentId, ExDate) | Permanent (audit) |
| `StockMarketSyncStates` (existing, new keys) | `AdjPrice` watermark per flow | `Tsetmc_AdjPrice_Flow1`, `_Flow2`, `_Flow4`: last success, row count, content hash | — |
| `OptionContractTermChanges` | Exchange adjustments of contracts | TradingInstrumentId, ObservedAt, Old/New Strike, Old/New ContractSize | Permanent |
| `RiskFreeRates` | Governed rate history | EffectiveFrom, AnnualEffectiveRate, Source, SetBy, Note | Permanent |
| `OptionDailyAnalytics` (P3) | End-of-day per-contract snapshot | TradingInstrumentId, TradingDate, S, price basis + value, bid/ask, spread, OI, volume, value, IV (bid/mid/ask), HV30/60/90, theoretical, Δ Γ Θ ν ρ, r, flags, ModelVersion | 3 years |

Schema: the existing `FinancialIngestionDbContext` (default schema, as Feature 167). Factors and snapshots are
rebuilt idempotently from source rows (jobs are restartable; unique keys per instrument and date).

## 7. Services and jobs

- **Ingestion (P0):** `TsetmcDirectFeedSyncService` stores first/min/max and the trading state; the option
  contract sync writes `OptionContractTermChanges` when terms change.
- **`AdjPriceSyncUseCase` + Worker job (P0):** `TsetmcWebServiceClient.GetAdjPriceAsync(flow)` (streamed, same
  retry and timeout settings, new config `TsetmcWebService:AdjPriceFlows = [1, 2, 4]` and switch
  `TsetmcPolling:AdjPriceEnabled`, default off); runs once a day after the end-of-day sync and on demand by
  DataAdmin; reconciles each flow in one transaction (section 5.6); a failed flow leaves stored events and its
  watermark untouched. Metrics and logs per flow: rows read, new, revised, missing, conflicts, mismatches,
  rejected, duration.
- **`AdjustedPriceService` (shared):** `GetAdjustedClosesAsync(instrument, from, to, asOf)` and
  `GetAdjustmentEventsAsync(instrument, asOf)`; reads raw closes through `IRawDailyCloseReader` (the existing
  `DailyInstrumentTrades` rows, provider-agnostic as spec 054 requires) and events through
  `IPriceAdjustmentEventStore`; pure backward adjustment in the Domain; bounded window; no writes.
- **`OptionDailyAnalyticsSnapshotJob` (P3):** after the end-of-day sync (and on demand by DataAdmin); bounded
  batch per underlying; idempotent per (contract, date); metrics: contracts, IV failures, duration.
- **Readers:** `IAdjustedPriceSeriesReader` (bounded window), `IInstrumentTradingStateReader`,
  `IRiskFreeRateProvider` (rate effective at the valuation date), `IOptionDailyAnalyticsStore`.
- All outbound TSETMC calls keep Feature 167's timeouts, retries and switches; no new provider.

## 8. APIs (`MarketOptionsController`, policy `MarketSummaryRead`, versioned payloads)

| Method and route | Returns | Limits |
|---|---|---|
| `GET /api/v1/market/options/contracts/{symbol}/analytics?quantity=` | One contract: inputs, price basis, theoretical, difference, IV (range), HV 30/60/90, Greeks (per share and per contract), intrinsic, time value, break-even, simple and effective leverage, flags | quantity 1–100,000 |
| `GET /api/v1/market/options/analytics?underlying=&expiry=&side=` | Same metrics for one chain | one underlying |
| `GET /api/v1/market/options/volatility?underlying=` | HV 30/60/90 with flags, ATM IV per expiry (call and put), IV rank when history exists (P3) | — |
| `POST /api/v1/market/options/scenarios` | Grid of P&L, break-evens, extremes, days-to-reach | grid caps in 5.8; read-only, no side effects |
| `GET /api/v1/market/options/screener?…&sort=&limit=` | Ranked rows with every filter column | limit ≤ 50 |
| `PUT /api/v1/admin/options/risk-free-rate` (DataAdmin) | New dated rate, audited | rate 0–2 |
| `POST /api/v1/admin/tsetmc/adjprice/sync?flow=` (DataAdmin) | Runs the `AdjPrice` sync for one flow or all; counts per status | 503 on provider failure, stored data untouched |
| `GET /api/v1/admin/market/prices/{symbol}/adjusted?from=&to=&asOf=` (DataAdmin) | Raw close, factor, adjusted close and applied events per day, for checking against TSETMC | ≤ 750 days |
| `GET /api/v1/admin/market/price-adjustments?status=` (DataAdmin) | Events needing attention (`Conflict`, `Mismatch`, `Rejected`, `MissingFromSource`) | paginated, ≤ 200 |
| `POST /api/v1/admin/options/analytics/snapshot?date=` (DataAdmin) | Runs the snapshot job | one date |

Errors: 404 unknown symbol or no contract, 409 no underlying price, 422 invalid parameters (grid, filters), 503 when
analytics are switched off. Every figure that cannot be computed is `null` with a reason code, never 0.

## 9. Chat integration

- New gate-routed capabilities (deterministic intent rules first, like `OptionComparisonIntentRules`), each behind
  its own switch under `OptionAnalytics` and reported by the availability endpoint:
  - `option_contract_analysis`: «تحلیل ضمخا۹۰۲۱»، «ارزش نظری ضمخا۹۰۲۱»، «دلتای ضمخا۹۰۲۱».
  - `option_volatility`: «نوسان ضمنی و تاریخی اخابر».
  - `option_scenario`: «اگر اخابر ۱۰٪ بالا برود ضمخا۹۰۲۱ چقدر سود می‌دهد؟»، «سود و زیان ضمخا۹۰۲۱ در سررسید».
  - `option_screen`: «اختیار خریدهای اخابر با اسپرد کمتر از ۵٪ و دلتای بالای ۰٫۵».
- Free-text requests that the rules miss go through `HybridCapabilityInterpreter`; the LLM proposes capability
  and slots only. Slots are validated (symbol exists, numbers within the caps) before any executor runs.
- Follow-ups keep the last contract or underlying in the conversation task state («اگر ۲۰ روز بگذرد؟»).
- Payload: one nullable `OptionAnalytics` field on `AssistantMessagePayload` with a discriminated, versioned body
  (ContractAnalysis | Volatility | Scenario | Screen); persisted like `OptionComparison`.
- Text: deterministic Persian composers per capability (Telegram and text fallback; charts become a short table).
- Explanation by the LLM (optional, OQ-198): receives the payload only; a validator rejects any number not present
  in the payload (after Persian-digit normalisation) and falls back to the deterministic text.
- Billing: a policy per capability, charged only when a figure was produced (OQ-196).

## 10. User interface (web and phone)

All cards follow the container-query pattern of the option comparison card (no sideways scroll; compact density
in `/m`), text labels instead of colour-only cues, wording owned by one Persian module per card, and the
no-recommendation rule.

- **Contract analysis card:** header (symbol, call/put, strike, expiry and days, S with time); value block (market
  price and its basis, theoretical, difference); tiles (intrinsic, time value, break-even and distance, effective
  leverage); volatility row (IV or IV range, HV 30/60/90); Greeks grid with units; data-quality notes; disclaimer.
- **Volatility card:** HV 30/60/90 and ATM IV per expiry as a small bar chart plus the same numbers as text.
- **Scenario card:** payoff chart (recharts line chart: P&L against underlying price for today, intermediate dates
  and expiry; markers for S and break-even), volatility-shift tabs, and a spot × date table that becomes per-row
  cards on narrow widths. Chart has a screen-reader summary and the table as its text alternative.
- **Screen card:** table at ≥ 40rem, one card per contract below; sort tabs; top 20 with "show more".
- Answer image share: later (needs a fixed-width layout per card).

## 11. Test scenarios

- **Kernel (unit, no I/O):** Hull reference values (S=49, K=50, r=5%, σ=20%, T=0.3846: call 2.40, Δ 0.522,
  Γ 0.066, Θ −4.31/yr, ν 12.1, ρ 8.91; and 168's 42/40/0.5/10%/20% → call 4.7594, put 0.8086); put–call parity
  on a grid; Greeks against central finite differences; IV round trip on a grid of moneyness × T × σ; no-solution
  cases (below floor, above cap, T < 1 day); T → 0 and σ → 0 limits; escrowed dividend reduces call and raises put.
- **HV:** hand-computed windows; halted gap; window too short → no figure; a synthetic capital increase leaves
  adjusted HV unchanged.
- **Adjustment events (unit, Domain):** factor PClosing ÷ PClosingNoAdj; f = 1 has no effect; capital increase
  from retained earnings (f = 1 ÷ (1 + a)), rights issue at par, cash dividend (f = (P − DPS) ÷ P), dividend and
  capital increase on one date (chained rows → product, order irrelevant to the result); exact duplicates count
  once; non-chaining rows → `Conflict`, not applied; f > 1 applied only when verified; f outside [0.01, 20] or a
  non-positive price → `Rejected`; revision supersedes the old row; boundary rule (H1 or H2, whichever the data
  chose) places the jump outside the series.
- **No look-ahead (property tests):** adding any event with b > A leaves the series as of A unchanged; the series
  as of A uses only data dated ≤ A; a snapshot recomputed later for date D equals the one computed on D when no
  event was revised in between.
- **`AdjPrice` parsing (unit):** a recorded SOAP response fixture (diffgram, schema block, empty result, HTML 403
  page, malformed row) through `ReadRowsAsync` and the new mapper.
- **Sync (integration, PostgreSQL):** first run inserts; second identical run changes nothing; changed values →
  revision; missing key → `MissingFromSource`; a response 20%+ smaller → no row marked missing and the sync fails;
  provider failure → stored events and watermark untouched; unknown `InsCode` resolved after an instrument sync.
- **Reference symbols:** for a set of TSETMC symbols agreed with the owner (OQ-205) covering a retained-earnings
  capital increase, a rights issue, a cash dividend, a same-day dividend and capital increase, and a fund unit,
  the adjusted series as of a fixed date matches TSETMC's adjusted price history within 1 rial (or 0.1%) on every
  day of the fixture. Fixtures are public prices saved under `tests/` with their source date; no credentials.
- **Feature 168 switch:** its HV and theoretical price use the adjusted series; across a fixture with a capital
  increase the 90-day HV no longer jumps.
- **Price basis:** both sides / one side / wide spread / stale book / traded today / no trade.
- **Scenarios:** expiry node equals payoff; P&L sign for long and short; fees; caps enforced (422); days-to-reach.
- **Screening:** each filter, sort and tie-breaker deterministic; halted and expired excluded; limit.
- **Behaviour pin:** Feature 168 comparison outputs unchanged after the kernel move (except the documented N(x)
  precision and, if approved, adjusted HV).
- **Integration (PostgreSQL):** migrations, readers, factor job and snapshot job idempotent and restartable.
- **E2E chat:** each intent → capability → payload → billing; switch off → not offered; Telegram text.
- **Architecture:** kernel has no dependencies; analytics use cases reference no AI packages.
- **Frontend:** Vitest per card (content, units, wording ban); browser checks at 320–1280px, both themes, no
  sideways scroll, contrast ≥ 4.5:1, chart alternative text.
- **Performance:** screener over the full market from snapshots p95 < 500 ms; scenario grid < 50 ms.

## 12. Acceptance criteria (draft, per phase)

- AC-01: Every figure is produced by backend code with no LLM call, and the same inputs give the same output
  (repeated-run test).
- AC-02: Black–Scholes price and all five Greeks match the reference values within 1e-3 (Greeks) and 1e-4 (price).
- AC-03: IV round trip recovers σ within 1e-4 on the test grid; no IV is shown when no solution exists, with the
  reason.
- AC-04: HV 30, 60 and 90 (and Feature 168's HV) use adjusted closes from `AdjustedPriceService`; a capital
  increase or cash dividend inside the window does not change HV.
- AC-04a: `AdjPrice` events are stored in their own table; `DailyInstrumentTrades` rows are never modified; a
  repeated sync with the same response changes nothing.
- AC-04b: The adjusted series of each reference symbol matches TSETMC's adjusted history within 1 rial or 0.1%.
- AC-04c: A series as of date A never uses an event with ex-date after A or data dated after A.
- AC-04d: Duplicate, chained, conflicting, revised, missing and greater-than-one events follow section 5.6 and are
  listed by the admin endpoint when they need attention.
- AC-05: Each answer shows its inputs: S and time, price basis, r and its date, HV window, model version.
- AC-06: Intrinsic value, time value, break-even (with fees) and effective leverage are shown for a contract.
- AC-07: A scenario answer returns the P&L grid for underlying change, date and volatility shift; the expiry column
  equals the payoff; grid caps are enforced.
- AC-08: A screen returns at most the limit, filtered and sorted as asked, and shows liquidity and spread columns;
  halted and expired contracts are excluded.
- AC-09: The four chat capabilities answer the example questions with their card and Telegram text; each is
  hidden while its switch is off.
- AC-10: Halted underlyings, stale books, one-sided books and wide spreads are flagged in the answer.
- AC-11: No card scrolls sideways at 320px; contrast ≥ 4.5:1; no recommending words.
- AC-12: Feature 168's answers are unchanged after the kernel move, apart from documented differences.

## 13. Phasing

| Phase | Proposed feature | Scope | User-visible |
|---|---|---|---|
| P0 Foundation | 169 | (1) Read-only checks first: `DEven` boundary (H1/H2) and history coverage per underlying. (2) `AdjPrice` client method, `PriceAdjustmentEvents`, idempotent sync, shared `AdjustedPriceService`, admin endpoints, reference-symbol tests. (3) Kernel (BSM with q, Greeks, IV Newton+bisection, HV 30/60/90, N(x) precision); Feature 168 moved onto the kernel and the adjusted series. (4) Stored open/low/high, band and status; contract term log; risk-free rate history | No (168 HV without adjustment jumps) |
| P1 Contract analytics | 170 | Contract and chain analytics APIs, volatility API; chat `option_contract_analysis`, `option_volatility`; two cards; Telegram text; billing | Yes, behind switches |
| P2 Scenarios | 171 | Scenario API, chat `option_scenario`, payoff chart card | Yes, behind a switch |
| P3 Screening and history | 172 | `OptionDailyAnalytics` job, IV rank, screener API, chat `option_screen`, screen card | Yes, behind a switch |
| Later | backlog | Multi-leg strategies, writer margin, IV alerts, Codal dividends (if needed), holiday calendar, image share | — |

Each phase gets its own Gate A/B (OQ-195). P1–P3 depend on P0; P2 and P3 are independent of each other.

## 14. Risks

- **History length.** If many underlyings have fewer than 91 adjusted closes, HV90 and IV ÷ HV90 are missing; the
  coverage query in P0 decides whether to backfill from the bridge.
- **`AdjPrice` semantics.** The meaning of `DEven` and of rows with equal prices is inferred, not documented; the
  boundary check, per-event verification and reference symbols guard it. A silent change on TSETMC's side shows up
  as `Mismatch` counts, which the sync logs and the admin endpoint lists.
- **Provider availability.** `AdjPrice` shares the TSETMC host that returned 403 from one of two IPs (OQ-171); a
  failed sync keeps the last good events, and the provisional factor covers a lagging ex-date.
- **Illiquid contracts.** IV from a single trade or a wide book is noise; the price-basis rule and flags must stay
  visible.
- **Advice perception.** Theoretical "cheap/expensive" differences can read as recommendations; wording and
  disclaimers are tested.
- **Model fit.** Price bands, queues and no short selling make BSM assumptions weak; the answer states the model and
  its assumptions.
- **Load.** Full-market IV solving per request is avoided by snapshots and caps.

## 15. Open questions (also in `specs/open-questions.md`)

All answered on 2026-11-29: the owner accepted every agent proposal below (OQ-199 and OQ-203 with the notes shown).

| ID | Question | Agent's proposal |
|---|---|---|
| OQ-189 | Exercise style, settlement, and how the exchange adjusts contracts for capital increases and cash dividends | European, physical; rely on adjusted terms from `Option()` and log them; model dividends only if contracts are not adjusted for them — owner or a regulation reference to confirm |
| OQ-190 | Source and upkeep of the risk-free rate | Keep 41.5% effective (OQ-178) as the first dated row; DataAdmin updates it (monthly) with a named source such as the treasury bill (اخزا) yield or fixed-income fund yield |
| OQ-191 | Time conventions | T in calendar days ÷ 365, volatility annualised with 240 trading days (as today) |
| OQ-192 | Market price for IV and the difference | Mid when both sides exist and spread ≤ 10%; else today's last trade; else none |
| OQ-193 | The request's "identify trading opportunities" against the no-recommendation rule | Keep the rule: neutral screening and comparison, no buy/sell signals, banned words stay |
| OQ-194 | Show risk-neutral probability of expiring in the money (N(d2))? | Not in v1; it reads as a forecast |
| OQ-195 | One umbrella spec or one feature per phase | Separate features 169 (P0), 170 (P1), 171 (P2), 172 (P3), each with its own gates |
| OQ-196 | Credits per answer | 1 credit per answer that produced figures, per capability; screen 1 credit |
| OQ-197 | Persist history (OI, IV, spread) | Yes, the daily snapshot in P3; no full order-book history (closes OQ-170 as "not needed") |
| OQ-198 | LLM-written explanation of results | Not in v1 (deterministic text); later behind a switch with the number validator |
| OQ-199 | Feature 168 HV on adjusted closes after P0 | **Answered by the owner on 2026-11-29: yes, replace the unadjusted source in Feature 168.** |
| OQ-200 | Scenario positions in v1 | Single long/short call or put and covered call; spreads and other strategies later |
| OQ-201 | Writer margin and short-position capital | Out of scope for v1 |
| OQ-202 | Screener universe and freshness | All underlyings with listed options; intraday screen uses the latest book with the 168 freshness rule over the latest snapshot; results ≤ 50 |
| OQ-203 | Meaning of `AdjPrice.DEven`: last day before the event (H1) or the ex-date (H2) | **Answered: `DEven` is the adjustment date (yyyyMMdd, no time); the read-only data check fixes the side (≥ 99% matches), stop and ask if neither reaches it.** |
| OQ-204 | Adjustment factors greater than 1 (capital decrease, reverse split) | Apply only when the `PriceYesterday` cross-check confirms them, up to 20; otherwise reject and list for review |
| OQ-205 | Reference symbols and the reference adjusted series for the tests | Owner names about five symbols (retained-earnings capital increase, rights issue, cash dividend, same-day dividend and capital increase, fund unit); their adjusted history is exported from tsetmc.com as test fixtures |
| OQ-206 | `AdjPrice` flows to sync | 1, 2 and 4 (TSE, IFB, IFB base); 3 (derivatives) not needed because contracts are adjusted through their terms; check that fund units used as underlyings appear in these flows |
