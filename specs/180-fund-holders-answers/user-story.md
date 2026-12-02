# User Story: Fund Holders Answers

## Feature Folder

`180-fund-holders-answers`

## Layers / Area

Layers: backend | database | frontend | telegram-gateway (text answer only)
Area: AI | FinancialData | Conversations

## Priority

P1

## Complexity

L

## Depends On

179-fund-portfolio-answers, 178-chat-question-understanding

## References

- `specs/180-fund-holders-answers/design-proposal.md` (approved at Gate A on 2026-12-03)
- `specs/179-fund-portfolio-answers/user-story.md` (reports, lines, mappings, card language) and its change `changes/changes-board`
- `specs/178-chat-question-understanding/` (hybrid interpreter, capability registry, entity resolver)
- Data model: `FinancialProviderDbContext` — `InvestmentFunds`, `FundPortfolioReports`, `FundEquityPositionSnapshots`, `FundEquityPeriodActivities`, `FundPortfolioGovernedMappings`; `FinancialIngestionDbContext` — `TradingInstruments` (`NormalizedCompanyId`, `InstrumentIsin`), `Companies`
- Code: `ConversationDialogueGate` (`ConversationTaskStateContracts.cs`), `InitialConversationalCapabilityCatalog` and `CapabilityPromptSection`, `HybridCapabilityInterpreter`, `SemanticCapabilityDispatcher`, `ChatCapabilityAvailability`, `FundHoldingChange` (Domain), `FundPortfolioCapabilityExecutor` (pattern)
- Open questions OQ-321 – OQ-325 (answered at Gate A)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user following the market,
I want to ask in my own words which funds hold a share, entered it, left it, bought or sold it in recent months,
so that I see what the funds did with that share without opening each fund's report.

## Business Context

The owner imports the monthly portfolio reports of all funds (Feature 179). The fund card answers questions about one fund; users also ask the other way round, about one share across all funds («چند صندوق فولاد دارند؟»، «کدام صندوق‌ها از فملی خارج شدند؟»). Any listed share may be asked about; the question is understood by the model of Feature 178, not by a phrase list.

## Scope

- A V2 capability `fund_holders` offered to the Feature 178 interpreter, with a deterministic fallback.
- Measures: holders, top holders, entries, exits, buyers, sellers, overview.
- A read query over the imported reports for one share and a window of at most six report months.
- The typed card `FundHoldersCard`, its text answer, billing, switch, and the two indexes it needs.

## Out Of Scope

- Questions without a share (market-wide fund flows), filters by fund type, two shares compared (OQ-322, OQ-323; → `specs/backlog.md`).
- Rights (حق تقدم) and other lines of the issuer (OQ-324).
- Fund units, bonds and other non-share instruments as the asked security.
- Changes to the import or to the fund portfolio card.

## Functional Requirements

1. **Understanding.** `fund_holders` is an enabled registry capability (not gate-only) with Persian aliases and examples, so the interpreter can choose it. Its prompt line names the measure words the model returns in `operations`: `holders`, `top_holders`, `entries`, `exits`, `buyers`, `sellers`, `overview`.
2. **Measure.** The measure comes from `operations` when the model gives one of the seven values; otherwise from the question's words (ورود/وارد → entries; خروج/خارج/کامل فروختند → exits; خرید/خریدند/افزایش → buyers; فروش/فروختند/کاهش → sellers; بیشترین/بزرگ‌ترین → top_holders; دارند/دارد/چند صندوق/کدام صندوق‌ها … دارند → holders); otherwise `overview`.
3. **Fallback.** When the model gives no proposal (timeout, switch off), fixed rules match a question that has a plural fund word or «صندوق» with «کدام / چند / چه», one resolvable share, and no fund alias; the measure follows requirement 2. The fixed `fund_portfolio` matcher keeps matching a fund alias only, and never a «کدام صندوق‌ها …» question.
4. **Share.** The resolved company maps to its ordinary-share instruments: `TradingInstruments` with that `NormalizedCompanyId` and an ISIN starting with `IRO` (all boards, IRO1 and IRO3). A fund line counts when its `TradingInstrumentId` is one of them, or when it is unresolved and a `SecurityNameMapping` of its normalized name points to one of them.
5. **Window (OQ-321).** Report months are the Jalali months of `PeriodEndDate` of active reports. The latest month is the newest month any fund has filed. Default window: holders and top holders, the latest month; entries, exits, buyers, sellers and overview, the last 3 months. A named count is used up to 6; a larger one is capped at 6 and the answer says so. «این ماه» is the latest month on file.
6. **Per fund and month.** For each fund and month in the window: beginning and ending quantity, ending weight (fraction) and value, purchase cost without bonus lines, sale proceeds, and the change by `FundHoldingChange.Classify`. A fund that did not file the latest month is a holder by its own latest month in the window, shown with that month.
7. **Lists.**
   - holders: funds with ending quantity > 0 in their latest month in the window, by weight descending;
   - top holders: the same list by the order the question asks (weight, value or share count; weight by default);
   - entries / exits: funds with a `NewEntry` / `FullExit` month in the window, newest month first, then by weight after entry / sale amount;
   - buyers / sellers: funds with `NewEntry` or `Increase` / `FullExit` or `Decrease` in the window, by purchase / sale amount;
   - overview: all lists plus the number of holders and the net purchase − sale per month.
8. **Card.** `FundHoldersCard` (payload computed on read):
   - share symbol and company name, measure, window (first and last month), months on file, funds on file and funds that filed the latest month, unresolved lines not counted;
   - tiles: holders now and the change over the window, entries, exits, net purchase − sale in «میلیارد تومان»;
   - holders per month (one bar per month);
   - the asked list first; the other lists folded with their counts;
   - per fund row: fund symbol (large), official name, the figure of the list (weight, value, month, change, amount) and a details panel on click (share count per month in the window, weight, purchases, sales) with the button «پرتفوی کامل این صندوق» (OQ-325), which sends «پرتفوی صندوق <نماد صندوق>» as a normal question;
   - source line «گزارش‌های ماهانهٔ صندوق‌ها؛ وضعیت لحظه‌ای نیست»; no advice wording; image share as for the fund card.
9. **Text answer.** One Persian paragraph for the chat text and Telegram: share, window, count of holders, the top three funds by weight, counts of entries and exits, and the coverage («بر اساس گزارش N صندوق»).
10. **No data.**
    - No fund holds or moved the share in the window: one sentence with the coverage, e.g. «در گزارش‌های ۴۲ صندوق ثبت‌شده، در سه ماه اخیر هیچ صندوقی فولاد نداشت». Free.
    - No report on file at all: «هنوز گزارش پرتفوی هیچ صندوقی ثبت نشده است». Free.
    - The entity is not a listed company: «این پرسش فعلاً برای سهم‌های بورسی پاسخ داده می‌شود». Free.
    - Switch off: availability reason `fund_holders_unavailable`.
11. **Billing.** A card with at least one row costs 1 credit in every usage-based mode; no data is free.
12. **Switch.** `FundHoldersAnswers:Enabled`, default false.
13. **Conversation state.** The answer records the share as the active entity, as other share answers do.

## Data / Schema

`FinancialProviderDbContext`, one migration `AddFundHoldersIndexes`:

| Table | Change |
|---|---|
| `FundEquityPositionSnapshots` | index (`TradingInstrumentId`, `PeriodEndDate`) |
| `FundEquityPeriodActivities` | index (`TradingInstrumentId`, `PeriodEndDate`) |

No new table or column. Reads only active reports (`FundPortfolioReports.IsActive`) with `ProviderName = 'MonthlyDisclosure'`. Weights are stored in percentage points and returned as fractions.

## API

No new endpoint: the card travels in the chat answer (`AiQueryHttpResponse` / stored assistant content) like the fund card, as `fundHoldersCard`.

## AI Query Path

Capability `fund_holders`, route `fund_holders`, data source `fund_monthly_portfolio_reports`, V2 only. Chosen by the Feature 178 hybrid interpreter, or by the fallback rules of requirement 3 before it. The executor reads stored rows only; it never calls a model or a provider. Outcomes: `Success` with the card; `NoData` with a typed reason (requirement 10); `Unavailable` (switch off).

## UI

Chat card `FundHoldersCard` (`src/frontend/src/components/app/fund-holders-card.tsx`), in the visual language of the 179 changes board: green «ورود»/«افزایش»/«خرید», red «خروج»/«کاهش»/«فروش», each with an icon and a word; large fund symbols (17 px) as buttons (≥ 44 px); details panel on click; no sideways scroll at 360 px; the answer picture without buttons or details. Persian, RTL, Persian digits, amounts in «میلیارد تومان».

## Non-Functional Requirements

- One query per data context per answer; the window bounds the rows (at most 6 months); no unbounded list in the payload (at most 300 fund rows per list, the count shown when more).
- The query is cancellable and uses the request's cancellation token; no outbound call.
- Logs: capability, share, measure, window, fund count, row count, duration; no user text.
- Architecture: the query port in the Application layer, the EF adapter in Infrastructure; the domain rule `FundHoldingChange.Classify` is reused, not copied.

## Acceptance Criteria

- [ ] AC-01: «چند صندوق فولاد دارند؟» with three funds holding it in the latest month returns the card with 3 holders, by weight, and a coverage line.
- [ ] AC-02: «کدام صندوق‌ها در سه ماه اخیر وارد فملی شدند؟» lists the funds with a `NewEntry` month in the last 3 months, newest first.
- [ ] AC-03: «کدام صندوق‌ها از خودرو خارج شدند؟» lists `FullExit` funds in the default 3 months with their sale amount.
- [ ] AC-04: A question for 12 months is answered for 6 months and says so.
- [ ] AC-05: The share's IRO1 and IRO3 lines and a line mapped by an admin after import are counted as one share; a rights line is not.
- [ ] AC-06: The interpreter's proposal `fund_holders` with `operations: ["exits"]` routes to the capability; without operations, the measure comes from the words; without any proposal, the fallback rules match «کدام صندوق‌ها فولاد دارند؟».
- [ ] AC-07: «پرتفوی صندوق اهرم» still opens the fund card; «کدام صندوق‌ها اهرم دارند؟» is not taken by the fund card matcher.
- [ ] AC-08: No fund holds the share: one sentence with the coverage, no credit charged; a card with rows charges 1 credit.
- [ ] AC-09: Switch off: the availability answer, no credit.
- [ ] AC-10: The card shows the asked list first, the others folded, details on click, the «پرتفوی کامل این صندوق» button sends the fund question; no sideways scroll at 360 px; the picture has no buttons.
- [ ] AC-11: The Telegram reply is the text answer of requirement 9.
- [ ] AC-12: On production, after the owner imports several funds, the owner asks a few of these questions in his own words (owner's check).

## Assumptions

- `TradingInstruments.NormalizedCompanyId` is filled for listed ordinary shares; ISIN characters 1–3 «IRO» mark an ordinary share.
- All funds file the same report template (Feature 179 parser profile).
- The resolver returns a `Companies.Id` for a listed share (Feature 178 entity resolution).
