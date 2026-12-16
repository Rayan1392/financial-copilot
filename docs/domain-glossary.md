# Domain Glossary

## Core Concepts

### Conversation

A user-visible AI chat session that contains Messages and may invoke different backend tools over its lifetime.

### Message

A user or assistant entry persisted within a Conversation. A user Message is submitted through the AI facade and the assistant Message stores the resulting Explainable Answer.

### Active Report

The newest supported financial report (quarterly income statement, balance sheet or company monthly sales report) answered in a Conversation, while no later turn has moved the Conversation to another topic. It is derived from persisted assistant messages; its data stays in the assistant message that showed it (Feature 162).

### Symbol-Grounded Fallback

Answering a question that names one company and that no capability answers, from that company's quarterly income statement, with one bounded model call (Feature 163). The statement is not shown to the user.

### Grounding Report

The quarterly income statement a Symbol-Grounded Fallback answer was written from. It is stored hidden with the answer and is the Active Report for later Report Discussion turns.

### Report Discussion

Answering a question about the Active Report from that report's own facts and deterministic calculations, in the same Conversation, with one bounded model call. Not to be confused with follow-up suggestions (the suggested-action chips under an answer). A Report Discussion turn that needs other data hands the turn back to normal routing (Feature 162).

### همت (Hemat)

One thousand billion toman (10¹² toman, 10¹³ rial). Grounded report answers (Report Discussion and Symbol-Grounded Fallback) write a monetary amount in همت from 1,000 billion toman upward and in میلیارد تومان below that. The server converts the values before the model sees them (`ReportDisplayUnits`); stored reports keep their source unit (162 change `analytical-answer-and-report-score`).

### Report Score (امتیاز گزارش)

A 0–100 evaluation of the newest period of a quarterly income statement, given only when the user asks for an overall analysis of the report or the company's performance. The model returns the number using a fixed rubric (revenue growth 25, profitability 30, quality of earnings 25, consistency 20); the server writes the score line and the sentence that it is not a buy or sell recommendation. It is never given for price, valuation or buy/sell questions (162 change `analytical-answer-and-report-score`).

### Grounded Analysis (تحلیل مستند)

A Report Discussion or Symbol-Grounded Fallback answer written by the analysis model (`gpt-6.2-sol`) under one Analysis Depth, with or without Web Search, and charged at the Fixed Analysis Tariff. Report figures still come only from report facts and deterministic calculations. Behind `GroundedAnalysis:Enabled`; with the flag off the earlier Report Discussion path runs (162 change `sol-deep-analysis-web-search`).

### Analysis Depth (عمق تحلیل)

Simple (ساده) or Deep (عمیق); the default is Deep. A depth selects a technical profile (reasoning effort, output and input budgets, timeout, maximum web searches) in `GroundedAnalysis:Profiles`. The profile never sets the price.

### Web Search (جست‌وجوی وب)

The user's switch, on by default, that lets a Grounded Analysis consult web sources (at most 1 search for Simple, 2 for Deep). Every external number in the answer carries a `[Wn]` marker and must match a source the model actually consulted, with a publication date; the source is shown at the end of the section that uses it. Web content is data, never instructions. A turn that Report Discussion hands back to normal routing never uses the web.

### Fixed Analysis Tariff (تعرفهٔ ثابت تحلیل)

The credits charged for one answered Grounded Analysis: Simple 8, Simple + web 12, Deep 16, Deep + web 25 (`GroundedAnalysisPricing:Credits`). The backend is the only price source; a client sends the choice and the pricing version, never an amount. Non-answers cost 0 and Max users are not charged. Changing the amounts is an owner decision (`docs/grounded-analysis-operations.md`).

### Analysis Offer (پیشنهاد تحلیل)

What a Feature 163 question gets instead of an immediate answer: the original non-answer, the four tiers with their credits, and «تحلیل کن» / «انصراف». Nothing runs and nothing is reserved until the user presses «تحلیل کن»; the offer is single-use and expires after `GroundedAnalysis:OfferLifetimeMinutes`. Its action ids are `ga1:{offerId}:confirm|cancel`; a typed «بله» never confirms it.

### Score Reason (دلیل امتیاز)

One sentence after the Report Score naming the main strengths and weaknesses behind it, without numbers. A reason with a digit, or an empty one, is left out and the score stays.

### AI Query Orchestrator

The Application-layer coordinator behind `POST /api/ai/v1/query`. It performs Intent Detection, Tool Routing, use-case execution, Usage Accounting, and Conversation persistence.

### Scanner Tool

The internal use case selected when a Message requests financial screening. The React UI does not call it directly.

### Symbol

A tradable stock ticker in the Iranian capital market.

### Company

The legal entity behind one or more symbols.

### Symbol Catalog (فهرست نمادها)

The in-memory list of the companies a chat question can name: each company's symbols, names and provider tier, read from `Companies` and refreshed on an interval (Feature 178). A word of a question is a company mention when the catalog knows it, wherever it stands in the sentence. Owner: `ISymbolCatalog`; matching: `SymbolCatalogMatcher`.

### Symbol Correction (اصلاح نماد)

Reading a mistyped symbol as the symbol it is one typing slip away from («ثبهسار» → «ثبهساز»): same length, one substitution between confusable letters or one swap of neighbouring letters, exactly one such symbol, and no other symbol one edit away (Feature 178, `SymbolCorrectionPolicy`). The answer says what was assumed. A typo that does not meet the rule is answered with "did you mean" candidates instead. When the model names one of those candidates, it becomes the first button; the model never corrects on its own (Feature 178 slice 2, OQ-314).

### Question Rewrite (بازنویسی پرسش)

One retry of a chat question that was not understood (no capability recognized, or a company the catalog does not know and has no close symbol for): the model rewrites it once into the wording of a supported capability («فولاد چه خبر؟» → «روند فروش فولاد»), and the rewrite is used only when it keeps the question's symbols and adds none (Feature 178 slice 2, `IQuestionRewriteProvider`, `QuestionRewriteValidator`). An answer computed for a rewrite says how the question was understood («پرسش را این‌طور فهمیدم: «…»»). Never twice in one turn, never on a pending question or a button reply. Feature 189: the rewrite is also offered the gate-routed answers available now (**rewrite targets**: each one's Persian wording and meaning words, `CapabilityDefinition.RewriteHints`), so «بزرگان بازار در حال خریدن کدام سهام ارزان هستند؟» can become «کدام سهامداران عمده سهام سه‌سبز خریدند؟»; only that answer's fixed rules accept the rewrite. It also runs when the model's answer needs a share and none is named, and on stock-screener turns, where it is kept only when a rewrite target takes it. BUG-117: it also runs when the model's answer would ask for more input (a needed detail is missing or unclear) and the question names no exact share (`needs_input`); this rewrite too is kept only when a rewrite target takes it. BUG-124: a first model answer cut off at the output-token limit (`ModelOutputTruncated`) no longer blocks the rewrite; a timeout or provider error still does.

### Askable Question Catalog (فهرست پرسش‌ها)

The one list of questions the assistant answers now (Feature 183, `AskableQuestionCatalogContent`, `IAskableQuestionCatalog`). A **topic** («صندوق‌ها», «تولید و فروش») groups **questions**. A question has a display text, the exact text sent to the assistant, and at most one **slot** (symbol, fund or contract) with an example value. A question is listed only while its capability is enabled and available, and is «تازه» for 30 days from its release date. The web and phone new-chat pages, the Telegram bot (`/ask`) and the assistant help reply read this catalog; nothing else lists questions. A new answer type is announced by adding one question to the catalog content.

### Industry

The sector or industry classification of a company.

### Financial Statement

A periodic company report published for 3, 6, 9, or 12 months. Used for income statement, balance sheet, cash flow, and derived ratios.

### Operating Cash Flow (جریان خالص نقد عملیاتی)

For Codal cash-flow statements, the reportable operating cash flow is derived as item 122 (cash provided by operating activities) minus item 121 (cash paid for operating activities). Item 128 is retained as a cross-check when present; it is not the source for the displayed operating total.

### Free Cash Flow (جریان نقد آزاد)

Cash flow remaining after eligible capital expenditure is deducted from operating cash flow. A report must identify the selected capital-expenditure lines and must not treat operating cash paid (item 121) as capital expenditure.

### Codal Presentation Basis (مبنای ارائه کدال)

The presentation basis identifies which Codal statement template, scope, currency scale, and line-item definitions apply. Banking and general-company statements use their registered templates; values are compared only when their scope and scale are compatible.

### Foreign-Exchange Effect (اثر تغییرات نرخ ارز)

The separately reported effect of exchange-rate changes on cash and cash equivalents. It is shown as a distinct reconciliation step and is not classified as operating, investing, or financing cash flow.

### Monthly Production and Sales Report

A monthly report mostly relevant to production companies. Contains production volume, sales volume, sales amount, and product-level breakdowns.

### Monthly Activity Signal (سیگنال گزارش ماهانه)

A large change found in one company's single-month production and sales report (Feature 175): company sales amount, production quantity or sales quantity of a major product, or a new product. It is computed once per accepted report revision, the same for every user. A change is a ratio to the average of the previous 12 months; a rise to 2x and a fall to 1/2 are equally large. Level `Big` is sent in both alert modes, level `Important` only in the wider one.

### Monthly Portfolio Disclosure (صورت وضعیت پرتفوی ماهانهٔ صندوق)

The monthly Excel workbook an investment fund publishes on Codal (Feature 179): for each holding, the share count and cost at the start of the month, the purchases and sales during the month, and the count, value and weight at the month end; plus fund units, fixed-income securities and bank deposits. A data admin imports it by hand. Only one report per fund and month is active; a newer import of the same month replaces it as a new revision. It is a monthly disclosure, not the fund's live position.

### Fund Alias (نام دیگر صندوق)

A name users type for a fund in chat, such as «اهرم» or «مفید اطلس» (Feature 179). The fund's symbol and official name are aliases too. Aliases are normalized the way holding names are (ي/ك, ZWNJ, spaces) and are unique across funds.

### New Entry and Full Exit (ورود و خروج کامل)

Changes of one holding within a monthly portfolio disclosure (Feature 179). A **new entry** is a holding with no shares at the start of the month and some at the end. A **full exit** is a holding with shares at the start and none at the end. A holding held at both ends is an **increase**, a **decrease** or **unchanged** by its share count.

### Fund Holders of a Share (دارندگان صندوقی سهم)

The funds whose monthly portfolio disclosures show one company's ordinary shares (Feature 180). A fund **holds** the share when its latest active report in the asked window ends the month with some shares. Lines of the company's instruments (IRO1 and IRO3) are summed per fund and month; rights (حق تقدم) are not counted (OQ-324). A fund **entered** or **left** the share in the window when one of its months there was a new entry or a full exit; it **bought** or **sold** when its purchases or sales in the window were above zero. The window is the last 1–6 months of stored reports, three by default. A fund that did not file the latest month is shown with its own latest month.

### Fund Category (دستهٔ صندوق)

The kind of a fund by what it holds (Feature 187): سهامی عادی, سهامی شاخصی, بخشی, اهرمی, مختلط, درآمد ثابت, تضمین سرمایه, طلا, نقره, کالایی, املاک, جسورانه, خصوصی, فراصندوق, پروژه, or «نامشخص» while the evidence is not enough. One owner: `FundCategory` in `Domain/Financial/FundCatalog`; the stable code («fixed-income») is stored and sent to clients. A fund's category comes from the words of its exchange name, then its official (Codal) name, then the provider's fund type, then its latest stored portfolio («کالای» funds by their gold and silver certificates; a kindless name with shares at 70% or more of total assets is سهامی عادی). A data admin's choice, made with a reason, is never overwritten by a later automatic run. Board copies of one fund («اهرم», «اهرم2») are one fund.

### Fund Total Assets (کل دارایی صندوق)

The «جمع کل دارایی‌ها» of a fund's latest Codal monthly portfolio report (`FundPortfolioReports.TotalAssetsAmount`), in rial; shown in میلیارد تومان (Feature 209). It is monthly, never a live NAV. The **total assets of a fund category** is the sum over the category's funds whose latest report ends within 62 days of the category's newest report (OQ-548); funds without such a report are named as outside the sum. Not the same as the fund list's «ارزش بازار» (last price × registered units).

The **fund types comparison** (Feature 211) puts each type's total assets side by side, each computed exactly as the one-type sum (its own 62-day window), with its share of the compared total and its coverage («x از y صندوق»). The **fund types list** shows the type titles in four reader groups (سهامی، درآمد ثابت و مختلط، کالایی، سایر); that grouping belongs to the answer, not to `FundCategoryFamily`.

### Bonus Shares (سهام جایزه)

Shares a fund receives from a capital increase out of the company's reserves. In a monthly portfolio disclosure they appear as a purchase with zero cost (OQ-310). They are not counted in the fund's purchases of the month. A partly paid line («۵۰٪ تادیه») is shown under its main symbol once a data admin links it.

### Market Median (میانهٔ بازار)

The median, over all evaluated companies of a Jalali month, of sales amount divided by the company's own 12-month average. Company sales amount is measured relative to it, which removes inflation and common seasonality. Until thirty reports of a month exist, the previous month's median is used.

### Non-Product Line (ردیف غیرمحصولی)

A line of a monthly report that is not a product: service income («… درآمد ارائه خدمات», which holds «سود سرمایه گذاریها»), sales returns («… برگشت از فروش»), investment profit and other income. Left out of every figure of Feature 175. Export lines and toll manufacturing («کارمزدی») are products.

### Alert Mode (حالت هشدار)

A user's choice of which reports are announced: «جهش‌ها و افت‌های بزرگ» (`BigMoves`: sales amount at 2x or 1/2, production at 3x or 1/3, a new product with 10% of the month's sales) or «همهٔ تغییرات مهم» (`AllImportantChanges`: from 1.5x, sales quantity included, a new product with 2%).

### Spending Cap (سقف مصرف ماهانه)

The most credits a user's monthly activity alerts may use in one Jalali month. At the cap, messages stop until the next month and the user is told once, free of charge.

### Alert Delivery (ارسال هشدار)

One monthly activity alert sent to one user for one report: a company, a period and a reason (the first message, or a correction). Feature 175, slice 1: a queued Telegram message, charged after it is delivered. Slice 2 (`MonthlyActivityAlerts:InAppEnabled`): a message in the user's «پیام‌ها» inbox, charged when written; the Telegram copy, if the user has a link, is a free addition whose delivery is not checked.

### System Thread (رشتهٔ سیستمی)

A conversation in «پیام‌ها» written by Sapio itself, not by a staff member or the user: one per tenant, recipient and thread key, replies off, never shown to the staff queue. The monthly activity alert thread is the first user of this mechanism.

### Period

A financial or reporting interval.

Supported period types:

- Monthly
- Quarterly
- Semi-annual
- Nine-month
- Annual
- Trailing twelve months
- Latest available period

The financial Domain represents latest-month and latest-quarter requests as selectors. A selector must be resolved to a closed reporting period before period comparison is calculated or a derived metric result is retained as evidence.

### Growth

A percentage change between a current period and a comparison period.

Examples:

- latest quarter vs same quarter last year,
- latest month vs previous month,
- latest month vs same month last year,
- latest 3-month period vs previous 3-month period.

The reusable Domain comparison policy supports year-over-year comparisons for closed periods and month-over-month comparisons for monthly reports. Derived metric calculation execution remains outside the Domain model.

For semantic resolution of latest-quarter net profit growth, quarter-over-quarter is represented explicitly as a candidate alongside year-over-year. If the user has not identified the comparison basis, the semantic resolver returns ambiguity rather than silently choosing either candidate.

### Net Profit Growth

Growth in net profit for a financial statement period. Default comparison for quarterly statements should be YoY unless the user asks otherwise.

### Sales Growth

Growth in sales amount. For monthly production/sales reports, default comparison should be YoY if the phrase is "last month sales growth" and MoM if the user says "compared to previous month".

### P/E

Price to Earnings ratio.

Recommended calculation policy:

- Prefer TTM earnings if available.
- Fall back to latest annual EPS only when TTM is not available.
- Persist calculation policy and show it in explanation.

### P/S

Price to Sales ratio.

Recommended calculation policy:

- Prefer TTM sales.
- Use latest market cap divided by TTM sales.
- Persist calculation policy and show it in explanation.

### Explainable Answer

Every Scanner Tool answer should include:

- matched conditions,
- actual metric values,
- periods used,
- source report date,
- calculation policy,
- data freshness,
- Confidence Score.

### Data Citation

Traceable source metadata attached to an Explainable Answer, including provider, report date, and relevant freshness timestamp.

### Confidence Score

A policy-defined confidence value reflecting interpretation and data sufficiency. It must not substitute for deterministic financial calculation.

### Usage Accounting

The record of credits/cost units and outcome associated with executing an AI facade request for a user or API client.

### Financial Metric Definition

A stable semantic identity and governed meaning for a metric, independent from source-provider fields, database columns, prompt terminology, or UI wording.

### Metric Code

A canonical executable identifier for a Financial Metric Definition, for example `NET_PROFIT_GROWTH_YOY`, `NET_PROFIT_GROWTH_QOQ`, or `PE_TTM`. Scanner plans and calculated evidence use this identifier rather than raw language or provider fields.

### Metric Version

An auditable revision of a Financial Metric Definition. Historical calculated values and explanations retain the metric version that governed them.

### Metric Calculation Policy

A deterministic, versioned policy defining how a metric is calculated, what periods/dependencies are required, and what fallback or missing-data behavior applies.

### Financial Observation Quality

Source observations and derived metric evidence can carry nullable values plus explicit missing-data or stale-data warnings, together with observation and synchronization timestamps.

### Metric Alias

A Persian, English, or alternative financial term that resolves to a governed Financial Metric Definition when its meaning is unambiguous.

### Derived Feature

A deterministic or explicitly governed computed signal based on metrics or observations, such as future momentum, liquidity, or earnings-quality scores. It is separate from a raw financial metric and can be snapshotted/versioned for future intelligence use cases.

### AI Evaluation Dataset

An internal versioned collection of Golden Questions and expected outcomes used to measure interpretation, explanation, and workflow changes over time.

### AI Execution Trace

Correlated operational telemetry across an AI query workflow, tool calls, provider attempts, timing, errors, and usage facts, subject to tenant and privacy controls.

### Conversation Memory

Optional context that may be supplied to future orchestration beyond persisted chat history. Durable or sensitive memory requires consent and does not replace authoritative user, portfolio, or billing records.

## Metric Families

### Valuation Ratios

- P/E
- Forward P/E / Forward P/S (provider): تحلیل‌اپ's own forward ratio of a gauge, the `forward` member of the gauge
  response, stored per gauge and shown on the card as «P/E آینده‌نگر» / «P/S آینده‌نگر». It has priority over the Sapio
  estimate
- Forward P/E / Forward P/S (Sapio estimate): Sapio's own forward estimate of a gauge ratio, method `sapio-1`
  (12 months of sales × the 4-month year-over-year growth, median of 8 quarterly net margins), always labelled
  «(برآورد ساپیو)» and never the provider's figure; see `docs/providers/cyclicalwaves-v2/README.md`
- P/S
- P/B, future phase
- EV/EBITDA, future phase if enterprise value data is available

### Profitability

- Net profit
- Gross profit
- Operating profit
- EPS
- Gross margin
- Operating margin
- Net margin
- ROE, future phase
- ROA, future phase

### Sales and Production

- Monthly sales amount
- Monthly sales volume
- Production volume
- Product-level sales
- Product-level production
- Average selling price
- Company unit (واحد مبنای شرکت): the one measurement unit of a company's monthly production and sales totals: among its units with a production quantity in the two-year window, the one with the largest absolute sales amount. Units are never converted, and amounts of money are not units
- Monthly production quantity (مقدار تولید): sum of `ProductionQuantity` over the month's product rows in the company unit. Nulls are not added; all null is missing («—»), not zero. It can count a product that is the raw material of another product of the company
- Monthly sales quantity (مقدار فروش): the same sum of `SalesQuantity`, returns included. It is a quantity, not the sales amount (مبلغ فروش) of the sales chart

### Financial Health

- Debt ratio
- Current ratio
- Cash flow from operations
- Inventory growth
- Receivable growth

This list is illustrative only. EPS, P/E, margins, growth measures, and cash-flow measures are examples, not the full financial domain. The platform's semantic metric catalog is extensible and versioned; it must not be treated as a closed hardcoded list. Scanner parsing resolves supported Persian/English terminology through metric aliases into canonical metric codes, and derived calculations/explanations retain the selected definition and calculation-policy version.

## Company Resolution and Monthly Coverage

- **Canonical company row:** the `NoavaranCurrentApi` row for a ticker, preferring one inside the eligible universe.
- **Eligible universe:** companies selected by `NoavaranCompanyScope` (no rights rows, three primary markets).
- **Monthly route:** the endpoint assigned to a company's `ReportingType`.
- **Monthly coverage:** whether a company can have persisted monthly data: has route, no route, outside scope, or unknown.

## Option Market (Feature 167)

- **Option contract (قرارداد اختیار معامله):** a listed contract on one underlying share with a fixed strike price, expiry date and contract size. It is a trading instrument of its own.
- **Call (اختیار خرید):** the right to buy the underlying at the strike price. Symbols start with ض.
- **Put (اختیار فروش):** the right to sell the underlying at the strike price. Symbols start with ط.
- **Underlying (دارایی پایه):** the share the contract is written on.
- **Strike price (قیمت اعمال):** the price per share at which the option is exercised.
- **Expiry (سررسید):** the last day the contract exists, as the provider sends it (`ExpiryDate`); a contract past its expiry is not part of a chain. It is not a cash settlement date, and no settlement date is derived from it.
- **Exercise request (درخواست اعمال):** the holder's request for cash or physical settlement within the deadline. Exercise is not automatic: without a request even an in-the-money contract may expire unexercised.
- **Physical settlement (تسویهٔ فیزیکی):** at the contract's physical expiry, on the holder's request, without the writer's consent, for an in-, at- or out-of-the-money contract. Money: strike × contract size × quantity; shares: contract size × quantity.
- **Cash settlement (تسویهٔ نقدی):** usually one business day before the physical expiry, only in the money, needs the holder's request and the writer's consent. Amount: the in-the-money difference of the settlement price and the strike × contract size × quantity; no share moves. Not modelled: the date and the settlement price have no source here. The date is a separate concept from the physical settlement date and comes from the contract specifications and exchange notices. The premium is not part of either settlement amount.
- **Writer default (نکول):** the writer not fulfilling a physical settlement; the unfulfilled part and the penalty follow the exchange rules and differ from cash settlement. Not modelled.
- **Contract size (اندازه قرارداد):** shares covered by one contract.
- **Open interest (موقعیت‌های باز):** contracts currently open.
- **Order-book level:** one price step of resting orders, 1 (best) to 5, with bid and ask price, volume and order count. A side without an order is absent, not zero.
- **Best bid / best ask (بهترین تقاضا / بهترین عرضه):** level 1 of the order book.
- **Option chain (زنجیره اختیار):** the calls and puts of one underlying and expiry, listed by strike.
- **Effective purchase cost:** strike price + best ask of a call; the cost per share of buying the call and exercising it.
- **Premium over spot:** (effective purchase cost − underlying last price) ÷ underlying last price.
- **Call exercise ranking:** the calls of one underlying and expiry ordered by ascending effective purchase cost. A call is ranked only when its best ask has volume for the requested number of contracts and the order book was observed in the underlying's latest trading session.
- **Fill price:** the volume-weighted price of buying (ask side) or writing (bid side) a number of contracts across order-book levels 1 to 5. A contract is fillable when those levels hold that many contracts.
- **Intrinsic value:** for a call, underlying price − strike when positive, otherwise zero.
- **Time value:** fill price − intrinsic value.
- **Implied annual rate:** time value ÷ strike × 365 ÷ days to expiry, for an in-the-money call: the yearly price of deferring the strike payment until expiry.
- **Simple leverage (اهرم ساده):** underlying price ÷ fill price of the call (Feature 168), or ÷ the price basis (Feature 170). Feature 168 labelled it «اهرم» until Feature 170.
- **Effective sale price:** strike after exercise fee and transfer tax, minus the price paid for the put; what a share is sold for through the put.
- **Covered call (کاورد کال):** writing a call against a held share. Premium income is the fill bid after the trade fee; yield is quoted for the exercised and the not-exercised case.
- **Downside cushion:** premium income ÷ underlying price: how far the share can fall before a covered call loses against today's price.
- **Option fees:** trade fee on the premium, exercise fee on the strike, and transfer tax on the strike for the side that delivers a share (none for fund units). Rates are configuration (`OptionAnswers`).
- **Theoretical price:** Black–Scholes price of a European option from the underlying price, strike, days to expiry, the governed risk-free rate in force on the underlying's trading date and the underlying's historical volatility. Informational, never a target.
- **Implied volatility:** the volatility at which the theoretical price equals the fill price. When the fill price is at or below the no-arbitrage floor, it is reported as the solver's lower bound (1%).
- **Top-level order volume (حجم سطر اول):** contracts offered (ask, for calls and puts) or asked for (bid, for covered calls) at the price where a fill starts: the best level of the side with an order. Not the sum of the levels, which only limits a fill.
- **Traded volume (حجم معاملات):** contracts traded in one session. In the option comparison it is the daily row of the underlying's session, else the newest intraday row of it; the running total can fall when the exchange cancels trades.
- **Option comparison (Feature 168):** the assistant answer that lists the calls, puts or covered calls of one underlying per expiry with these measures and neutral highlights. It compares and does not rank by quality.
- **Option answer refresh (به‌روزرسانی):** a saved option answer computed again from the data stored now, for the owner of the message. It is free, is not an assistant turn and changes nothing that is saved; the refreshed figures live in the open page only. The server rebuilds the question from the saved payload.
- **Instrument stub:** an instrument row created from a feed that carries no symbol; its symbol is the numeric instrument code until the daily trade feed or the instruments sync names it.

## Market Prices and Option Analytics (Feature 169)

- **Price adjustment event (رویداد تعدیل قیمت):** one row of TSETMC's `AdjPrice` list: an instrument, a source date and the price before and after a capital increase, dividend or other corporate action. Stored with revisions; never deleted.
- **Source date (`DEven`):** the Gregorian date TSETMC gives an adjustment event, without a time: a day the instrument does not trade (the assembly or suspension day). The unadjusted price is the close of the last trading day before it, the adjusted price the base price of the first trading day after it (OQ-203, rule H3).
- **Ex-date (تاریخ اعمال تعدیل):** the first trading day whose prices already reflect the event: the instrument's first trading day after the source date. Empty while the instrument has not traded again, and for events before the stored price history.
- **Provisional factor:** a factor taken from a recent base-price drop that no stored event explains yet; flagged, and replaced when TSETMC lists the event.
- **Adjustment factor:** adjusted price ÷ unadjusted price of an event (12 significant digits). A factor of 1 changes no price.
- **Backward adjustment (تعدیل رو به عقب):** multiplying the prices before an event by its factor, so a series is comparable across the event. Raw trade rows are never changed; adjusted prices are computed when read.
- **As-of date:** the date an adjusted series is computed for; only events known by that date are applied, so no figure looks ahead.
- **Adjustment event states:** `Pending` (stored, not yet evaluated, never applied), `Verified`, `PartiallyVerified`, `Unverified`, `Mismatch`, `Conflict`, `Rejected` (no usable price), `Superseded` (replaced by a newer revision), `MissingFromSource` (the source no longer lists it).
- **Pricing kernel:** the Domain code for European option price, Greeks (Δ Γ Θ ν ρ), implied volatility and historical volatility. Time to expiry is calendar days ÷ 365; historical volatility is annualized with √240 trading days; the annual risk-free rate r enters as ln(1 + r).
- **Historical volatility (HV 30/60/90):** the annualized standard deviation of daily log returns over the last 30, 60 or 90 trading days; a window is computed only when it is full.
- **Risk-free rate (نرخ بدون ریسک):** the governed annual effective rate, kept as a dated history set by an administrator; the rate in force on a date is the latest one effective on or before it.
- **Price band (دامنه نوسان):** the day's lower and upper allowed price of an instrument.
- **Trading status (وضعیت نماد):** whether an instrument may be traded today: allowed, or allowed but reserved, suspended or blocked, or prohibited (the same four forms). TSETMC codes `A`, `AR`, `AS`, `AG`, `I`, `IR`, `IS`, `IG`.
- **Contract term change:** a change of strike, contract size or expiry of an option contract, as seen by the contract sync; usually after a corporate action on the underlying.

## Option Contract Analytics (Feature 170)

- **Price basis (مبنای قیمت بازار):** the market price an option's figures use: the mid of the level-1 bid and ask when both exist, the order book is current and the spread is at most 10% of the mid; otherwise the last trade of the underlying's trading date; otherwise none.
- **Theoretical value (ارزش نظری):** the Black–Scholes–Merton value with the underlying's 90-day historical volatility (or the longest complete window). A model figure, never a target price.
- **Difference from market (اختلاف ارزش نظری با بازار):** (theoretical value − price basis) ÷ price basis.
- **Implied volatility range:** the implied volatility at the level-1 bid and at the level-1 ask.
- **Effective leverage (اهرم مؤثر):** Δ × underlying price ÷ option price: the percentage change of the option for a 1% change of the underlying, near the current price.
- **Moneyness (وضعیت نسبت به قیمت اعمال):** underlying price ÷ strike; in the money (در سود), at the money within ±2% (در حوالی قیمت اعمال), or out of the money (در زیان), from the holder's side.
- **Greeks (یونانی‌ها):** delta Δ (option price change per 1 rial of the underlying), gamma Γ (Δ change per 1 rial), theta Θ (value change per calendar day), vega ν (per 1 volatility point), rho ρ (per 1 rate point); shown per share, per contract (× contract size) and for the position (× contracts).
- **ATM implied volatility:** the implied volatility of the contract whose strike is nearest to the underlying price, per expiry and side; no interpolation.
- **Data-quality flag:** a named condition that weakens a figure (halted, status unknown, at the band limit, book not current, one-sided, wide spread, not traded today, short history); always stated with the figures.

## Option Scenarios (Feature 171)

- **Position (موقعیت):** what the user holds on one contract: long (bought), short (written) or covered call (the share bought at today's price plus a short call), a number of contracts and an entry price per share: the user's, else the whole-rial price a market order would get from the current book (a buyer pays the ask fill rounded up, a seller gets the bid fill rounded down), else the contract's price basis rounded the same way.
- **Scenario grid (جدول سناریو):** the P&L of a position, after fees, for every combination of underlying change, valuation date and volatility shift. It shows outcomes of assumed moves, not their likelihood.
- **Valuation date (تاریخ ارزش‌گذاری):** a day on which the grid values the position: today, a number of calendar days ahead, or expiry. Before expiry the value is the model's; at expiry it is the payoff.
- **Volatility shift (تغییر نوسان):** points added to the scenario volatility (σ + Δσ, floored at 1%); it changes the values before expiry, not the payoff at expiry.
- **Trading session (جلسهٔ معاملاتی):** Saturday to Wednesday; official holidays are not counted (OQ-217).
- **Reachable range (بازهٔ شدنی):** the underlying prices the daily band allows by a valuation date: today's limits [L, U] today, and [L(1−b)ⁿ, U(1+b)ⁿ] after n trading sessions; from an older band, today's price × (1 ± b) per session. A grid cell outside it is infeasible (shown dimmed and starred) and is left out of the lowest and highest result. With no stored band every cell counts as feasible and the answer says reach is unknown.
- **Days to reach (روزهای لازم):** the minimum number of trading sessions after today an underlying price needs to fall inside the reachable range (0 = reachable today); not a forecast. Unknown when no band is stored.
- **Full-loss threshold (آستانهٔ زیان کامل):** the underlying price at expiry at or beyond which exercising does not pay the holder, so the model assumes no exercise request: a call at or below strike × (1 + exercise fee), rounded down to whole rial; a put at or above strike × (1 − exercise fee − transfer tax), rounded up. For a holder the whole amount paid is lost; a writer keeps the premium; a covered call keeps the share.
- **Capital basis (مبنای درصد):** what a percent P&L is measured on: the total paid by a holder (premium plus trade fee), the premium received by a writer, the net capital of a covered call (share price − premium + trade fee on the premium). Percent is rounded down to one decimal.

## Option Screening and IV History (Feature 172)

- **Daily option snapshot (تصویر روزانهٔ اختیار):** one stored row per option contract and trading date with the figures of Feature 170, computed after the close. An end-of-day row uses that day's price basis. A backfilled row (بازسازی‌شده) uses the day's closing price and has no book or open interest.
- **IV series contract:** the contract that gives a day's implied volatility for an underlying and side: the nearest expiry at least 14 days away, with a strike within 10% of the underlying price.
- **IV rank (رتبهٔ نوسان ضمنی):** where the latest implied volatility sits between the lowest and highest of the window: (latest − min) ÷ (max − min), from 0% to 100%. The window is the last 240 snapshot days and needs at least 60 values; a flat range has no rank.
- **IV percentile (صدک نوسان ضمنی):** the share of the window's values that are strictly below the latest.
- **Option screen (غربال اختیار معامله):** a list of contracts from the latest snapshot that pass the user's filters, sorted by one figure (by default open interest, descending). It describes contracts; it does not recommend them.

## Protective Put Hedge (Feature 188)

- **Hedge (پوشش ریسک):** puts bought against a holding of the underlying so that the position's loss at expiry is limited. Details: `docs/option-hedge-optimizer.md`.
- **Net floor (کف خالص):** per share, what a bought put guarantees at expiry after fees: K(1 − f_e − τ) − p(1 + f_t), Feature 168's effective sale price.
- **Maximum protection (بیشترین پوشش):** the hedge with the lowest achievable maximum loss of the whole position at expiry, within the holding and the book's ask depth.
- **Zero-loss protection (پوشش بدون زیان):** the cheapest hedge whose maximum loss at expiry is zero on a baseline (today's value or the entry price), or the minimum achievable loss when that is impossible.
- **Sampled Pareto Frontier (مرز کارای نمونه‌برداری‌شده):** hedges sampled every 1% of today's value, each the cheapest for its loss and then the most protective for that cost.
- **Certified point (نقطهٔ اثبات‌شده):** a frontier point whose two solves are both proven optimal; other points are approximate and carry their gap.

## Option Practice (Feature 174)

Own bounded context. Virtual rial and simulated orders for learning; it reads the option tables through an
anti-corruption layer and never writes them. Details: `docs/option-practice.md`.

- **Practice account (حساب تمرین):** one per user, with a virtual balance, pending orders and open positions. Aggregate root; every amount is whole rial.
- **Cycle (دوره):** the time between two resets. A reset closes the positions without valuing them and starts the next cycle with the full balance.
- **Practice order:** a limit order to buy a contract or to sell what is held, filled completely or not at all. It has one **trading date (روز بررسی)**: today when placed before 12:00 Tehran of a Saturday to Wednesday, otherwise the next such day.
- **Session check / end-of-day check:** the two times an order is judged: on the first order book fetched after it, then on the trading date's end-of-day row.
- **Reserve:** the cash a pending buy sets aside (limit × size × contracts plus the trade fee); shown as «قفل‌شده در سفارش‌ها». **Free cash** is cash minus reserves; shown as «قدرت خرید» (until change `underlying-search-plain-balance-words`, «موجودی آزاد»).
- **Practice position:** contracts held of one contract, with their total cost. Contracts bought on a trading date can be sold from the next one.
- **Exercise request (درخواست اعمال):** filed by the holder until 12:00 of the expiry date; without it the position lapses (ends at zero).
- **Daily record:** cash and positions value of an account after a processed date; unique per account and date.
- **Not current (با قیمت روزهای قبل):** a position valued at an older market price because the date had none.

## Market Watch and Share Count (Feature 177)

- **Market watch (دیده‌بان بازار)**: the public TSETMC page data read beside the web service. A second transport for the same
  TSETMC market data, not a second provider of different data.
- **Full read / delta read**: every instrument and order-book level, or only what changed since the session's cursor.
- **Shadow comparison**: a comparison of the market watch with what the web service stored. It changes no market data.
- **Total shares (تعداد سهام)**: number of issued shares of a company, or issued units of a fund, as TSETMC reports it
  (`TradingInstruments.TotalShares`). Not defined for option and futures contracts.
- **Registered capital (سرمایه ثبتی)**: total shares × par value. Not stored: no source used here gives the par value. Do not call
  total shares "capital". The one place that states it is the share basis note of the quarterly report, calculated from total shares
  and the configured nominal value (`QuarterlyFinancialReports:ShareNominalValueRials`, 1000 Rials).
- **Comparable EPS share basis (مبنای EPS مقایسه‌ای)**: the one share count, in thousand shares, on which every column of the
  quarterly report calculates EPS: item 153 of the newest selected statement, or the market's total shares when that is larger or the
  statement has no usable count (switch `QuarterlyFinancialReports:MarketShareBasis:Enabled`). Money rows are never adjusted.

## Buyers Of All-Green Shares (Feature 184)

- **All-green share (سهم سه‌سبز)**: a share whose three valuation gauges are green today: P/E and P/S below their historical
  mean (provider status 1 «below the lower bound» or 2 «lower bound to mean»; equal to the mean is not green) and the canonical
  price strictly below the median of the equilibrium price range. A share missing a gauge, a ratio status or a price of the last
  7 days is not judged and is counted in the coverage line. The rule lives in Domain `ValuationVerdict`.
- **Net buy (خرید خالص)** of a fund in a share: purchase cost of the month without zero-cost bonus lines minus sale proceeds,
  over every ordinary-share board of the issuer; a buyer has a net buy above zero. Only funds that filed the latest report
  month are read.
- **Holder buyer (سهامدار خریدار)** of an all-green share: a major shareholder (Feature 181) that entered the list or raised
  its holding within the window (default 30 days; 7, 90 days or the latest list change on request). The value of a raise is
  the share delta × today's price; an entry, and a raise read in percent after a capital change, carry no value.

## Major Shareholders (Feature 181)

- **Major shareholder (سهامدار عمده)**: a holder of 1% or more of a company's shares as TSETMC lists them. Names are TSETMC's;
  a holder is not linked to a company or fund of the catalog.
- **Ordinary share (سهم عادی)** in this feature: an active instrument whose ISIN starts with `IRO1`, `IRO3`, `IRO5` or `IRO7`.
- **Holder key**: the holder name with Arabic `ي`/`ك`, ZWNJ and repeated spaces folded; rows with one key are one holder.
- **Shareholder snapshot**: the whole list of one share stored for one Tehran day (`ObservedOn`, the day it was read), stored only
  when it differs from the snapshot of an earlier day.
- **Published for / after session**: TSETMC dates a list with the next session (`PublishedFor`); the list holds the holders after
  the session before it (`AfterSession`), shown as «پس از معاملات …».
- **Confirmed session (`ConfirmedThrough`)**: the latest session after which a snapshot's list was read and found the same
  (change `latest-session-date`, BUG-102). It only moves forward; reads without a checked session leave it as it is.
- **As-of day (تاریخ فهرست)**: the latest day a stored list is known to hold — the later of the day the list started and its
  confirmed session. When the confirmed session is the later one, the latest session brought no change and the list is shown
  «بدون تغییر از <day the list started>».
- **Holder change**: between two snapshots — entered (ورود), left (خروج), increased (افزایش), decreased (کاهش), unchanged.
- **Scheduled attempt**: one moment of `TsetmcShareholders:ScheduleTehran`; it runs all symbols only when TSETMC has published a
  newer list (`NoNewData` otherwise).
- **History backfill (دریافت فهرست‌های گذشته)**: a one-off read of the lists of earlier days through TSETMC's dated service, stored
  before a share's oldest snapshot (change `history-backfill`).
- **Change set** (Feature 182): what changed between the newest stored list of a share and an earlier one — the list before it
  («آخرین تغییر») or the list in force 7, 30 or 90 days earlier. Unchanged holders are left out.
- **Purchase / sale (خرید / فروش)** in a change set: a holder present in both lists whose share count rose or fell. The count of
  shares is known, so the words are used.
- **Entry to / exit from the list (ورود به فهرست / خروج از فهرست)**: a holder in only one of the two lists. The list holds holders
  of 1% or more, so this means crossing 1%, not a first purchase or a full sale; the size of the change is not published.
- **Capital change guard**: two lists whose implied share count of the company (sum of shares ÷ sum of percent) differ by more
  than 0.5% (1% for lists of fewer than three holders) are not compared in shares: the change set is in percentage points only,
  without «خرید / فروش» and without a value (OQ-335).
- **Holder name query (change 182 `holder-holdings`)**: a holder's name as a user types it, whole or in part. Letters are
  folded beyond the stored key (no spaces; «ي/ك» → «ی/ک»; «آ/أ/إ» → «ا», «ة» → «ه», «ؤ» → «و», «ئ» → «ی», digits), and a holder
  matches when every typed word is in its folded key, in any order. Holder names are not linked to symbols or catalog companies
  (owner, 2026-12-04).
- **Holdings of a holder (سهم‌های یک سهامدار)**: the rows of the newest list of every active ordinary share that name the holder;
  holdings under 1% are not in these lists.
- **Provider date**: TSETMC's own date of a backfilled list (`ProviderDate`). Such a snapshot's `ObservedOn` is the list date
  before it, the session whose trades the list follows; a daily snapshot has no provider date.

## Ambiguity Rules

When the user does not specify comparison type:

- Financial statement growth defaults to YoY.
- Monthly sales growth defaults to YoY.
- If the phrase includes "previous month", use MoM.
- If the phrase includes "latest quarter", use the latest 3-month statement period.
- If the phrase includes "latest financial statement", use latest available statement regardless of period length, but show period type.

When ambiguity materially affects results, the AI facade response should return `needsClarification = true` with suggested interpretations.
