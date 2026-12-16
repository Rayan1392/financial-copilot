# Change «technical-context» — technical data in the company analysis, plus fixes on the same reply

Status: **Approved at Gate A** by Kamran 2026-12-16 17:40 UTC (card «تأیید با پیشنهادها»: OQ-582..585 (renumbered from 580..583, taken by another thread) as recommended)
Feature: 163 symbol-grounded fallback answer (and 162 report discussion, which shares the data pack)
Layers / Area: backend, frontend · AI, FinancialData, Scanner
Asked by: Kamran, 2026-12-16 («آیا امکان ارسال اطلاعات مربوط به تحلیل تکنیکال {نماد} هم هست؟»)

## 1. What happens today (verified in code on develop 09642f5)

- «X را تحلیل کن» with no fresh TahlilApp analysis gets a 163 offer. On «تحلیل کن» the analysis model receives one
  `<company_data>` block built by `CompanyAnalysisDataPackLoader`
  (`Application/AI/GroundedAnalysis/CompanyAnalysisDataPack.cs`): quarterly income statement (primary), balance sheet,
  cash flow (when enabled) and monthly activity. Every number in the answer must come from a fact (`F..`) or calculation
  (`C..`) of that block (`NumericGroundingValidator`).
- `CompanyDataPrompt.Fit` trims the block to the token budget in a fixed order (cash flow, balance sheet, monthly, …).
- The score («امتیاز گزارش فصل …») is a fundamental rubric only (growth, margins, earnings quality, consistency).
- Prices are fixed per tier (8 / 12 / 16 / 25 credits, `GroundedAnalysisPricing`), never by tokens.
- Nothing technical is sent. The Feature 199 data already exists and is read-only/stored:
  `TechnicalOverviewQuery.GetAsync(symbol)` returns the closed-session daily and weekly gauges (summary, oscillators,
  moving averages), the votes (RSI, MACD, Stoch, CCI, ADX, SMA/EMA 10…200 …), ATR %, MFI, OBV slope, RVOL, Supertrend,
  distance to SMA200, monthly pivots, crossings of the last 30 days and notes (halt, low coverage, stale), on adjusted
  bars (BUG-158 derived adjustments on in prod).

## 2. Proposal

### 2.1 A fifth, supporting section: `Technical`
- New `CompanyDataSectionKind.Technical`, read by the loader through `TechnicalOverviewQuery` with the same per-section
  timeout and gap reasons (`no_data` for no snapshot / index / ineligible, `timeout`, `error`, `disabled`).
- Rendered as facts, so grounding keeps working (the model cannot invent an RSI value). Compact, about 25–35 lines,
  roughly 900–1,400 input tokens:
  - as-of: trading date of the snapshot, close and day change, and the live price line when it differs;
  - daily and weekly: summary / oscillators / moving averages gauge value with its Persian label
    («مثبت قوی … منفی قوی»), and vote counts (positive / neutral / negative);
  - daily key indicators: RSI(14), MACD line vs signal, Stoch %K, ADX, price vs SMA20/50/200, distance to SMA200 %,
    ATR %, RVOL, Supertrend direction and since;
  - monthly classic pivots P, S1, R1;
  - crossings in the last 30 days (type, direction, date, state);
  - notes as text (halt, low coverage, stale) — the model must mention a halt/low-coverage note if it uses the section.
- Basis: adjusted daily bars, closed session (same rows as the technical card; no new computation, no new data).

### 2.2 How the answer uses it
- Prompt rule: for an overall analysis («تحلیل کن», «بررسی کن», «وضعیت …») and for price/trend questions, add **one**
  list item «**نمای تکنیکال:**» (at most two sentences), placed after the fundamental items and before the closing
  «معیار ارزیابی» item. It states the as-of date, the daily summary label and one or two facts that matter (e.g. RSI,
  distance to SMA200, a recent golden cross), and may relate them to the fundamentals («بازار رشد فروش را پیش‌خور کرده /
  هنوز واکنش نشان نداده») only as interpretation, never as a cause.
- For a narrow question about one statement item the section is ignored.
- No buy/sell wording, no price target; the pivots are «سطوح مرجع», not targets. The existing «توصیهٔ خرید یا فروش نیست»
  line stays.
- **The score stays fundamental** (rubric unchanged; it is «امتیاز گزارش فصل»). Technical facts never move it.
- Web search tiers: unchanged; the technical block is local data, never searched.
- Budget: the technical section is dropped **first** when the prompt is over budget (before cash flow), so the
  fundamental analysis never shrinks because of it.

### 2.3 Offer text and switch
- Offer text: «… با تحلیل صورت سود و زیان فصلی شاراک (آخرین دوره: …) **و نمای تکنیکال روزانه (تا ۲۵ آذر)** پاسخ دهم» when a
  daily snapshot exists.
- Switch `GroundedAnalysis:DataPack:TechnicalEnabled` (env `GROUNDED_ANALYSIS_TECHNICAL_ENABLED`, default false).
- Telemetry: `SectionsUsed` already records the sections sent; `Technical` is added.

### 2.4 Cost
- Input grows by ≈ 1–1.4 k tokens on a prompt of typically 6–12 k (≈ +10–15 %); output length is unchanged (one bullet,
  still within the depth's word limit). Prices are fixed per tier, so **credits stay 8 / 12 / 16 / 25** (recommended).
  Alternative: +1 credit on every tier.

## 3. Bugs on the same reply (pasted by the owner for «شاراک را تحلیل کن»)

| # | Symptom | Cause (verified) | Fix |
|---|---------|------------------|-----|
| a | «P/E null · P/S null · EPS null» in the row | `genericValue` in `frontend/src/lib/chat/screener-table-model.ts` treats `formattedValue: null` as present (`!== undefined`) and prints `String(null)` | use `!= null`; missing cells are omitted (phone) or «—» (desktop); vitest |
| b | «PE_TTM is missing for symbol 'شاراک'.» (×3) in English | `EfCoreSymbolMetricLookupService.BuildMissingDataWarnings` (and `SnapshotMonthlyActivity…`, `AiFacadeHttpMapper` «Symbol '…' could not be resolved.») write English; the web notes and Telegram renderer print them raw | one Persian line per row: «P/E، P/S و EPS برای شاراک در دسترس نیست.»; Persian «نماد … پیدا نشد» |
| c | P/E, P/S, EPS empty for شاراک at all | scanner `DerivedMetrics` has no PE_TTM rows in prod (seen in PR 193); the combined screen and, since PR 225 (BUG-162), scanner lists already read P/E/P/S from the valuation gauges (`IGreenValuationSourceReader`); the single-symbol lookup (`EfCoreSymbolMetricLookupService`) does not | symbol lookup falls back to the same valuation source for PE_TTM / PS_TTM / EPS when DerivedMetrics has no value (recommended) |
| d | «شاراکپتروشیمی شازند», «اطمینان ۵۸٪·۰ اعتبار» glued | on screen they are separate elements (flex gap); only text selection/copy glues them | add a real space/separator in the DOM so copied text reads «شاراک — پتروشیمی شازند» and «اطمینان ۵۸٪ · ۰ اعتبار» |

## 4. Open questions (provisional numbers)
- OQ-582: technical section always for overall analysis (recommended) or only when the user asks («با تحلیل تکنیکال»)?
- OQ-583: score stays fundamental only (recommended) or a separate technical label next to it?
- OQ-584: credits unchanged (recommended) or +1 per tier?
- OQ-585: bug (c) fill P/E/P/S/EPS from valuation gauges in the symbol lookup (recommended) or only hide the columns?

## 5. Risks
- Mixing technical and fundamental may read as advice → one bullet, as-of date, interpretation wording, disclaimer kept.
- Stale snapshot (EOD missed a day) → the as-of date is always shown; `stale` note sent.
- Grounding: gauge labels are text facts; numbers only from facts, as today.
