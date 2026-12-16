# User Story: Technical data in the company analysis (163/162 change «technical-context») + BUG-166

## Feature Folder

`163-symbol-grounded-fallback-answer/changes/technical-context`

## Layers / Area

Layers: backend | frontend
Area: AI | FinancialData | Scanner | Telegram

## Priority

P1

## Complexity

M

## Depends On

163-symbol-grounded-fallback-answer (local-company-data-context), 199-technical-analysis phase 1 (snapshots, `TechnicalOverviewQuery`), 199 BUG-158 derived adjustments

## References

- `specs/163-symbol-grounded-fallback-answer/changes/technical-context/design-proposal.md` (approved at Gate A 2026-12-16)
- `src/backend/FinancialCopilot.Application/AI/GroundedAnalysis/CompanyAnalysisDataPack.cs`, `.../ReportDiscussion/CompanyDataPrompt.cs`, `ReportDiscussionContextBuilder.cs`, `GroundedAnswerLayout.cs`, `NumericGroundingValidator.cs`
- `src/backend/FinancialCopilot.Application/FinancialData/Technical/Overview/TechnicalOverviewCard.cs` (`TechnicalOverviewQuery`, `TechnicalFa`)
- `src/backend/FinancialCopilot.Application/AI/SymbolGroundedFallback/SymbolGroundedFallbackPromptBuilder.cs` (offer text)
- `src/backend/FinancialCopilot.Infrastructure/Financial/Scanner/EfCoreSymbolMetricLookupService.cs`, `SnapshotMonthlyActivitySymbolMetricLookupService.cs`, `FinancialCopilot.API/Controllers/AiFacadeHttpMapper.cs`, `Infrastructure/Financial/GreenValueBuyers/EfCoreGreenValuationSourceReader.cs` (`IGreenValuationSourceReader`, used by BUG-162)
- `src/frontend/src/lib/chat/screener-table-model.ts`, `src/frontend/src/components/app/screener-table.tsx`, `message-list.tsx`
- `docs/technical-analysis.md` (switches), `specs/bugs.md` BUG-166

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user who asks «X را تحلیل کن» and pays for an analysis,
I want the analysis to also read the symbol's stored technical picture,
so that one answer covers the report, the business and where the price stands, without inventing numbers.

## Business Context

The paid analysis (163 offer, and 162 «تحلیل کن» after a statement) reads only Sapio's statements and monthly activity.
Feature 199 already stores daily/weekly technical snapshots for ~1,200 symbols. Sending a compact, grounded copy makes the
analysis more complete at almost no cost. The same reply showed raw English warnings, «null» values and an empty P/E.

## Scope

- Technical section in the company data pack (162 and 163), behind a switch.
- One «نمای تکنیکال» list item in overall-analysis answers; score unchanged.
- Offer text names the technical view when a snapshot exists.
- BUG-166 (a)–(d): «null», English warnings, empty P/E/P/S/EPS in the single-symbol lookup, glued copied text.

## Out Of Scope

- Changing credits (OQ-584: unchanged), the score rubric (OQ-583), web search, the technical card itself.
- Intraday data, order-book «صف», patterns.
- Index analyses (an index has no statements, so no 163 offer).

## Functional Requirements

1. `CompanyDataSectionKind.Technical` and `ReportFamily.TechnicalOverview` (supporting only, never an active report,
   like `CashFlowStatement`).
2. The loader reads it last, through `ITechnicalOverviewReader` (port over `TechnicalOverviewQuery.GetAsync`), with the
   existing per-section timeout; gap reasons: `disabled` (switch off), `no_data` (unknown symbol, no snapshot, index,
   not eligible), `other_company`, `timeout`, `error`. The live quote is not read (closed-session data only, no extra
   2 s wait).
3. Facts (period keys: `P0` = daily as of the snapshot date, `P1` = weekly as of the week's last trading day; pivots
   carry the Shamsi month): close and day change %; summary / oscillators / moving-averages gauge value per timeframe
   with the Persian label in the fact label («خلاصهٔ تکنیکال (مثبت)») and positive/neutral/negative vote counts; daily
   RSI(14), MACD line, MACD signal, Stoch %K, ADX, SMA20/50/200, distance to SMA200 %, ATR %, RVOL, MFI, Supertrend
   direction (+1/−1) and days since; monthly classic P, S1, R1; one fact per crossing in the last 30 days (label holds
   type, direction and state, value = distance %). Votes in state WarmUp/Unreliable/NotApplicable are not sent. Notes
   (halt, low coverage, stale, degraded) go into the section's scope line as Persian text. About 25–40 facts.
4. Budget: Technical is first in `CompanyDataPrompt` drop order; at step 2 it keeps daily facts only.
5. Prompt: analysis and legacy prompts get one rule block: use `<section kind="Technical">` only for an overall analysis
   or a price/trend question; then exactly one item «- **نمای تکنیکال:** …» (≤ 2 sentences) after the fundamental
   items and before the closing item, naming the as-of date and the daily summary label and at most two facts; a halt
   or low-coverage note must be mentioned; relation to the fundamentals only as interpretation; no buy/sell, no target,
   pivots are «سطوح مرجع»; never in reportScore/scoreReason.
6. Offer text: when the snapshot exists at offer time, «… با تحلیل صورت سود و زیان فصلی X (آخرین دوره: …) و نمای تکنیکال
   روزانه (تا {date}) پاسخ دهم». Otherwise unchanged. The offer check is a read of stored rows (no model call).
7. Switch `GroundedAnalysis:DataPack:TechnicalEnabled` (default false, env
   `GROUNDED_ANALYSIS_TECHNICAL_ENABLED` in compose/.env.example); off = today's behaviour byte for byte.
8. `GroundedAnalysisRun.SectionsUsed` and the section-read log include `Technical`.
9. BUG-166 (a): `genericValue` treats `null` like `undefined`; no cell prints «null».
10. BUG-166 (b): missing-data warnings are Persian, one line per symbol: «P/E، P/S و EPS برای {symbol} در دسترس نیست.»;
    unresolved: «نماد «{s}» پیدا نشد.». Same text on web and Telegram.
11. BUG-166 (c): `EfCoreSymbolMetricLookupService` fills PE_TTM, PS_TTM and EPS from `IGreenValuationSourceReader`
    when DerivedMetrics has no value (same source as BUG-162), with the gauge's as-of date as the cell timestamp.
12. BUG-166 (d): symbol and company, and the confidence and credits spans, carry a separator in the DOM so copied text
    reads «شاراک — پتروشیمی شازند» and «اطمینان ۵۸٪ · ۰ اعتبار مصرف شد»; the look does not change.

## Data / Schema

None. No migration. Reads `TechnicalDailySnapshots`, `TechnicalSignals`, adjusted bars through existing ports.

## API (if any)

No new route. `POST /api/ai/v1/query` answers change only in text; table cells and warnings change as in FR-9..11.

## AI Query Path (if any)

V2: Feature 163 confirm (`RunConfirmedAsync`) and Feature 162 report discussion, both through
`CompanyAnalysisDataPackLoader`. Missing technical data → the section is a gap; the analysis runs as today.

## UI (if any)

No new UI. Answer text gets one list item. Copy text fix only (FR-12).

## Non-Functional Requirements

- Section read ≤ the existing per-section timeout; stored rows only.
- Input growth ≤ 1,500 estimated tokens for the section (unit-tested on a full fixture).
- Logs: outcome code and elapsed ms only, no values.

## Acceptance Criteria

| # | Given | When | Then |
|---|---|---|---|
| AC-1 | switch on, symbol with daily+weekly snapshots | 163 analysis confirmed | prompt holds a Technical section with the FR-3 facts; `SectionsUsed` includes Technical |
| AC-2 | same | the model writes RSI 61.2 that is a fact | grounding accepts it; an RSI value not in the facts is rejected as today |
| AC-3 | switch off | any analysis | prompt identical to today (golden test) |
| AC-4 | no snapshot / index / ineligible | analysis | gap `no_data`, analysis runs, offer text without the technical phrase |
| AC-5 | prompt over target | fit | Technical is dropped before cash flow; trimmed gap recorded |
| AC-6 | quarterly overall analysis | answer | reportScore rubric text unchanged; score rules forbid technical facts |
| AC-7 | halted symbol | analysis | scope line carries the halt note |
| AC-8 | شاراک lookup with no DerivedMetrics P/E | «شاراک را تحلیل کن» | row shows gauge P/E/P/S/EPS or omits the cell; no «null» anywhere; warnings Persian |
| AC-9 | web copy of the row | select + copy | «شاراک — پتروشیمی شازند», «اطمینان ۵۸٪ · ۰ اعتبار مصرف شد» |
| AC-10 | Telegram | same question | Persian warnings, no English |

## Assumptions

- OQ-582..585 answered as recommended (Gate A 2026-12-16 17:40 UTC).
- Section is sent for every analysis; the prompt decides when to use it (cheaper than a second routing step).
