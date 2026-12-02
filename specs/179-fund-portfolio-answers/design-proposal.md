# Design Proposal — Fund Portfolio Answers

Status: Gate A: Approved by Kamran on 2026-12-02

## Feature Folder   `179-fund-portfolio-answers`
## Layers / Area    backend|database|frontend · FinancialData|AI|Administration
## Priority         P1 (owner to confirm)
## Complexity       L (three slices)
## Depends On       100 (fund and report tables), 102 (equity position tables); reads 064 `TradingInstruments` / `Companies`
## References       `specs/100-…` – `specs/111-fund-portfolio-workbook-upload-processing-experience/`, `docs/1405-08 پرتفوی آبان اهرم.xlsx` (sample, untracked), `specs/POLICY-V1-FREEZE.md`, `specs/168-option-comparison-answers/` (card + capability pattern), `specs/162-context-aware-financial-report-follow-up/changes/local-company-data-context/` (data pack for follow-up questions), `docs/domain-glossary.md`

## 1. Goal

A user types a fund's name in the chat («اهرم», «موج», «اطلس», «پرتفوی اهرم») and gets one card that shows:

- the fund's latest monthly portfolio (holdings, weights, asset mix);
- what changed against the previous month: symbols that entered, symbols that left, the largest increases and decreases, the month's purchases and sales;
- the history that is on file (which months exist, and how a holding moved over them).

The user can then ask follow-up questions about the same portfolio in the same conversation. A DataAdmin imports each fund's monthly Excel workbook by hand in the admin panel; there is no provider API yet.

## 2. Discovery summary

### 2.1 What already exists (Features 100–111)

Twelve specs (100–111) describe a large "fund intelligence" platform: generic workbook ingestion, asynchronous import runs, normalization of every section, analytics snapshots, 16 signal types, cross-fund consensus, conviction scoring, 17 AI intents, a fund website, notifications and an upload console. None is marked done in `specs/implementation-checklist.md:416-425`, and no Gate A/B approval is recorded.

Code exists for 100–105. Audit on 2026-12-02 (code read, plus the classifier and header rules replayed against the new sample):

| Area | Finding |
|---|---|
| Parser (`XlsxFundPortfolioWorkbookParser.cs`) | Reads xlsx with `ZipArchive` + XML, no Excel library, rejects macros and external links. Good base. Its sheet aliases fit the 1405.04.16 sample (20 sheets), not the current template: on the Ahrom file the cover and the deposit sheet are `Unclassified`, two income sheets are classified as the equity portfolio, eight sheets are `Unclassified`. Fund name extracted from the cover is discarded (dead code at `:81-84`). |
| Equity mapping (`FundEquitySheetMapping.cs:106-159`) | Takes the first row that contains «سهام» or «نام» as the header (row 5 on the sample, not row 8), and expects «اول دوره / پایان دوره» in the header text; the template puts the two dates (1405/07/30, 1405/08/30) above the blocks instead. Result on the sample: **zero holdings** and `EQUITY_HEADER_LAYOUT_MISMATCH`. Sales quantities are negative in the template (`-20000000`) and are rejected as `NEGATIVE_EQUITY_QUANTITY`. |
| Security resolution | Exact match of the raw name against `Companies` / `TradingInstruments`. The workbook carries company names («ملی‌ صنایع‌ مس‌ ایران‌»), not symbols, with ZWNJ and trailing spaces, so most rows would stay unresolved. |
| Fund identity | `InvestmentFunds.FundSymbol` exists but is never filled; nothing links a fund to its trading symbol, so «اهرم» cannot be resolved. |
| Upload | `POST api/v1/admin/fund-portfolio-reports/uploads` keeps the bytes in a process-local `ConcurrentDictionary` (`FundPortfolioReportSources.cs:7-21`); the import worker runs in both the API and the Worker host, so the Worker can claim an item whose bytes it never had (FileNotFound → retried → poisoned). Raw files are stored under each host's own `AppContext.BaseDirectory`. |
| Income (104) | Normalizer registered only under its own interface, so ingestion never runs it. |
| Analytics (105) | Calculators never invoked; the two tables are missing in the database (BUG-067; eight more migration files have no `[Migration]` attribute and are ignored by EF). |
| Read APIs | Only `GET api/v1/funds/{fundId}/portfolio-intelligence`, which reads the missing analytics table. |
| AI, frontend | No fund capability in the chat. Frontend has only the generic `/admin/data-management/fund-reports` overview. |
| Tests | Unit tests use synthetic in-memory workbooks; no real workbook fixture is committed. |

Conclusion: the data model of 100/102 is usable; the parser rules, the upload handoff, the fund-to-symbol link, the read side and the whole user-facing product are missing or do not work on the current template.

### 2.2 The new workbook (`1405-08 پرتفوی آبان اهرم.xlsx`)

- The standard monthly disclosure template («گزارش افشای پرتفوی ماهانه»), 19 sheets: صفحه نخست, سهام, اوراق مشتقه, واحدهای صندوق, اوراق, تعدیل قیمت, سپرده, درآمد, and 11 income detail sheets.
- Cover: «صندوق سرمایه گذاری اهرمی کاریزما», «برای دوره منتهی به 30 آبان 1405». The trading symbol «اهرم» is not in the file.
- Equity sheet: header on row 8, period dates on row 6, four blocks in one row — beginning (1405/07/30: quantity, cost, net sale value), purchases (quantity, cost), sales (quantity, negative; proceeds), ending (1405/08/30: quantity, market price, cost, net sale value, weight of total assets). Rows 9–120, totals on row 121.
- 112 rows: 104 held at month end, 6 new entries, 8 full exits, 41 increases, 47 decreases, 10 unchanged. Beginning + purchases − sales = ending holds on every row.
- Equity is 98.0% of assets; top ten holdings 44.7% (ملی صنایع مس 14.9%). Purchases 4,641 and sales 4,282 میلیارد تومان in the month.
- Total assets (480,985 billion rial) is not in any cell; it appears only as the denominator of the weight formula (`=Z9/480985188738522`). It can be derived as Σ value ÷ Σ weight.
- One call option on silver certificates sits in the equity sheet (row 9). Rights («ح. گروه مپنا») are mixed in. One purchase has zero cost («صنعتی مینو», 70.6 M shares: bonus shares from a capital increase). «بیمه زندگی کاریزما50%تادیه» exits while «بیمه زندگی کاریزما» enters (partly paid shares converted).
- The workbook already holds the previous month (beginning block), so the very first import can show changes; later imports can also be checked against the previous report.

## 3. Proposed design

### 3.1 Approach

Build a focused product on the parts of 100/102 that work, instead of finishing the 100–111 platform first:

- reuse `InvestmentFunds`, `FundPortfolioReports`, `FundPortfolioExtractionIssues`, `FundPortfolioGovernedMappings` and the equity position/activity tables, adding the columns listed in 3.3;
- add a parser profile for the monthly disclosure template (`iran-fund-monthly-disclosure-v2`) next to the existing v1 profile;
- replace the asynchronous queue for manual uploads with a synchronous **preview → confirm** import (the file is ~160 KB, ~150 rows);
- compute the card (changes, top holdings, mix, history) on read from stored rows; no analytics snapshot tables.

Specs 105–111 stay as they are; this feature does not implement them and records which parts it supersedes for this goal (OQ-305).

### 3.2 Slices

| Slice | Delivers | User-visible |
|---|---|---|
| 1 — Import | v2 parser, fund ↔ symbol link, name → symbol mapping, preview/confirm import, report history per fund, admin page | Admin only |
| 2 — Card | chat capability `fund_portfolio`, card with current portfolio, changes and history, period switch, image share, switch off by default | Users |
| 3 — Follow-ups | deterministic follow-ups (one symbol's path in the fund, another month, industry mix) and free questions over a fund data pack | Users |

### 3.3 Domain and data

- **Fund** (`InvestmentFunds`): add the trading symbol (from `TradingInstruments`, ISIN `IRT…`), the official name, the fund type (leveraged, equity, mixed, fixed income, commodity) and admin-editable aliases. One fund per symbol (unique).
- **Monthly report** (`FundPortfolioReports`): period end (Jalali text + Gregorian date), total assets and how it was obtained (`FormulaDenominator` or `ValueOverWeight`), revision and status (`Active`, `Superseded`). One active report per fund and period; a new file for the same period supersedes the old one and keeps it.
- **Raw file**: stored in the database (bytes ≤ 10 MB, SHA-256), so the API and Worker hosts see the same file (OQ-312).
- **Holding line**: one row per instrument and report with beginning quantity / cost / value, purchased quantity / cost, sold quantity (stored positive) / proceeds, ending quantity / price / cost / value / weight, instrument kind (share, right, fund unit, bond, option, deposit), raw name and the resolved symbol. The existing `FundEquityPositionSnapshots` + `FundEquityPeriodActivities` hold these fields; deposits, bonds and fund units use the 103 tables where they fit.
- **Name → symbol mapping** (`FundPortfolioGovernedMappings`): raw name (normalized: Arabic ي/ك, ZWNJ, spaces, «.») → instrument id. Saved once by the admin and reused by every later import of every fund.
- **Change classification** (domain rule, one owner): `NewEntry` (beginning 0, ending > 0), `FullExit` (beginning > 0, ending 0), `Increase`, `Decrease`, `Unchanged`; a purchase with zero cost is `BonusShares`, not a purchase (OQ-310).

### 3.4 Import (admin)

1. DataAdmin drops the `.xlsx` on the page. The API validates size, type and zip limits and runs the v2 parser **without saving** (dry run).
2. Preview: detected fund name and period; the fund it matches (or a symbol picker for a new fund); counts per section; checks (row reconciliation, Σ weight vs. 100%, totals row vs. Σ rows, previous report's ending vs. this report's beginning); unresolved names with a symbol picker; warnings (bonus shares, option inside the equity sheet).
3. The admin resolves names (optional; unresolved rows are kept and shown by name) and presses «ثبت گزارش». The API saves report, lines, mappings and raw file in one transaction. Same file again → "already imported"; different file for the same period → confirm supersede.
4. The fund page lists all months on file, with revision, imported by, imported at, and issues; a month can be superseded by a new file but not edited.

The existing async upload endpoint and worker path stay untouched for other providers; the new endpoints are `POST …/fund-portfolio-imports/preview` and `POST …/fund-portfolio-imports/{previewId}/confirm` (preview kept 30 minutes, DataAdmin policy, rate-limited).

### 3.5 Chat capability (V2 path)

- **Matching**: a fund rule runs before symbol snapshot. It fires on «صندوق X», «پرتفوی/پورتفوی/سبد/دارایی‌های X», and on a message that is only a fund alias of a fund with at least one report (OQ-306). Option phrases that use «اهرم» as leverage («اهرم مؤثر», «اهرم ساده», option context) never match.
- **Executor**: `FundPortfolioCapabilityExecutor` reads the active report for the fund (latest, or the month named in the question) and its previous report, and returns a typed payload; no LLM, no provider call.
- **Conversation state**: the answer stores the fund and period as the active entity, so «فملی رو چقدر خرید؟», «مهر چطور بود؟» or «چند درصدش بانکیه؟» stay on the same portfolio.
- **No report on file**: one sentence («برای صندوق اهرم هنوز گزارش پرتفوی ثبت نشده است»), no charge.

### 3.6 Card (UI/UX)

Mobile first, RTL, no sideways scroll (change 168 pattern), shareable as an image (AnswerPictureContext). Sections in order:

1. **Header** — symbol and full name, period («پرتفوی پایان آبان ۱۴۰۵»), a quiet "monthly, published with delay" note, period chips for the months on file.
2. **Summary** — total assets, equity share, number of holdings, top-ten share, month's purchases and sales.
3. **Asset mix** — one stacked bar (shares, deposits, bonds, fund units, options) with figures.
4. **Changes this month** — four counters as filters (ورود / خروج / افزایش / کاهش); default list shows new entries and full exits, then the five largest purchases and sales by amount, each with the change in share count.
5. **Holdings** — top ten by weight (expand to all), each row: symbol, company name, weight, value, change in share count; unresolved names shown as written in the report.
6. **History** — months on file; for one holding, its weight and share count across months (slice 3).
7. **Follow-up chips** — e.g. «فملی در اهرم طی ماه‌ها», «سهم صنعت‌ها», «مقایسه با مهر».

A mockup with the Ahrom figures accompanies this proposal.

### 3.7 Follow-up questions (slice 3)

- Deterministic follow-ups answer from the same stored rows: one symbol's path in the fund, another month, industry mix (from `Companies` industry), top N.
- Free questions go to the existing LLM answer path with a `<fund_portfolio_data>` pack (same mechanism as change 162): fund, period, all lines with weights and changes, already computed. The model reads values; it does not compute rankings or totals, and must say when the data does not answer the question (e.g. why a manager sold).

### 3.8 Billing, switches, wording

- One credit for a card with rows; period switch inside the card free; follow-ups priced as today (OQ-307).
- Switches: `FundPortfolioAnswers:Enabled` (chat), `FundPortfolioImport:Enabled` (admin); both off until release, then on (owner's release rule).
- Wording: facts from the fund's own disclosure, dated; no buy/sell advice; «گزارش ماهانه صندوق؛ وضعیت لحظه‌ای نیست».

### 3.9 Reliability and security

- Parsing without formula recalculation, macros or external links (existing guards); limits on file size, zip entries, rows and columns.
- Excel errors (`#REF!`, `#N/A`) never become zero; a sheet that fails its checks blocks confirm only when it is the equity sheet, other sheets import as partial with an issue.
- Preview and confirm are idempotent by file hash; confirm is one transaction.
- Import audit row: who, when, file hash, fund, period, revision, counts.
- Raw files and preview data visible only to DataAdmin.

### 3.10 Tests

- Parser and mapping tests on the Ahrom workbook committed as a fixture (owner's consent, OQ-311): 112 rows, 6 / 8 / 41 / 47 / 10 classification, totals, total-assets derivation, bonus-share row, option row.
- Domain tests for change classification and reconciliation.
- Capability tests for matching (including «اهرم مؤثر» not matching) and for the payload.
- Frontend tests for the card states (one month, several months, unresolved names, no report) and for the admin preview.

## 4. Alternatives

| Option | For | Against |
|---|---|---|
| A. Repair 100–105 and the async import first, then build 108/109 | Follows the existing specs | Months of work before a user sees anything; carries dead analytics, broken migrations and a queue a 160 KB file does not need |
| **B. Focused feature on reused tables (recommended)** | First user value after two slices; keeps the useful model; one import path that works across hosts | Leaves parts of 100–111 unimplemented; needs an owner decision on their status |
| C. New tables and code, ignore 100–105 | Clean | Duplicates a model already in the database |

## 5. Risks

- Other funds may use a different template variant; the parser fails visibly in the preview and the admin sees which sheet or header did not match. Slice 1 is verified on Ahrom only until more files are supplied (OQ-311).
- Name → symbol mapping is manual at first; quality depends on the admin. Mappings are shared across funds, so the effort drops quickly.
- «موج», «اطلس», «اهرم» are ordinary words too; matching is narrow by design (OQ-306).
- Reused tables carry the 100/102 constraints; a migration is needed for the new columns, and BUG-067 must not be swept into it by accident.

## 6. Out of scope

Cross-fund views («کدام صندوق‌ها فملی خریدند؟»), notifications, income sheets in the card, NAV and returns, automatic download from Codal or fund sites, the 105 signals and 106–107 scores.

## 7. Open questions

Recorded in `specs/open-questions.md` as OQ-305 – OQ-312.
