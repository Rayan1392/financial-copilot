# Design proposal: automatic DPS (approved cash dividend per share) from Codal

Status: Gate A approved by Kamran on 2026-12-17 (card «تأیید طراحی با پیش‌فرض‌ها»: Q2–Q7 as proposed; Q1 measurements and fixtures still needed; Q8 decided at phase 4).

## Feature Folder   `216-codal-dividend-per-share` (provisional number; 215 is taken by `technical-chart` on a branch, renumber at merge if needed)
## Layers / Area    backend|database|frontend · FinancialData|Administration
## Priority         P1 (owner to confirm)
## Complexity       L (four phases)
## Depends On       179 `changes/codal-fetch*` (Codal client), BUG-104 (throttle handling), BUG-133 (catch-up uses the same client), Feature 156 card-v2 (symbol card), Feature 204 (data tools)
## References       see "1. Repository findings"; `docs/fund-portfolio-source-policy.md`; `docs/domain-glossary.md` (price adjustment event); `specs/199-technical-analysis/changes/derived-adjustments/design-proposal.md`

## The request (owner, 2026-12-17)

Approved cash dividend per share (DPS, «سود نقدی مصوب هر سهم») of every company in Sapio's symbol table is fetched from
Codal automatically, stored, managed from the admin panel, and later used by the chat and the symbol card. Chat and card
read only our database. Source: Codal list `search.codal.ir/api/search/v2/q` with `LetterType=20` (ن-۵۲, «تصمیمات مجمع
عمومی عادی سالیانه») and the letter page `codal.ir + Letter.Url` (row containing `DividendPerShare`, value in the element
whose id ends with `_Span1`). Out of scope: payment schedule (ن-۱۳), non-annual meetings, DPS adjustment for capital increases.

---

## 1. Repository findings (develop `a29de0f`, v2.4.0)

### 1.1 Codal connection used by the fund portfolio fetch

| Concern | Where | What it does today |
|---|---|---|
| HTTP client (ACL) | `src/backend/FinancialCopilot.Infrastructure/Financial/FundPortfolio/Codal/CodalFundDisclosureClient.cs` | One typed `HttpClient` class implementing **two** ports: `ICodalFundDisclosureSource` (fund letters, attachments, download) and `IMonthlyActivityLetterSource` (BUG-133 catch-up, `LetterType=58`). List calls: `ListPortfolioLettersAsync` (`LetterType=8`), `ListMonthlyActivityLettersAsync` (`LetterType=58`) with the same query string the owner verified (minus `FromDate/ToDate/search/Length/TracingNo`). |
| Pacing / rate limit | same file, `PaceAsync` | `static SemaphoreSlim Gate` + `static _lastRequestAt`: one request at a time, `DelayBetweenRequestsMilliseconds` apart (default **2000 ms**; BUG-104: 1 s drew Codal's «تأیید کاربر» page after ~70 requests). **Process-wide only**: the API and the Worker are separate processes and each has its own gate. |
| Retry | same file, `SendWithHeadersAsync` | Per-request timeout `RequestTimeoutSeconds` (20 s); retries only timeouts/5xx/IO, `MaxRetries` 2 with jittered doubling; 403/429/`IsAttacker` → `CodalSourceFailure.Blocked` (no retry). |
| Throttle page | same file, `WithThrottleCooldownAsync`, `CodalVerificationPage` | HTTP 200 «تأیید کاربر» page → cool-down 60 s doubling, max 2, then `Blocked`. Never solved. |
| JSON parser | same file, `CodalSearchParser` | `Total`, `Page` (page count), `Letters[]` (TracingNo, Symbol, CompanyName, Title, PublishDateTime, AttachmentUrl, Url); throws on non-JSON and `IsAttacker`. |
| HTML parsing | same file, regex parsers | Attachment page only. No letter-body (form) parser exists. `HtmlAgilityPack` is already referenced by Infrastructure (`.../Ingestion/CyclicalWaves/HtmlAgilityPackTextStripper.cs`). |
| Options + DI | `.../Codal/CodalFundPortfolioOptions.cs`; `src/backend/FinancialCopilot.Infrastructure/ServiceCollectionExtensions.cs` `AddCodalFundPortfolioFetch` (~line 2640) | Section `CodalFundPortfolio` (URLs, limits, schedule). The client is registered **twice** with `AddHttpClient` (one per port), same handler settings (no cookies, no redirects, UA `Mozilla/5.0 (compatible; market-data-client)`). |
| Jalali / text helpers | `src/backend/FinancialCopilot.Application/FinancialData/FundPortfolio/CodalFetch/CodalPortfolioRules.cs` (`CodalJalali`), `FundSecurityName.Normalize`, `CodalMonthlyActivityTitle` | Date parsing incl. Persian digits, publish keys, Tehran→UTC. |
| Runs, lease, stop point | `.../CodalFetch/CodalFetchContracts.cs` (`ICodalFetchStore`, `CodalFetchRunStatus`, `CodalStopPoint`), `.../CodalFetch/CodalFetchUseCases.cs`, `.../Infrastructure/Financial/FundPortfolio/Codal/EfCoreCodalFetchStore.cs` | Queued → Running (lease, renewed) → Succeeded/PartialSuccess/Failed/Abandoned; per-letter items; skip by TracingNo/settled keys; newest-first paging that stops at the previous stop point. |
| Worker | `src/backend/FinancialCopilot.Worker/CodalFundPortfolioFetchWorker.cs` | 10 s cycle: recover abandoned, queue scheduled run (Jalali days 5–25, 10:00 Tehran), run oldest queued. API only queues (`FundPortfolioCodalFetchController`), **except** BUG-127 «assign» (`CodalFetchAssign.cs`), which downloads once from the API process. |
| Catch-up (BUG-133) | `.../FinancialData/MonthlyReportCatchUp/MonthlyReportCatchUpRunner.cs`, `src/backend/FinancialCopilot.Worker/MonthlyReportCatchUpWorker.cs`, `.../Infrastructure/Financial/MonthlyReportCatchUp/MonthlyReportCatchUpAdapters.cs` | Market-wide list by publish key, `MonthlyReportCatchUpState` singleton stop point, `TryAddAsync` with unique `CodalTracingNo`. Closest existing pattern to DPS. |

**Reusable as is:** pacing/retry/throttle/block handling, `CodalSearchParser`, `CodalJalali`, TracingNo idempotency, run+lease+stop-point pattern, `HtmlAgilityPack`.
**Must become shared (not a second client):** the list query builder (today a copy-pasted query string per `LetterType`) and the gate. Proposal: extract a `CodalGateway` (Infrastructure) that owns the `HttpClient`, the gate and failure mapping; `CodalFundDisclosureClient` and the new DPS source become thin port adapters on top of it. Only one `AddHttpClient` registration for Codal.

### 1.2 Other patterns

| Need | Existing pattern |
|---|---|
| Scheduled jobs | `BackgroundService` + `PeriodicTimer` in `src/backend/FinancialCopilot.Worker/*Worker.cs`, registered in `Worker/Program.cs`; switches in config, off by default. |
| Backfill with progress, stop, resume | `src/backend/FinancialCopilot.Worker/ImeBackfillWorker.cs` + `.../Application/FinancialData/Ime/ImeBackfill.cs` (run + month rows, restart resumes), F199 `HistoricalBackfillWorker` + `AdminTechnicalDataController` `POST/GET/DELETE backfill`. |
| Symbol table | `Companies` (`NormalizedCompanyRow`, `.../Ingestion/Persistence/FinancialIngestionRows.cs`), view `NoavaranEligibleCompanies` (the set the symbol card uses: `.../AI/OrchestrationV2/Adapters/NoavaranEligibleSymbolResolver.cs`), `TradingInstruments` (TSETMC, `TotalShares`, `NormalizedCompanyId`). |
| Symbol matching | `CompanyResolverService.ResolveAsync` (ambiguity-aware, `PersianSymbolNormalizer`: ي/ك→ی/ک, ZWNJ, spacing) in `.../Infrastructure/Financial/Ingestion/CompanyResolverService.cs`. Note: `ResolveBySymbolAsync` (used by BUG-133) takes `FirstOrDefault` and falls back to the company **name**, so it is not safe for DPS. |
| Admin pages | Tabbed pages, e.g. `src/frontend/src/components/admin/ime-data-page.tsx` (`Tabs` + `opsTabsTrigger` from `data-ops-ui.tsx`), routes `src/frontend/src/routes/admin_.data.*.tsx`, controllers `src/backend/FinancialCopilot.API/Controllers/Admin*Controller.cs`. |
| Symbol card | Feature 156: `.../Application/AI/Orchestration/SymbolSnapshot/` (`SymbolSnapshotResult`, optional sections `Technical`, `Valuation` added by card-v2), UI `src/frontend/src/components/app/symbol-snapshot-card-view.tsx`, Telegram picture `src/frontend/src/telegram-image/answer-picture.tsx`. |
| Chat / data tools | Feature 204 `src/backend/FinancialCopilot.Application/DataTools/` (`DataToolCatalog`, `Codal/CodalTools.cs` envelope `CodalToolResponse`), chat capabilities under `.../AI/Orchestration/`. |

### 1.3 Is DPS or EPS stored or shown today?

- **DPS: not stored anywhere.** No table, column or card field. Option pricing uses dividend yield q = 0 (`Domain/Financial/Options/Pricing/PricingInputs.cs`, OQ-178/189).
- **Indirect dividend signal exists:** F199 stores TSETMC `AdjPrice` events (price before/after, glossary «رویداد تعدیل قیمت»); the derived-adjustments note says this list "is effectively a dividend feed now". For a pure cash dividend, `priceBefore − priceAfter ≈ DPS`. Useful as a cross-check, not as the source.
- **EPS:** quarterly reports (Noavaran) carry «سود هر سهم» rows (`.../Ingestion/QuarterlyFinancialReportsNormalizer.cs`), and P/E gauges use EPS. The ن-۵۲ EPS is not stored.

---

## 2. Proposed design

### 2.1 Coverage: walk by date, not one request per symbol (agree with the owner)

Market-wide list `LetterType=20` with `FromDate/ToDate`, newest first, 20 letters a page. Reasons: one list page covers 20
companies; a per-symbol search would cost ≥ 1 request per symbol per run (~700+) even when nothing changed; it is the
model the owner already chose for funds (`codal-fetch-skip-stored`) and BUG-133. Per-symbol search is kept only for an
admin «دریافت برای این نماد» action (one symbol, `Symbol=`), useful for repairs.

Per letter, **before any detail request**: (1) TracingNo already stored → skip; (2) Codal symbol not resolvable to a
company in our table → stored as «نماد ناشناخته» (no detail request; review list, no DPS); (3) otherwise read the letter.

### 2.2 Backfill: size it from `Total`, resumable

Cost: `ceil(Total / 20)` list requests + one detail request per letter of a known symbol, at the shared 2 s pace.

| Scenario (assumed, to be replaced by measured `Total`) | Letters | Requests | Pure pacing at 2 s |
|---|---|---|---|
| 1 year, ~1,000 ن-۵۲ letters | 1,000 | ~1,050 | ~35 min |
| 5 years (1401–1405) | ~5,000 | ~5,250 | ~3 h (≈4–5 h with cool-downs) |
| 10 years | ~10,000 | ~10,500 | ~6 h (≈8–10 h) |

**Measurement not done yet:** today (2026-12-17) Codal answered the built-in browser on the owner's computer with HTTP
429 on the first API call and a CAPTCHA («تأیید امنیتی») on `ReportList.aspx`, so I stopped (CAPTCHAs are never solved).
The cloud container cannot reach Codal (proxy 403). See open question Q1.

Recommendation: **5 fiscal years** first (fiscal years ending 1400/xx … 1405/xx), extend to 1395 only after the old
forms are verified with fixtures (the old ن-۵۲ layout is unknown). Mechanics:

- The backfill is split into **one window per Jalali month** of publish date (`FromDate`/`ToDate`), processed newest
  first. State per window: `Pending / Running / Done / Failed` + last page read. A stopped or crashed run resumes at the
  first unfinished window and page; repeats are harmless because TracingNo is unique.
- «توقف» sets `StopRequested`; the worker finishes the current letter and stops. «ادامه» re-queues it.
- Low priority (2.4): it pauses while a fund portfolio run is queued or running, and on a Codal block it waits
  (30 min, doubling to 4 h) instead of failing.

### 2.3 Daily update

- Default: once a day at **20:00 Tehran**, window `today − 7 days … today`.
- Assembly season (configurable months, default Ordibehesht–Mordad for the many Esfand year-ends, plus Mehr–Dey for
  Shahrivar year-ends): **twice a day** (14:00 and 20:00), window 14 days. Overlap catches late or re-indexed letters;
  cost is a few list pages, since known TracingNos make no detail request.
- Not at 10:00 (fund schedule) to avoid sharing the gate with the daily fund run.

### 2.4 One Codal gate for all jobs

- All DPS traffic runs in the **Worker**; «دریافت اکنون» and the backfill buttons only queue (as the fund fetch does).
- `CodalGateway` keeps the single pace (2 s) and adds **priority**: High = fund portfolio, catch-up, admin one-offs;
  Low = DPS. A Low request waits while any High request is waiting. Fund work therefore keeps its full rate; DPS uses
  the gaps.
- Cross-process: the API's BUG-127 «assign» still has its own process gate (one request per admin click). I propose to
  accept this (rare, human-paced). A Postgres-advisory-lock or Redis pace shared by API and Worker is the alternative
  if the owner wants a strict guarantee (Q4).
- A `Blocked` answer while running DPS also pauses DPS for 30 min so it never makes the block longer for the fund run.

### 2.5 Data model (new tables, ingestion context)

**`CodalDividendLetters`** — one row per Codal letter (source + history of corrections; never deleted)

| Column | Notes |
|---|---|
| `Id` (uuid), `CodalTracingNo` (bigint, **unique**) | idempotency |
| `CodalSymbol`, `CodalCompanyName`, `Title`, `PublishedAtUtc`, `PublishKey` | raw list fields, normalized text |
| `FiscalYearEndJalali` (char 10, `1405/06/31`), `IsCorrection` | from the title |
| `LetterUrl` | absolute `https://codal.ir/...`, host checked |
| `CompanyId` (uuid, null) | `Companies.Id` when resolved |
| `MatchStatus` | `Matched / UnknownSymbol / Ambiguous / SubsidiaryOfParent` |
| `ParseStatus` | `Parsed / DpsRowMissing / ValueUnreadable / FormUnrecognized / NotFetched` |
| `DpsRial`, `EpsRial` (numeric(18,2), null), `CapitalMillionRial`, `TotalDividendMillionRial` (numeric(24,2), null) | parsed values |
| `CheckStatus` | `Consistent / Mismatch / NotCheckable` (2.8) + `CheckDetail` |
| `ParserVersion`, `BodySha256`, `RawBody` (text, compressed or trimmed to the form; 90-day retention or kept for review rows only — Q6) | diagnosis, re-parse without a new request |
| `ReviewState` | `None / Open / Resolved / Dismissed` + `ReviewReason`, `ReviewedBy`, `ReviewedAtUtc` |

**`CompanyDividends`** — the value the product reads; unique **(`CompanyId`, `FiscalYearEndJalali`)**

| Column | Notes |
|---|---|
| `DpsRial`, `EpsRial`, `CapitalMillionRial`, `TotalDividendMillionRial` | |
| `Origin` | `Codal / Manual` |
| `SourceLetterId` → `CodalDividendLetters`, `SourceTracingNo`, `SourceUrl` | every record carries its source; a manual edit keeps the source it overrode |
| `ManualReason`, `ManualBy`, `ManualAtUtc` | |
| `UpdatedAtUtc`, `xmin` concurrency token | |

**`CodalDividendRuns`** + **`CodalDividendRunWindows`** — run kind (`Daily / Manual / Backfill / Symbol`), status (same
set as `CodalFetchRunStatus` + `Paused`), lease, `StopRequested`, counters (pages, letters, new, parsed, review,
failed), failure message; windows for the backfill cursor.

Domain (Clean Architecture / DDD): `CompanyDividend` aggregate (root per company + fiscal year) with
`ApplyCodal(letter)` and `OverrideManually(value, reason, by)` guarding the rules below; value objects `Dps` (non-negative
rials), `JalaliFiscalYearEnd`, `CodalTracingNo`. The Codal DTOs stay in Infrastructure.

### 2.6 Rules (owner's firm rules → where they live)

| Rule | Design |
|---|---|
| A rerun never duplicates; a newer correction replaces | Unique TracingNo on letters; unique (company, fiscal year) on `CompanyDividends`. `ApplyCodal` accepts a letter only if its `PublishKey` is newer than the current source (ties: higher TracingNo). Older letters stay as history. |
| The job never overwrites an admin edit | `Origin = Manual` rejects `ApplyCodal`; a newer Codal letter for that row opens a review item «اصلاحیهٔ جدید برای ردیف ویرایش‌شده» instead. Admin can «بازگشت به مقدار کدال». |
| Missing DPS row = needs review, not zero | `DpsRowMissing` → no `CompanyDividends` write, review item. Zero is stored only when the form explicitly shows 0 (and then still checked). |
| Persian/Arabic digits, thousands separators, decimal mark, parentheses | One `CodalNumber.TryParse` (Domain or Application, pure): `۰–۹`, `٠–٩`, `,` `،` `٬`, `٫`/`.` decimal, `(x)` → −x, `-`/`—`/empty → null. Negative DPS → review. Unit-tested table. |
| Store in rials; source link and tracing number on every record | Columns above. |
| Sanity check (par 1,000 rials) | `DPS × capital(M rial) ÷ 1000 ≈ total dividend(M rial)`; tolerance 0.5% or 1 M rial (Q5). Mismatch → value stored **and** review item (owner to confirm: or hold back until reviewed — Q5). Extra non-blocking checks: DPS ≤ EPS×1.5 (warn), TSETMC `AdjPrice` gap ≈ DPS when an event exists (warn). |
| DPS job must not disturb the fund fetch; shared Codal rate | 2.4. |

### 2.7 Symbol matching

- Normalize with `PersianSymbolNormalizer` (ي→ی, ك→ک, ZWNJ, spacing, Persian digits) and resolve with the
  **ambiguity-aware** `ResolveAsync`, never the name fallback. Ambiguous → review.
- Codal symbol vs our symbol: a small `CodalSymbolAliases` table (admin-editable, like the fund «نماد کدال» field) maps
  renamed or Codal-specific symbols to a company; the review screen offers «نگاشت به شرکت» which writes an alias and
  re-processes that letter from its stored body (no new request).
- Symbol change over time: rows key on `CompanyId`, not on the text symbol, so history survives a rename once the alias
  exists.
- **Subsidiary under the parent's symbol:** the letter's `CompanyName` is compared with the matched company's name
  (normalized, plus known aliases). Different company → `SubsidiaryOfParent`, **never** written to the parent's DPS.
  Also measure whether `Childs=false` removes these at the source (Q2); if it does, keep `Childs=true` in the list
  (owner's verified set) but use the name check as the guard anyway.

### 2.8 Parser and breakage detection

- `CodalAssemblyDecisionParser` (Infrastructure, HtmlAgilityPack): find the **row whose text contains
  `DividendPerShare`**, read the element whose id ends with `_Span1`; same approach for capital, total dividend and EPS
  rows (labels to be confirmed from fixtures). Lookup by label and id suffix, not by absolute XPath.
- Version detection: each recognized layout has a `FormSignature` (marker elements). Unknown → `FormUnrecognized`.
- Breakage signals: (a) per run, share of fetched letters with `FormUnrecognized`/`DpsRowMissing`; if ≥ 30% of ≥ 10
  letters, the run ends `Failed` with «ساختار کدال تغییر کرده است» and the daily job stops writing until an admin
  resumes; (b) the admin page shows a red strip; (c) structured log + metric `codal_dps_parse_failures`.
  (d) Verification page / non-HTML is a source failure (BUG-104 path), not a parser failure.
- Stored `RawBody` lets a fixed parser re-run over review rows without new Codal requests («پردازش دوباره»).

### 2.9 Admin panel (`/admin/data/dividends`, tabbed, compact, filters)

Tabs: **وضعیت** (last run, next scheduled run, «دریافت اکنون», parser health strip) · **بازیابی سابقه** (start
from/to fiscal year, progress by window, «توقف»/«ادامه», ETA) · **صف بررسی** (filters: reason, symbol, fiscal year,
state; drawer with letter link, parsed values, check result; actions: تأیید، اصلاح دستی، نگاشت نماد، رد) ·
**سودهای ثبت‌شده** (search by symbol, filter origin/fiscal year, manual edit with reason, history of letters) ·
**پوشش** (companies with no DPS for their latest fiscal year: none found / letter unknown / in review; filter by market
and fiscal year end; CSV export).

### 2.10 Chat and symbol card (phase 4, reads our DB only)

- Card: an optional `Dividend` section on `SymbolSnapshotResult` (like `Technical`/`Valuation`): last DPS, fiscal
  year, EPS, payout ratio (DPS/EPS), link «منبع: کدال». Absent → section hidden, no Codal call.
- Chat: «سود نقدی X»، «DPS X»، «سود تقسیمی X ۵ سال اخیر» → a deterministic answer from `CompanyDividends` (+ history
  of the last N years); a Data Tool `get_dividends` for MCP in the F204 envelope (`MoneyUnit=IRR`).
- Credits and wording to be fixed at Gate A of phase 4 (Q8). Switch off by default; CHANGELOG line when turned on.

### 2.11 Alternatives rejected

| Alternative | Why not |
|---|---|
| One search per symbol per day | ≥ 700 requests a day for mostly nothing; Codal throttles at ~70 fast requests. |
| A second, separate Codal `HttpClient` for DPS | Two gates would double the rate toward Codal and break the "fund fetch first" rule. |
| TSETMC `AdjPrice` as the DPS source | Gives the price gap, not the approved DPS; mixed with capital increases; no capital/total for the check. Kept as a cross-check. |
| CodalDb (SQL provider) | Its schema has statements, monthly activity and ratios, no assembly decisions. |
| Codal's paid web service | Not evaluated; Codal's CAPTCHA page now advertises it for high-volume use. The port keeps this swap possible (Q3). |
| Storing only the newest letter (no history) | Loses correction history and the ability to re-parse. |

---

## 3. Database changes

New migration `Feature216CodalDividends` (ingestion context): tables `CodalDividendLetters`, `CompanyDividends`,
`CodalDividendRuns`, `CodalDividendRunWindows`, `CodalSymbolAliases`; indexes: unique `CodalTracingNo`; unique
(`CompanyId`, `FiscalYearEndJalali`); `(ReviewState, PublishedAtUtc)`; `(CompanyId, FiscalYearEndJalali)` on letters.
Additive only, no change to existing tables. Config: new section `CodalDividends` (Enabled, Schedule, SeasonMonths,
WindowDays, BackfillEnabled, CheckTolerance), all off by default; `.env` names `CODAL_DIVIDENDS_ENABLED`,
`CODAL_DIVIDENDS_BACKFILL_ENABLED`.

---

## 4. Phases (each a small PR into develop, switch off until the owner turns it on)

### Phase 1 — shared Codal gateway, parser, tests with real HTML
- Files: `Infrastructure/.../Codal/CodalGateway.cs` (extracted from `CodalFundDisclosureClient`, priority gate),
  `CodalFundDisclosureClient.cs` (now on the gateway, behaviour unchanged), `CodalListQuery` (one query builder for
  LetterType 8/58/20 + optional dates/symbol), `Infrastructure/.../Codal/Dividends/CodalAssemblyDecisionParser.cs`,
  `Application/.../Dividends/CodalNumber.cs`, `CodalAssemblyTitle.cs` (fiscal year end + «اصلاحیه»).
- Tests: existing Codal fund/catch-up tests stay green (refactor safety); gateway priority test (Low waits while High
  waits; pace kept); parser tests on **real fixtures**: شپدیس 1405/06/31 (DPS 1,400, EPS 1,468, capital 233,572,772,
  total 327,001,881), one correction letter, one letter without a DPS row, one older layout per era found, one
  subsidiary letter; `CodalNumber` table (Persian/Arabic digits, separators, ٫, parentheses, dash).
- Acceptance: one Codal client registration; fund fetch timing unchanged in tests; شپدیس parsed exactly and passes the
  check (233,572,772 × 1,400 ÷ 1,000 = 327,001,880.8 ≈ 327,001,881).
- Needs from the owner: fixture HTML (Q1).

### Phase 2 — storage and daily job
- Files: Domain `CompanyDividend` + value objects; Application `CodalDividendRunner` (list → skip → match → fetch →
  parse → check → apply), ports `ICodalDividendLetterSource`, `ICodalDividendStore`; Infrastructure EF rows,
  configurations, repository, migration; Worker `CodalDividendWorker` (schedule + queued runs + lease).
- Tests: idempotent rerun (no duplicates), newer correction replaces older, older letter after newer is history only,
  manual row not overwritten (review item instead), missing row → review not zero, subsidiary not written to parent,
  ambiguous symbol → review, mismatch → review, parser-breakage threshold stops the run; integration test with
  PostgreSQL for the unique keys; architecture tests (Domain/Application free of HTTP/EF).
- Acceptance: with the switch on, a daily run on prod stores the week's letters; second run adds nothing.

### Phase 3 — admin panel and backfill
- Files: `API/Controllers/AdminDividendsController.cs` (runs, backfill start/stop/resume, review list/actions, manual
  edit, coverage, single-symbol fetch), Application use cases, `CodalDividendBackfill` windows; frontend
  `routes/admin_.data.dividends.tsx`, `components/admin/dividends-page.tsx` (5 tabs), link in the admin data index.
- Tests: controller authorization (admin only), backfill resume after simulated crash continues at the right window and
  page, stop within one letter, manual edit audit, coverage query; vitest for page logic; browser check script.
- Acceptance: owner starts a one-month backfill, stops, resumes; review queue usable; coverage lists missing symbols.

### Phase 4 — symbol card and chat
- Files: SymbolSnapshot `Dividend` section + reader, `symbol-snapshot-card-view.tsx`, Telegram picture, chat intent
  rules + composer, Data Tool `get_dividends`, guide text.
- Tests: card with/without data (no Codal call at request time), chat routing for the wordings, Telegram picture
  snapshot, MCP envelope.
- Acceptance: «شپدیس» card shows DPS 1,400 for 1405/06/31 with a Codal link; chat answers from DB only.

---

## 5. Risks, rollback, open questions

### Risks
- **R1 Codal anti-bot.** CAPTCHA and 429 seen today in a normal browser; Codal advertises a paid web service for heavy
  use. Mitigation: 2 s pace, low priority, pause on block, small daily windows, backfill spread over nights; possible
  paid source behind the same port (Q3). Terms of use are the owner's call.
- **R2 Unknown old layouts.** Parser coverage per era only after fixtures; unrecognized forms go to review.
- **R3 Wrong company attribution** (subsidiary, renamed symbol). Name check + aliases + review; never guessed.
- **R4 Rate interference with the fund fetch.** Priority gate + pause while a fund run is active; worker-only traffic.
- **R5 Worker restarts during deploy** abandon runs (seen with shareholders). Lease + resumable windows.
- **R6 Storage growth of raw bodies.** Keep body only for review rows or 90 days (Q6).

### Rollback
Each phase is behind `CodalDividends:Enabled` (and `BackfillEnabled`); turning it off stops all DPS requests at once.
The migration is additive; rolling back the app leaves unused tables. Phase 1's gateway refactor is the only change to
existing behaviour; it is guarded by the existing fund/catch-up tests and can be reverted on its own.

### Open questions (OQ-622…OQ-629; Q2–Q7 answered 2026-12-17 by the owner: as proposed)
1. **Q1 Measurements and fixtures.** Codal blocked my browser test today. Can you (a) read `Total` for `LetterType=20`
   for 1404/01/01–1404/12/29 and for 1405/01/01–1405/09/26 (and the same with `Childs=false`), and (b) save the page
   HTML (Ctrl+S) of: شپدیس 1405/06/31, one «اصلاحیه», one letter from ~1398 and one from ~1395? Alternative: a small
   read-only admin probe on the production server (like the F199 probe) that counts `Total` per year and stores 3
   sample bodies per year — one extra release.
2. **Q2** Keep `Childs=true` as verified, or use `Childs=false` if it removes subsidiary letters?
3. **Q3** Do you want to evaluate Codal's paid web service instead of scraping, given today's CAPTCHA?
4. **Q4** Accept the per-process gate (API one-off clicks) or require a cross-process pace (Redis/Postgres)?
5. **Q5** Check tolerance (proposed 0.5% or 1 M rial), and on mismatch: store + review (proposed) or hold until reviewed?
6. **Q6** Keep raw letter bodies: review rows only / 90 days (proposed) / forever?
7. **Q7** Backfill depth: 5 fiscal years first (proposed), extend later?
8. **Q8** (phase 4) Credits for a DPS chat answer and the card wording.
