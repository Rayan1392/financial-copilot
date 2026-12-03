# Design Proposal: Fund Holders Answers («کدام صندوق‌ها X دارند؟»)

Status: Gate A: Approved by Kamran on 2026-12-03, with the proposals of OQ-321 – OQ-325

## Feature Folder

`180-fund-holders-answers`

## Layers / Area

Layers: backend · database · frontend · telegram-gateway (text answer only)
Area: AI · FinancialData · Conversations

## Priority / Complexity

P1 · L

## Depends On

- 179-fund-portfolio-answers (monthly reports, released v1.48.0; BUG-092 matching v1.49.0)
- 178-chat-question-understanding (LLM interpretation of the question, capability registry)

## Goal

The owner will import the monthly reports of all funds. Users then ask about one share across all funds, in their own words:

- «چند صندوق فولاد دارند؟» · «کدام صندوق‌ها فملی دارند؟»
- «کدام صندوق‌ها در سه ماه اخیر وارد شستا شدند؟» · «چه صندوق‌هایی از خودرو خارج شدند؟»
- «صندوق‌ها این ماه وبملت خریدند یا فروختند؟»

The share names are examples: any listed share works. The model from Feature 178 understands the question; there is no fixed phrase list. The answer covers at most the last six months on file.

## Discovery

- **Data.** `FundEquityPositionSnapshots` (Beginning and Ending rows, quantity, value, weight in percentage points) and `FundEquityPeriodActivities` (purchase cost, sale proceeds, classification) hold every line of every imported report, with `FundId`, `PeriodEndDate` and a nullable `TradingInstrumentId`. Only active reports count (`FundPortfolioReports.IsActive`).
- **Lines without an instrument.** An unresolved line has `TradingInstrumentId = null`; an admin mapping in `FundPortfolioGovernedMappings` (normalized name → instrument) is applied when the card is read, not written back to old rows.
- **One share, several rows.** IRO1/IRO3 lines and other boards of one issuer share ISIN characters 5–8; `TradingInstruments.NormalizedCompanyId` links instruments to `Companies`. The fund lines live in `FinancialProviderDbContext`, the catalog in `FinancialIngestionDbContext`: two queries, no cross-context join.
- **Indexes.** Snapshots and activities have `(TradingInstrumentId)` alone and `(FundId, PeriodEndDate, …)`; no `(TradingInstrumentId, PeriodEndDate)`. The old v1 `QueryCompanyHoldingsAsync` filters on `ExternalCompanyId`, which the 179 import never sets: not reusable.
- **Card logic.** `FundPortfolioCardBuilder.Build` merges lines per security and classifies with `FundHoldingChange.Classify`; it works on one report. The new query reuses the domain rule, not the builder.
- **Routing.** In `ConversationDialogueGate.PrepareAsync` fixed matchers run first (fund portfolio among them); the Feature 178 hybrid interpreter runs only when none matched. A capability reaches the model only when it is an enabled registry entry that is not `GateRoutedOnly` (`fund_portfolio` is gate-only today). The model returns capability codes, entity mentions, `period` + `periodCount` and `operations`; its `intent` and `metricHints` are dropped.
- **Entity.** The resolver gives the company (`Companies.Id`) and display symbol, not a `TradingInstrumentId`; the capability maps company → instruments.
- **Billing / switches.** Credits are settled from the answer's completion status (fund portfolio: 1 credit, no data free); each route has an availability switch in `ChatCapabilityAvailability`.

## Proposed Design

### 1. Questions supported (one capability, six measures)

| Measure | Typical questions | Answer |
|---|---|---|
| `holders` | «چند صندوق X دارند؟»، «کدام صندوق‌ها X دارند؟»، «X در پرتفوی کدام صندوق‌هاست؟» | Funds holding X in their latest report in the window: count, list by weight in the fund, value, share count. |
| `top_holders` | «بیشترین وزن X در کدام صندوق است؟»، «کدام صندوق بیشترین X را دارد؟» | Same list, sorted by weight (or by value / share count when the question says so). |
| `entries` | «کدام صندوق‌ها وارد X شدند؟»، «چه صندوق‌هایی X را تازه خریدند؟» | Funds whose line went from 0 to > 0, with month and weight after entry. |
| `exits` | «کدام صندوق‌ها از X خارج شدند؟»، «چه صندوق‌هایی X را کامل فروختند؟» | Funds whose line went to 0, with month and sale amount. |
| `buyers` / `sellers` | «کدام صندوق‌ها X خریدند / فروختند؟»، «سهمشان را زیاد / کم کردند؟» | Funds with increases (entries included) or decreases (exits included), with change in share count and amounts. |
| `overview` | «صندوق‌ها با X چه کردند؟»، «وضعیت X در صندوق‌ها»، «روند تعداد صندوق‌های دارندهٔ X» | All of the above in one card: holders per month, entries, exits, net buy/sell per month. |

The measure tells the card which list to show first; the card always carries the others (folded), so a follow-up question is rarely needed.

### 2. Window

- At most the last **6** report months on file. A longer request is capped at 6, and the answer says so.
- Default without a named window: **holders and top holders: the latest month**; **entries, exits, buyers, sellers, overview: the last 3 months** (OQ-321).
- Months follow the Jalali month of `PeriodEndDate`. «این ماه» means the latest month on file, not today's month.
- A fund that has not filed the latest month is shown with its own latest month («آخرین گزارش: مهر»).

### 3. Security identity

- The question's company (resolver output) maps to its ordinary-share instruments: `TradingInstruments` with `NormalizedCompanyId = company` and ISIN `IRO…` (all boards and IRO1/IRO3 lines of the issuer).
- Fund lines count when their `TradingInstrumentId` is one of them, or when the line is unresolved and an admin mapping points its normalized name to one of them.
- Rights (حق تقدم) and other lines of the issuer are not counted in slice 1 (OQ-324).

### 4. Routing (Feature 178)

- New registry capability `fund_holders` (not `GateRoutedOnly`), with Persian aliases and examples for every measure, so the model sees it in its prompt.
- Required slot: the company/symbol. Optional: period (`LastAvailableMonths` + count), measure.
- The measure travels in the proposal's `operations` (values `holders`, `top_holders`, `entries`, `exits`, `buyers`, `sellers`, `overview`); its validation is done in the capability, unknown values fall back to `overview`.
- **Deterministic fallback** for when the model times out or is off: a small rule set (a fund word in the plural or «صندوق» with «کدام / چند / چه», a holding or movement verb, one resolved symbol). The fixed `fund_portfolio` matcher must not take «کدام صندوق‌ها …» questions: it keeps matching only a fund alias.
- Mistyped symbols are corrected by the 178 resolver as today.

### 5. Query and data

- Application port `IFundHoldersQuery` (one security set, window) → per fund and month: beginning and ending quantity, ending weight and value, purchase cost (bonus excluded), sale proceeds. The domain rule `FundHoldingChange.Classify` gives the change per fund and month.
- Infrastructure adapter over `FinancialProviderDbContext`, two steps: instruments from the ingestion catalog, then the fund lines of active reports in the window.
- Migration: indexes `(TradingInstrumentId, PeriodEndDate)` on `FundEquityPositionSnapshots` and `FundEquityPeriodActivities`. No new table. (Migrations run at API start; the owner acknowledges before release.)
- Fund identity (symbol, official name) from `InvestmentFunds`.
- Bounded: at most 6 months; rows grouped per fund in memory (a few hundred funds × 6 months).

### 6. Card `FundHoldersCard`

Same visual language as the redesigned changes board (179 change `changes-board`).

1. Header: «صندوق‌ها و فولاد — سه ماه اخیر (شهریور تا آبان ۱۴۰۵)», and the coverage line «بر اساس گزارش ۴۲ صندوق؛ ۳۸ صندوق گزارش آبان را دارند».
2. Tiles: funds holding X now (with change over the window), entries, exits, net purchase − sale (میلیارد تومان).
3. Holders per month: small bars, one per month.
4. The list of the asked measure first, large fund symbols, green/red with icon and word:
   - holders: fund, weight of X in the fund, value, share count;
   - entries / exits: fund, month, weight after entry or sale amount.
5. The other lists folded below («ورود (۵)»، «خروج (۳)»، «دارندگان (۳۸)»).
6. Click on a fund: details inline (share count per month in the window, weight, purchases, sales) and a button «پرتفوی کامل این صندوق», which asks the fund portfolio question (charged as a normal question).
7. Source line: «گزارش‌های ماهانهٔ صندوق‌ها؛ وضعیت لحظه‌ای نیست». No advice wording.
8. Text answer (Telegram and fallback): one paragraph with the count, the top three funds and the entries/exits.

### 7. No data, billing, switch

- No fund holds X in the window: one sentence with the coverage («در گزارش‌های ۴۲ صندوق ثبت‌شده، در سه ماه اخیر هیچ صندوقی فولاد نداشت»). Free.
- Not a listed share (a bond, a fund unit): «این پرسش فعلاً برای سهم‌های بورسی پاسخ داده می‌شود». Free.
- A card with rows: 1 credit (like the fund card).
- Switch `FundHoldersAnswers:Enabled`, off by default; the owner turns it on after release.

### 8. Slices

- **Slice 1** (this proposal): everything above.
- **Slice 2** (later, own plan): questions without a share («صندوق‌ها این ماه بیشتر چه خریدند؟»، «پرطرفدارترین سهم بین صندوق‌ها»), filters by fund type («صندوق‌های اهرمی»، needs a fund category source), two shares compared (OQ-322, OQ-323).

## Alternatives Considered

- **Fixed phrase rules only** (like `fund_portfolio`): fast and free of model cost, but the owner asked for question understanding without listing every phrase. Kept only as the fallback.
- **A table of per-security monthly aggregates filled at import**: faster reads, but a second copy of the facts to keep in step with mappings and replaced reports. Not needed at this size; revisit if reads are slow.
- **Grouping by `ExternalCompanyId`** (v1): never filled by the 179 import.

## Risks

- **Coverage.** Answers are only as complete as the imported funds; the coverage line is always shown.
- **Old unresolved lines.** Lines mapped after import are found through the mapping table; a line never mapped is not counted (shown in the coverage line as «n ردیف بدون نماد»).
- **Routing collisions.** A share name that is also a fund alias, and the fixed matchers before the model (fund portfolio, symbol snapshot, production/sales): covered by routing tests.
- **Model cost and latency.** One interpretation call as for any 178 question; no extra call.
- **Billing before routing.** The reservation tariff is chosen before the capability is known (OQ-316); the settlement uses the answer's status.

## Open Questions (proposed for `specs/open-questions.md`)

| Id | Question | Proposal |
|---|---|---|
| OQ-321 | Default window when the question names none. | Holders: latest month; movements and overview: last 3 months; never more than 6. |
| OQ-322 | Questions without a share (market-wide fund flows). | Slice 2. |
| OQ-323 | Filters by fund type (equity, leveraged, mixed, fixed income). | Slice 2, after a fund category source is chosen. |
| OQ-324 | Rights (حق تقدم) of the share. | Not counted in slice 1; mentioned in the details when a fund holds them. |
| OQ-325 | Click on a fund. | Inline details plus «پرتفوی کامل این صندوق» (charged as a normal question). |
