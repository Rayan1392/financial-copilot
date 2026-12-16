# Specs Index

Each subfolder contains one user story and its implementation tasks. The numbered folders identify capabilities, not a strict implementation sequence; the dependency map below governs sequencing where capabilities overlap.

## Implementation Control File

> **Superseded (2026-11-09):** work selection and approval follow [FEATURE_DEVELOPMENT_WORKFLOW.md](./FEATURE_DEVELOPMENT_WORKFLOW.md). The owner decides which feature is worked on; agents do not select checklist items, and implementation needs explicit Gate A and Gate B approval. [implementation-checklist.md](./implementation-checklist.md) remains a historical completion ledger. New specs start from [`_template/`](./_template/); owner decisions go to [open-questions.md](./open-questions.md), defects to [bugs.md](./bugs.md), deferred ideas to [backlog.md](./backlog.md). The original instruction below is kept for history.

Implementation agents must use [implementation-checklist.md](./implementation-checklist.md) as the ordered execution and completion ledger. Read the selected story and task file from this index, but mark work in the checklist only after its completion gate and verification evidence are satisfied.

---

## Financial Statement Value Search

- `075-company-product-revenue-mix` change [`product-mix-answer-image-share`](075-company-product-revenue-mix/changes/product-mix-answer-image-share/design-proposal.md) — Gate A+B approved 2026-11-28, implemented locally 2026-11-28, not released; real-device check (AC-06) open with the owner: the product revenue mix answer («ترکیب فروش محصولات ‹نماد›») can be copied («کپی تصویر») or shared as a PNG of the whole answer, using the image mechanism of the Feature 159 gauge change.
- `125-industry-relative-valuation-ranking` change [`comparison-answer-image-share`](125-industry-relative-valuation-ranking/changes/comparison-answer-image-share/design-proposal.md) (OQ-157 to OQ-159) — Gate A+B approved 2026-11-27, implemented locally 2026-11-27, not released; real-device check (AC-08) open with the owner: an own-industry comparison answer can be copied («کپی تصویر») or shared as a PNG of the whole answer with the full table, using the image mechanism of the Feature 159 gauge change.
- `131-financial-statement-value-search` — internal Application service for exact values in the latest persisted financial statement.
- `132-ai-financial-statement-value-search` — expose Feature 131 through the existing AI query facade for natural-language exact-value identification questions.

## Schema-Aware Query and Catalog Lifecycle

- `141-schema-aware-semantic-query-engine` — add a catalog-governed, structured-plan fallback for generic questions over explicitly approved persisted financial data; generate, enrich, validate, document, index, and maintain the version-controlled semantic database catalog before production query execution is enabled.

## Manual Data Acquisition

- `142-manual-noavaran-financial-statement-backfill` — add a DataAdmin-only, company/year/period/category scoped Noavaran current-API financial statement backfill to `/getCompanyId`, reusing provider acquisition and normalized persistence.
- `143-telegram-financial-statement-report-trigger` — recognize authorized CodalMirror financial-statement announcements and invoke Feature 142's application service through Feature 130/133's existing Telegram channel boundary.

## Account Profile

- [`160-self-service-profile-editing`](./160-self-service-profile-editing/user-story.md) — let users update their local profile, verify contact-mobile and email changes, change passwords, and manage profile photos from desktop and mobile.

## Financial Statement Reporting

- `144-quarterly-financial-reports-table` — proposed, read-only quarterly income-statement comparison table over persisted statement observations, with standalone-quarter normalization, typed comparisons, and traceable source/calculation evidence.
- `154-ai-balance-sheet-report` — implemented locally (uncommitted), release gates open: V2-only read-only balance-sheet (ترازنامه / صورت وضعیت مالی) report over persisted Noavaran standalone statements. Banking and General templates are selected by `QuarterlyFinancialReports:BankingIndustryGroupId`. It adds a two-date comparison with five typed baselines, a funding-structure chart, and PNG and text renderings. It reuses Feature 144's fiscal-calendar policy and coexists with Feature 083's full statement table. Open gates: E-5 in each non-Development environment, E-1/E-2/E-8 evidence, and E-7 visual sign-off (see `154-ai-balance-sheet-report/ImplementationReport.md`). Change `bug-043-test-factory-flag-isolation` (Gate A+B approved 2026-11-23, tests only): the 154, 161 and 121 endpoint test factories pin the flags they measure instead of inheriting them from `appsettings.json`.

- `161-ai-cash-flow-statement-report` — **Gate A (amended) and Gate B approved 2026-11-14; implementation in progress locally.** V2-only cash-flow statement (صورت جریان‌های نقدی) report: Codal operating cash flow is item 122 minus item 121; item 128 is a cross-check. Includes a separate FX reconciliation step, General and Banking templates by GroupId, standalone quarters from cumulative statements, waterfall chart, and PNG. Live Development verification and PostgreSQL integration verification remain open. `user-story.md`, `tasks.md`; OQ-074…OQ-087 answered.
- `162-context-aware-financial-report-follow-up` — **Gate A (amended) and Gate B approved 2026-11-15; implemented on branch `feature/162-report-discussion` merged into local `develop` (not pushed); flag `ReportDiscussion:Enabled` off.** V2-only Report Discussion: questions about the conversation's active report (quarterly income statement, balance sheet, company monthly sales) are answered by one grounded model call before the dialogue gate, with no keyword rules; numbers come only from report facts and deterministic calculations; 1 credit per answer, 0 for non-answers. Cash-flow family (2 credits) deferred until Feature 161 is done. `design-proposal.md`, `user-story.md`, `tasks.md`; OQ-088, OQ-089 answered. Change `sol-deep-analysis-web-search` (Gate A and Gate B approved 2026-11-20; implemented locally on branch `change/162-sol-deep-analysis-web-search`, uncommitted; flag `GroundedAnalysis:Enabled` off): analysis with `gpt-6.2-sol`, Simple / Deep depth, optional web search with per-section sources, fixed credits 8 / 12 / 16 / 25, a one-sentence score reason, and Telegram price line and offer buttons. Also changes Feature 163. T00 and T15 wait for OpenAI credit. Docs: `docs/grounded-analysis-operations.md`, `docs/providers/openai-grounded-analysis.md`. Change `local-company-data-context` (Gate A with amendments G1–G3 and Gate B approved 2026-11-22; implemented locally on branch `change/162-local-company-data-context`, uncommitted; flag `GroundedAnalysis:DataPack:Enabled` on by default): every 162 / 163 analysis sends a `<company_data>` pack (income statement, balance sheet, cash flow, monthly production and sales trend, the same data as the chat answers) and tells the model not to search the web for those figures; larger input budgets with degradation instead of the "too large" refusal (BUG-042).
- `163-symbol-grounded-fallback-answer` — **Gate A and Gate B approved 2026-11-16; implemented on branch `feature/163-symbol-grounded-fallback` (worktree `D:/wt/f163`, uncommitted); flag `SymbolGroundedFallback:Enabled` off.** V2-only fallback: a question that names exactly one company and ends `Unsupported` (including valuation and investment-advice questions, not technical analysis) is answered from that company's quarterly income statement by one bounded model call. The statement is not shown; it is stored hidden in the payload (`GroundingReport`) and becomes the active report for Report Discussion. 2 credits per answer; every failure keeps the original non-answer at zero credits. With `GroundedAnalysis:Enabled` on (162 change `sol-deep-analysis-web-search`), the fallback becomes an Analysis Offer that runs only after the user confirms a tier.
- `164-admin-ai-conversation-logs` — **Gate A and Gate B approved 2026-11-20 (with the BUG-037 fix, OQ-119 (a)); merged into `develop` 2026-11-20; open: OQ-120 (status-filter cost), production `EXPLAIN` (task 7.2).** Change `unresolved-actor-identity` (Gate A+B 2026-11-23): API client / unknown actor ID and actor dialog for rows without a user account. Admin page «تاریخچه پرسش و پاسخ کاربران»: cross-user, server-paged and filterable list of question/answer turns over the existing `Conversations`/`Messages` (Feature 149 turn semantics), details drawer rendering the stored answer read-only with the chat's own components; `admin.users.read`, audited full reads, no new storage.
- `165-admin-in-app-messages` — **Gate A and Gate B approved 2026-11-22.** Admin-to-user web inbox, desktop/mobile unread indicators, and reply-enabled support conversations with a shared admin queue. OQ-129 tracks the support handoff. See [design](165-admin-in-app-messages/design-proposal.md), [story](165-admin-in-app-messages/user-story.md), and [tasks](165-admin-in-app-messages/tasks.md).
  - [User-initiated support](165-admin-in-app-messages/changes/user-initiated-support/design-proposal.md) — **Gate A and Gate B approved 2026-11-25.** Users start and track support requests from the existing inbox. See the [implementation plan and verification](165-admin-in-app-messages/changes/user-initiated-support/tasks.md). The baseline rollout and support handoff remain open.

## Admin Analytics

- `037-frontend-admin-panel`
  - [Admin sidebar and user filters](037-frontend-admin-panel/changes/admin-sidebar-and-user-filters/tasks.md) — **Gate A and Gate B approved 2026-12-02.** BUG-094: the desktop sidebar fits the screen (fixed header and account card, scrolling grouped menu, one-line items); the user directory search gets a collapsible filter panel (closed by default), labelled groups and removable active-filter chips. Frontend only; open: OQ-317 (Jalali dates), AC-07 owner check.
- `146-unified-user-management-and-customer-360`
  - [Credit report and tabbed «آمار کاربران»](146-unified-user-management-and-customer-360/changes/user-stats-credit-report/tasks.md) — **Gate A and Gate B approved 2026-12-09.** The user stats page has four tabs (overview, subscription and credit, analysis, trend); the new tab shows remaining credit by plan, a user list with last login and last question, filters, sorting and CSV. Also fixes BUG-141 (directory plan credit always 0).
- `055-frontend-data-management-console`
  - [«عملیات داده» console redesign](055-frontend-data-management-console/changes/data-operations-redesign/tasks.md) — **Gate A and Gate B approved 2026-12-02.** The data console uses the admin console's dark grouped sidebar; every page except the fund-portfolio pages is in Persian with Tehran Jalali times (OQ-318), Persian names for codes (OQ-319), aligned run tables with a detail side panel and confirmation dialogs for risky actions; the overview's fund-portfolio block is restyled only (OQ-320). Frontend only; open: AC-08 owner check.
- `155-admin-unanswered-question-demand-report`: proposed, read-only admin report of customer questions the assistant does not answer. It separates customer, internal, and automation channels, assigns each turn a coverage bucket (including soft non-answers and misroutes), groups gaps into roadmap themes ranked by distinct users, and shows example questions (audited) and the weekly trend. Reference SQL (classifier v1) is in `queries.sql`; it was validated against a production snapshot on 2026-11-09.

## Chat Experience

- `166-market-research-guide` — **Gate A and Gate B approved 2026-11-27; implemented locally 2026-11-28.** Public Persian guide with grouped Sapio examples, original captures, and example drafts. Discoverable in the home-page introduction, desktop navigation, and mobile account menu. See the [design](166-market-research-guide/design-proposal.md), [story](166-market-research-guide/user-story.md), and [verification status](166-market-research-guide/tasks.md).

- `156-symbol-snapshot-default-card`: Gate B approved 2026-11-09; implemented locally (uncommitted), flag off, live Development check open. A message that is only an eligible ticker gets one card (latest price, monthly sales, quarterly report) and next-step buttons instead of a refusal, on the V2 path behind `SymbolSnapshot:Enabled`. Change `symbol-card-enrich` (2026-12-16, Gate A+B approved): daily technical gauges on the card, chips = symbol menu (cap 12), «تحلیل تکنیکال» in the menu, card picture (web + Telegram), 3 credits for a card with data, 1 credit per web picture tap (OQ-570/571).

- `150-shared-chat-routing-intent-and-entity-resolution-fixes/changes/unavailable-capability-refusals-and-answer-correctness`: Gate B approved 2026-11-11; implemented on branch `track/a-routing-answer-correctness` (uncommitted). Technical-analysis, valuation, and buy-advice questions get a fixed refusal with follow-ups instead of an unrelated table (BUG-004, BUG-005); price answers lose the wrong «واحد: میلیون ریال» note (BUG-006); a metric with no value is NoData and free (BUG-007).

- `159-capability-source-map-comprehensive-analysis`: Gate B approved 2026-11-10; implemented on branch `feature/162-capability-source-map` (uncommitted), map empty by default. «تحلیل جامع X» answers from the CyclicalWaves v2 analyses while the provider stays NoavaranAmin: title and whole summary, fixed TahlilApp link (ADR 0001). Changes: `latest-analysis-teaser` (preview of the latest analysis), `bug-020-technical-analysis-topic`, `per-analysis-link` (withdrawn), `max-plan-full-analysis-text` (Gate B 2026-11-11, branch `track/a-routing-answer-correctness`, uncommitted: whole text for Max). Change `analysis-recency-window` (Gate A+B 2026-11-16): TahlilApp analyses older than 30 days are never shown; no recent analysis goes to the Feature 163 fallback.
  Valuation gauge cards: `standalone-valuation-gauge-cards` (v1.29.2), `valuation-gauge-cards-visual-refresh` (v1.30.0),
  `valuation-gauge-per-card-credits` (Gate A+B 2026-11-26: one credit per usable card, fixed settlement in every billing
  mode, hold raised before the read) and `valuation-gauge-starter-card` (Gate A+B 2026-11-26, implemented locally, uncommitted: the wide
  «گیج‌های ارزش‌گذاری گدنا» starter card with a half-dial heads the desktop grid and the phone list while the API reports
  gauge cards available; released v1.32.0). `fix-starter-emerald-text-contrast` (BUG-049, Gate A+B 2026-11-26,
  released v1.32.1: the light-theme emerald badge and phone topics reach 4.5:1).
  `equilibrium-below-lower-bound-label` (OQ-137, Gate A+B 2026-11-26, implemented locally: «زیر حد پایین» with the
  absolute value below the range, card and text answer).
  `equilibrium-band-green-red` (Gate A+B 2026-12-05): the equilibrium price band uses the dials' six green/red band
  tokens, green below the midpoint and red above it; the blue `--gauge-eq-*` tokens are gone.
  `equilibrium-distance-from-price` (OQ-164 to OQ-167, Gate A+B 2026-11-28, implemented locally, not released): the
  equilibrium card measures the distance to the lower bound, the midpoint and the upper bound from today's price and
  names the direction with a word («تا میانه ۳۳٫۲٪ رشد»); it replaces «تا میانهٔ بازه» and «زیر/بالای حد پایین» in new
  answers.
  `equilibrium-intraday-price` (OQ-187, OQ-188, Gate A+B 2026-11-28, implemented locally, not released): the equilibrium
  card's price is today's latest intraday trade with no freshness limit until `ValuationGaugeCards:DailyPriceReadyTehran`
  (19:00), then today's daily row when it exists; Feature 125 keeps the 15-minute rule.
  `valuation-gauge-answer-image-share` (OQ-153 to OQ-156, Gate A+B 2026-11-27, implemented locally 2026-11-27, not
  released): a gauge answer can be copied («کپی تصویر») or shared as a PNG of its cards, drawn in the browser from an
  off-screen render of the same card component at a fixed width; text fallbacks remain. Real-device check (iOS Safari,
  Android Chrome, Telegram Desktop paste) is open with the owner.
  `valuation-gauge-forward-ratio` (OQ-136, Gate A+B 2026-11-26, committed on develop 2026-11-27, not released, flag
  `ValuationGaugeCards:ForwardEstimate:Enabled` off by default): Sapio's own forward P/E and P/S estimate «(برآورد ساپیو)»
  from 12 months of sales, 4-month YoY growth and the median 8-quarter margin, as a dashed needle on the card and a
  line in the text answer; no migration, no billing change.

- `081-ai-financial-statement-period-analysis-query/changes/period-analysis-feature-flag`: Gate A (option B) and Gate B approved 2026-11-20; implemented locally (uncommitted). `FinancialStatementPeriodAnalysis:Enabled` switches 081's fixed statement summary off (off in `appsettings.json`); on V2 a question 081 would answer ends unsupported at zero credits so the Feature 163 analysis offer can follow. Statement tables are unchanged.

## Mobile Experience

- `176-native-android-app` — **Gate A and Gate B approved 2026-12-01.** Local Compose debug build and native password sessions implemented. TahlilApp sign-in and private beta verification are pending. [Design](176-native-android-app/design-proposal.md), [story](176-native-android-app/user-story.md), [implementation plan](176-native-android-app/tasks.md), and [verification](176-native-android-app/ImplementationReport.md).
- `153-mobile-pwa-workspace` — mobile-first workspace at `/m` (chat, history, market, watchlist, account), device routing behind a rollout flag, and an installable PWA that caches static assets only.
- `153-mobile-pwa-workspace/changes/mobile-ui-refresh`: Gate B approved 2026-11-12; implemented on branch `feature/153-mobile-ui-refresh` (uncommitted). Larger type scale, self-hosted fonts (app-wide), Phosphor icons behind one mobile icon module, and redesigned `/m` screens with shorter copy. Frontend only; OQ-073 (disclaimer placement) open.
- `153-mobile-pwa-workspace/changes/starter-cards-symbol-picker`: Gate A and Gate B approved 2026-11-27; implemented 2026-11-27. Six starter cards on `/chat` and `/m` no longer name a fixed symbol: they show a short label with a «نماد» slot and open a symbol picker (dialog on desktop, bottom sheet on the phone) with type-ahead search, the watchlist symbols and an example symbol; the picked symbol sends the card's unchanged question. «ترکیب فروش» and «عملکرد محصول» stay fixed examples marked «نمونه»; the switched-off watchlist personalization of the cards is removed.
- `153-mobile-pwa-workspace/changes/dastkhat-font-typography`: Gate A and Gate B approved 2026-11-17; implemented locally. Shared Dastkhat Main + FaNum typography for desktop web and `/m`, including offline PWA fonts and Persian typography rules. Verification results and existing suite failures are recorded in `ImplementationReport.md`.

## Phase 1 Scanner MVP Specs

1. `001-project-foundation`
2. `002-auth-and-tenancy`
3. `003-financial-domain-model`
4. `004-third-party-data-provider-abstraction`
5. `005-data-ingestion-and-normalization`
6. `006-derived-metrics-engine`
7. `007-natural-language-scanner-parser` — AI Query Orchestration and internal Scanner Tool parsing
8. `008-scanner-execution-engine`
9. `009-explainable-results`
10. `010-usage-metering-and-billing-readiness`
11. `011-cache-and-performance`
12. `012-admin-data-operations`
13. `013-billing-and-credits-domain` — unified SaaS organization and direct-consumer billing bounded context
14. `014-ai-model-provider-abstraction` — hosted and local LLM/provider-neutral execution contracts

---

## Platform Evolution Specs

These specifications extend the AI-native Financial Intelligence Platform architecture without expanding the Phase 1 Scanner MVP unless a capability is explicitly promoted into delivery scope:

15. `015-financial-semantic-layer` — versioned metric ontology, aliases, formulas, policies, and extensible calculation registration
16. `016-derived-feature-foundation` — reproducible feature snapshots and asynchronous feature-computation contracts
17. `017-ai-evaluation-and-regression` — internal datasets, baselines, prompt/workflow evaluation, and regression analysis
18. `018-ai-observability-and-telemetry` — correlated AI workflow, provider, tool, cost, and latency telemetry
19. `019-conversation-memory-strategy` — consent-aware memory scope, consent service, memory audit, and memory-context injection beyond Phase 1 conversation persistence

---

## AI Orchestration and Intelligence Specs

These specs evolve the AI orchestration layer from the Phase 1 manual pipeline to a production-grade agent/workflow model and add new query intent types through the single AI facade endpoint:

- `045-symbol-metric-point-lookup` — answer direct questions about a specific symbol's metric value ("PE حفاری چقدر است؟") using `SymbolLookup`, `ISymbolLookupParser`, `CompanyResolverService`, and `ISymbolMetricLookupService`. Post-068 lookup is `Companies -> ExternalCompanyId -> DerivedMetrics`; monthly-sales intents route to the monthly-sales snapshot renderer, not generic `REVENUE`.
- `046-dynamic-metric-alias-learning` — replace code-only alias expansion with a PostgreSQL-backed dynamic alias layer; unresolved user metric terms are logged, grouped into candidates, validated, and promoted to governed aliases. The learning loop may add aliases only; it must never create metric formulas, calculators, or SQL from LLM output.
- `047-microsoft-agent-framework-orchestration-v2` — migrate AI query orchestration to a Microsoft Agent Framework V2 workflow with Agents, Workflow steps, and narrow tool adapters over existing Application services; preserve `POST /api/ai/v1/query`, V1 rollback by configuration, billing reservation/finalization, provider-neutral model resolution, telemetry, and evaluation compatibility.
- `049-llm-provider-switching-deepseek-support` — add DeepSeek as a second LLM provider behind the existing `014` provider-neutral contracts; configuration-only switching between OpenAI and DeepSeek without changing business logic, billing behavior, or frontend integrations.
- `056-native-microsoft-agent-framework-workflows` — replace the manual V2 orchestration chain with native Microsoft Agent Framework Workflow primitives for step-based execution, workflow state, telemetry, and future Deep Research / Multi-Agent expansion while preserving existing API contracts and V1 rollback.

---

## Query Intelligence and Platform Learning Specs

These specs capture and act on unanswered queries to continuously improve metric coverage, data freshness, and AI intent recognition:

- `028-missing-answer-feedback-pipeline` — capture every unanswered or partially answered query (metric gap, calculation gap, data coverage gap, data quality, parser limitation) as classified structured feedback in PostgreSQL; fire-and-forget during query execution; admin visibility; feeds future catalog expansion and ingestion prioritization.
- `046-dynamic-metric-alias-learning` — (also listed under AI Orchestration) uses the feedback pipeline from `028` as its learning signal source.

### Feature 116 — AI Sales-Growth Symbol Scanner

`116-ai-sales-growth-symbol-scanner` provides governed multi-symbol monthly-sales growth discovery through the existing AI facade. It reuses persisted normalized data and the generic scanner table, with explicit baselines for previous month, same month previous year, and the prior twelve-month average. See the [operating documentation](../docs/feature-116-sales-growth-scanner.md) for aliases, default comparison policy, supported questions, routing boundaries, and Web/Telegram behavior. Change [named-month-top-growth](116-ai-sales-growth-symbol-scanner/changes/named-month-top-growth/user-story.md) (BUG-157, Gates A and B approved 2026-12-15): «بیشترین رشد فروش در آبان» routes to the list, a named Jalali month is the target month with its own coverage, and the answer names the month and the basis month.

---

## Data Provider Implementation Specs

These specs implement concrete financial-data providers behind the `004` abstraction and feed the
`005` normalized PostgreSQL tables. The authoritative source model after spec `051`:

| Logical vendor | Physical source | Source mode | Role |
|---|---|---|---|
| NoavaranAmin | `NoavaranArchiveSql` | ArchiveOneTime | Historical/archive SQL snapshot imported once and frozen |
| NoavaranAmin | `NoavaranCurrentApi` | CurrentIncremental | Current data from Shamsi 1403 onward via NADPCO HTTP API |
| CyclicalWaves | `CyclicalWavesApi` | ExternalSnapshot | Financial statements, ratios, monthly observations; no company catalog writes |
| Tsetmc | `StockMarketDb` | MigrationBridge | Current bridge for trading statistics; being migrated |
| Tsetmc | `TsetmcWebService` | DirectFeed | Direct TSETMC ASMX ingestion (cutover active, `PrimarySourceName = TsetmcWebService`) |

### CyclicalWaves

- `148-cyclicalwaves-v2-independent-financial-data-provider` — **current CyclicalWaves integration.** TahlilApp API v2 (auth `auth.cycfx.com`, data `api.tahlilapp.com`; all 7 documented endpoints) persisted independently in schema `cyclicalwaves` (latest-state screener, reported quarterly income statements, comprehensive-analysis articles), daily Worker sync (23:30 UTC, configurable) plus DataAdmin console page, and Chat provider selection `FinancialData:ChatProvider = NoavaranAmin | CyclicalWaves` without fallback. It retires every legacy `back1.cyclicalwaves.com` endpoint, schedule and trigger below (data retained), applies C1 (legacy-derived `DerivedMetrics` excluded from NoavaranAmin reads), C2 (comprehensive analysis disabled in NoavaranAmin mode) and N1 (legacy-dependent financial-metric alerts not evaluated).
  - Shown on the gauge cards by `159-…/changes/valuation-gauge-provider-forward` ([design](159-capability-source-map-comprehensive-analysis/changes/valuation-gauge-provider-forward/design-proposal.md), [tasks](159-capability-source-map-comprehensive-analysis/changes/valuation-gauge-provider-forward/tasks.md)) — Gate A and Gate B approved 2026-11-28, implemented locally, not released: the provider value is the dashed needle «P/E آینده‌نگر»; the Sapio estimate «(برآورد ساپیو)» is kept and only fills in for a card without a provider value.
  - [Gauge and equilibrium sync during market hours and on CodalMirror announcements](148-cyclicalwaves-v2-independent-financial-data-provider/changes/intraday-gauge-sync-and-codal-trigger/design-proposal.md) — Gate A and Gate B approved 2026-11-28: daily `Full` runs at 06:00 and 19:00 Tehran, gauge and equilibrium runs every 30 minutes from 09:00 to 12:30 Tehran on trading days, and a gauge refresh of the announced symbol on CodalMirror monthly report and financial statement posts ([user story](148-cyclicalwaves-v2-independent-financial-data-provider/changes/intraday-gauge-sync-and-codal-trigger/user-story.md), [plan](148-cyclicalwaves-v2-independent-financial-data-provider/changes/intraday-gauge-sync-and-codal-trigger/tasks.md)).
  - [Provider forward value of the gauges](148-cyclicalwaves-v2-independent-financial-data-provider/changes/gauge-forward-field/design-proposal.md) — Gate A and Gate B approved 2026-11-28, implemented locally, not released: the `forward` member of the P/E and P/S gauge response is ingested and stored (`GaugeDetails.Forward*`, one additive migration). Nothing user-visible changes. See [tasks and verification](148-cyclicalwaves-v2-independent-financial-data-provider/changes/gauge-forward-field/tasks.md).
  - [Gauge fetch time on unchanged values](148-cyclicalwaves-v2-independent-financial-data-provider/changes/fix-gauge-fetch-time-on-unchanged-values/design-proposal.md) — BUG-052, Gate A and Gate B approved 2026-11-27, implemented locally, not released: an unchanged P/E or P/S gauge still refreshes `GaugeDetails.FetchedAtUtc`, so the Feature 125 comparison on v2 and the gauge cards stay available on closed market days. See [tasks and verification](148-cyclicalwaves-v2-independent-financial-data-provider/changes/fix-gauge-fetch-time-on-unchanged-values/tasks.md).
- The entries below (020, 065, 067, 070, 071, 073, 114, 126, 127) are **superseded** and 115/125 are **disabled** by Feature 148.
- `020-cyclicalwaves-data-provider` — CyclicalWaves HTTP API provider for financial statements, monthly observations, and valuation ratios. **No longer writes to the `Companies` catalog** (change request, order 48); resolves linkage through existing NADPCO-backed company/symbol metadata.
- CyclicalWaves sales and valuation fields are provider-precomputed company-level facts. Monetary sales fields are source-unit Rials and must be persisted as-is under passthrough/source policies; PE/PS ratios are unitless and must also be stored as-is. Do not apply Noavaran million-Rial conversion or raw line-item aggregation rules to CyclicalWaves values.
- `070-cyclicalwaves-monthly-sales-average-snapshot` — CyclicalWaves-only monthly/latest sales snapshots default to `MONTHLY_SALES`, `AVG_12M_MONTHLY_SALES`, YTD, and YTD-to-previous-month, with the mandatory Persian average header `متوسط فروش ۱۲ ماهه`; explicit same-period requests use prior-year same-month sales instead. This does not modify Noavaran spec 069 behavior.
- `071-cyclicalwaves-derivedmetrics-full-snapshot-persistence` — CyclicalWaves-only persistence fix so all supported `/api/custom-filtering/ticker/{ticker}` sales, profit, margin, monthly, and valuation snapshots reach `DerivedMetrics` with Rials passthrough evidence instead of only the narrow monthly-sales subset.
- `114-cyclicalwaves-ps-visualization-data-sync` — configuration-gated Worker synchronization of CyclicalWaves P/S gauge buckets/boundaries, current TTM/Forward values, and the full provider-point-identified historical series for `NoavaranEligibleCompanies.CompanyIsin`, with idempotent persistence and no vendor call on the AI path.
- `115-ai-ps-gauge-and-chart-experience` — explicit P/S-gauge AI intent plus standalone gauge/history visualization, and an optional compact gauge on the existing monthly-sales trend chart/export controlled by `CyclicalWavesPsVisualization:IncludeGaugeInMonthlySalesTrendChart`.

### Noavaran Amin Archive (NoavaranArchiveSql / CodalDB)

Historical SQL Server source. One-time import only; recurring sync targets the current API, not this source. Architecture test enforces no recurring hosted worker against the archive source.

1. `021-codaldb-provider-foundation` — read-only SQL gateway returning `ProviderRawPayload`, health, resilience, options/secrets, DI.
2. `022-codaldb-company-symbol-sync` — company/symbol normalization + canonical-symbol linkage (`InstCode`→ISIN→`CoTSESymbol`→`CompanySymbol`; never `InstrumentRef`).
3. `023-codaldb-financial-statement-ingestion` — curated income/balance line items, canonical audited/consolidated/restated variant selection, fiscal-period mapping.
4. `024-codaldb-monthly-activity-ingestion` — monthly production/sales normalization.
5. `025-codaldb-precomputed-ratios` — curated vendor-precomputed ratios persisted as scannable derived-metric observations (`codal-ratio-source-v1`).
6. `026-codaldb-derived-growth-metrics` — engine-derived YoY/QoQ growth for revenue, net profit, operating profit, gross profit, EPS, EBIT, equity + vendor-precomputed growth ratios.
7. `027-codaldb-scheduled-sync-and-recalculation` — incremental sync orchestrator (watermark on `ModifiedDateTime`) + provider-agnostic `MetricRecalculationProcessor` outbox drainer so derived metrics are precomputed after ingestion.
8. `029-financial-statement-schema-fix` — additive `StatementType` column on `FinancialStatements`, corrected unique key `(ProviderName, ExternalStatementId, StatementType)`, and fixes to all three statement normalizers (CyclicalWaves, CodalDb, configured HTTP provider) to prevent `PeriodType`/`StatementType` confusion.
9. `051-noavaran-archive-and-current-api-strategy` — correct source model: rename `CodalDb` → `NoavaranArchiveSql` and `NadpcoApi` → `NoavaranCurrentApi` throughout; add `ProviderSources` catalog, `LogicalVendor`/`PhysicalSource`/`SourceMode` provenance on `Companies`/`FinancialStatements`/`MonthlyReports`/`ProviderSyncRuns`; add `ISourceFreshnessReader`; establish 1403 Shamsi archive/current boundary.
10. `052-noavaran-archive-one-time-import` — DataAdmin lifecycle for the frozen archive: dry-run, import, validate, freeze, re-import actions with `ArchiveImportRuns` and `ArchiveFreezeStates` persistence; `ArchiveCoverageReader`; additive `SourceProvider` on scanner citations.

### NADPCO HTTP API (NoavaranCurrentApi)

Authenticated HTTP source at `https://data3.nadpco.com`. Coexists with the archive source and is the only recurring fundamentals sync target from Shamsi 1403 onward. **`NADPCO` is the authoritative company catalog source**; the `NoavaranEligibleCompanies` PostgreSQL view scopes per-company requests to equities only (`PrecedencyRight = 0`, markets: بورس/فرابورس/پایه).
Noavaran monthly activity is raw product/service line-item data. Monetary monthly sales values are source-unit million Rials and must be aggregated and normalized to the platform canonical monetary unit during ingestion/recalculation, never during AI query execution.

1. `038-nadpco-api-provider-foundation` — token authentication, secrets, resilience, health, raw payload capture, and provider routing.
2. `039-nadpco-api-company-catalog-sync` — `/api/v3/BaseInfo/Companies` normalization and cross-provider canonical symbol linkage. Authoritative company catalog: clean-slate backfill via `CompanyCatalogCleanSlate` DataAdmin operation; non-destructive daily `CompanyCatalogRefresh` scheduled run. Every NADPCO company field persisted in `Companies` or related normalized tables; no field remains evidence-only.
3. `040-nadpco-api-financial-statement-sync` — balance sheet, income statement, and cash flow API ingestion with curated item mappings, corrected `StatementType`, and DataAdmin fiscal-year/period-scoped queueing.
4. `041-nadpco-api-fundamental-index-sync` — curated vendor-precomputed fundamental indexes persisted as source-marked scannable metrics.
5. `042-nadpco-api-monthly-activity-sync` — product-sales and service-sales monthly activity normalization.
6. `043-nadpco-api-sync-orchestration` — bounded full/incremental orchestration, per-dataset progress, overlap reconciliation, `CompanyCatalogCleanSlate`/`CompanyCatalogRefresh` run modes, DataAdmin operations, telemetry, cache invalidation, and its change for manual company monthly backfill by Shamsi year.
7. `044-nadpco-api-scheduled-sync-worker` — automatic scheduled incremental synchronization through the bounded orchestration pipeline; disabled by default pending vendor token confirmation; daily `CompanyCatalog` refresh included.
8. `050-nadpco-api-all-fundamental-index-catchup` — DataAdmin-only catch-up mode for all local NADPCO company fundamental indexes from Shamsi 1403 through 1405 using `CompanyFundamentalIndex/Values`; all vendor observations persisted to `NadpcoFundamentalIndexObservations`; only reviewed indexes promoted to governed `DerivedMetrics`.
9. `053-noavaran-current-api-ingestion` — current API ingestion from Shamsi 1403 onward: gap report (`GET /api/v1/admin/noavaran-current/gaps`), backfill with optional `fromShamsiYear` override, health endpoint; relies on the existing NADPCO sync pipeline (no second ingestion path).
10. `057-nadpco-monthly-activity-freshness-and-sales-lookup` — two-phase monthly-activity acquisition: Phase A DataAdmin-only reverse backfill walking Shamsi months newest-first with durable per-month progress and a completion marker; Phase B steady-state scheduled refresh of the previous Shamsi month only after the marker exists; governed `MONTHLY_SALES`, `MONTHLY_SALES_QUANTITY`, `MONTHLY_PRODUCTION_QUANTITY`, `MONTHLY_SALES_RATE` metrics with Persian aliases so AI answers monthly sales questions from normalized data. Monthly production/sales lookup responses intentionally omit `LATEST_PRICE` and `DAILY_CHANGE_PCT`.
11. `059-monthly-activity-output-type-segmentation` — fetch all 5 `outputTypeId` variants (0–4) per company-month from `ProductSales`; persist each as a separate `MonthlyReports` row with `OutputType` column; `MonthlyActivityOutputTypeResolver` routes AI queries to single-month or YTD rows, and grouped monthly production/sales views suppress market quote context.
12. `082-noavaran-financial-statement-full-item-and-variant-persistence` — expand current-API financial-statement ingestion so statement requests may use `items: []`, all returned vendor items are persisted, and same-period standalone (`IsComposing = false`) and consolidated (`IsComposing = true`) variants remain separately retrievable instead of being collapsed before persistence.
13. `134-noavaran-service-sales-fallback` — for each eligible company-month, use ProductSales first and call ServiceSales only after a successful empty/no-usable-data response; persist service line items idempotently and refresh the existing monthly trend snapshot/chart. This is a per-period endpoint fallback, not permanent company classification.

---

## Trading Statistics Implementation Specs

These specs add trading statistics from TSE market data sources into the normalized time-series tables (`IntradayTradeSnapshots`, `DailyInstrumentTrades`, `IntradayIndexSnapshots`, `DailyIndexSnapshots`, `LatestMarketQuotes`).

- `030-stockmarketdb-trading-statistics-sync` — registered TSE instruments, intraday trade snapshots, daily instrument trades (`Tse.TradeRefined`), intraday indices, historical daily-index backfill (`Tse.IndexNew`), and PostgreSQL latest-quote projections from the `StockMarketDB` MS SQL Server bridge.
- `054-stockmarketdb-to-tsetmc-direct-feed-migration` — planned migration from the `StockMarketDB` bridge to direct TSETMC ASMX ingestion. Phase 1: bridge stabilization + provenance stamping + `IMarketQuoteSourcePriority` config. Phase 2: `TsetmcWebServiceClient` (raw SOAP 1.1, no WCF), direct feed into canonical tables with `TsetmcWebService` provenance. Phase 2b: `TsetmcPollingWorker` on Iranian market calendar (intraday every 60 s during 09:00–12:30 IRST, end-of-day after market close, Sat–Wed only). Phase 3: parallel validation + `MarketQuoteMismatches`. Phase 4: config-driven cutover (`PrimarySourceName = TsetmcWebService`, set to `StockMarketDb` to roll back).
  - [Daily sync refetches the latest stored days](054-stockmarketdb-to-tsetmc-direct-feed-migration/changes/fix-daily-sync-refetch-recent-days/design-proposal.md) — BUG-058; Gate A and Gate B approved 2026-11-29, released in v1.41.6 the same day: the daily trades and daily index syncs request the latest three stored trading dates again (`TsetmcWebService:DailyRefetchTradingDays`), so a day stored incompletely is completed by the next run ([tasks](054-stockmarketdb-to-tsetmc-direct-feed-migration/changes/fix-daily-sync-refetch-recent-days/tasks.md)).
- `168-option-comparison-answers` — **Gate A (amended) and Gate B approved 2026-11-28; implemented and pushed to `develop` the same day (`024e420f`), not released, `OptionAnswers:Enabled` off.** No follow-up button and API-only discount alert (owner, OQ-185 and OQ-186). Open: AC-23. Assistant answers that compare the options of a share: calls bought for exercise, puts, covered calls, with fees and five-level fill, plus a discount alert. Builds on 167. See the [design](168-option-comparison-answers/design-proposal.md), [story](168-option-comparison-answers/user-story.md), and [plan](168-option-comparison-answers/tasks.md).
  - [Switch for the option starter card](168-option-comparison-answers/changes/option-starter-card-switch/design-proposal.md) — Gate A and Gate B approved 2026-11-28, released in v1.41.2: the new-chat card «اختیار خرید نماد» is behind `OptionAnswers:StarterCardEnabled` (default off); typed option questions and the symbol menu are unchanged ([tasks](168-option-comparison-answers/changes/option-starter-card-switch/tasks.md)).
  - [Option card without sideways scroll](168-option-comparison-answers/changes/option-card-no-sideways-scroll/design-proposal.md) — Gate A and Gate B approved 2026-11-29, released in v1.41.3: the card shows a table at a card width ≥ 40rem and one card per contract below that and in the phone workspace; the stale-book view keeps a four-column table; nothing scrolls sideways ([tasks](168-option-comparison-answers/changes/option-card-no-sideways-scroll/tasks.md)).
  - [Order volume and traded volume](168-option-comparison-answers/changes/option-volume-columns/design-proposal.md) — Gate A and Gate B approved 2026-12-01, implemented the same day, not released: «حجم» becomes «حجم عرضه/تقاضا (سطر اول)» and «حجم معاملات» (payload version 2); the table starts at a card width ≥ 46rem; open: AC-09 (stored traded volume against the source) and AC-10 ([tasks](168-option-comparison-answers/changes/option-volume-columns/tasks.md)).
  - [Refresh of option answer cards without a charge](168-option-comparison-answers/changes/option-answer-refresh/design-proposal.md) — Gate A and Gate B approved 2026-12-02; step 1 (comparison card) implemented the same day, not released: a «به‌روزرسانی» button asks the server for the saved answer with the data stored now (`GET api/ai/v1/conversations/{id}/messages/{id}/option-refresh`), free, owner only, nothing saved; `OptionAnswers:RefreshEnabled` (default on) and `RefreshMinimumGapSeconds` (15); payload version 3. Step 2 (contract analysis, volatility, screen) committed effe1a64; step 3 (scenario, payload version 5 with the asked target prices) committed 65e377d9; change closed 2026-12-02, none released; open: AC-14 (owner), follow-ups in the backlog ([tasks](168-option-comparison-answers/changes/option-answer-refresh/tasks.md)).
  - [BUG-137 implausible option quotes + trade fee 0.103%](168-option-comparison-answers/changes/implausible-quotes/user-story.md) — Gate A and Gate B approved 2026-12-09, implemented, not released: orders at or above the bound (put ≥ strike, call ≥ share) are skipped in the fill, row state `ImplausibleOrder` «قیمت عرضهٔ غیرعادی» (payload version 4); option trade fee 0.10% → 0.103% ([tasks](168-option-comparison-answers/changes/implausible-quotes/tasks.md)).
- `169-options-analytics` — **Gate A and Gate B approved 2026-11-29 (all OQ-189–206 answered); stages 1, 3 and 4 released dark in v1.41.4 (2026-11-29); checkpoint 1.7 done (date rule H3, OQ-203); stage 2 (evaluation, shared adjusted prices, 168 HV on adjusted closes) released dark in v1.41.5 (2026-11-29); task 2.5's reference fixtures wait for the owner's tsetmc.com history of the OQ-205 symbols.** Phase P0 of the options analytics module: TSETMC `AdjPrice` ingestion and a shared `AdjustedPriceService` (backward adjustment, no look-ahead), a Domain pricing kernel (Black–Scholes–Merton, Greeks, implied and 30/60/90-day historical volatility), Feature 168 moved onto both, and market data completeness (open/low/high, price band, status, contract term changes, risk-free rate history). Phases P1–P3 (contract analytics, scenarios, screening) become Features 170–172. See the [design](169-options-analytics/design-proposal.md), [story](169-options-analytics/user-story.md) and [plan](169-options-analytics/tasks.md).
- `170-option-contract-analytics` — **Gate A and Gate B approved 2026-11-29 (OQ-207, OQ-208 answered); released dark in v1.42.0 (2026-11-29), both switches off.** Docs: `docs/option-contract-analytics.md`. Options analytics P1: price basis rule, per-contract calculator (theoretical value and difference, IV with bid–ask range, HV 30/60/90, Greeks, intrinsic and time value, break-even, simple and effective leverage, data-quality flags), trading-state reader, contract/chain/volatility APIs, chat `option_contract_analysis` and `option_volatility`, two cards, Telegram text. See the [design](170-option-contract-analytics/design-proposal.md), [story](170-option-contract-analytics/user-story.md) and [plan](170-option-contract-analytics/tasks.md).
- `171-option-scenarios` — **Gate A and Gate B approved 2026-11-29 (OQ-209, OQ-210, OQ-213, OQ-214 answered); implemented 2026-11-29, not committed or released; switch `OptionAnalytics:ScenarioEnabled` off. Open: AC-11 (owner, production), CHANGELOG line when the switch goes on.** Options analytics P2: P&L grid over underlying change, date and volatility (full BSM revaluation, fees, break-even, days-to-reach under the price band), scenario API, chat `option_scenario`, payoff chart card. Depends on 170. See the [story](171-option-scenarios/user-story.md), [tasks](171-option-scenarios/tasks.md) and `docs/option-contract-analytics.md`. Change [`scenario-direct-answer-and-feasibility`](171-option-scenarios/changes/scenario-direct-answer-and-feasibility/user-story.md) — **Gate A and Gate B approved 2026-11-29 (OQ-215–OQ-219 answered); implemented 2026-11-29, not committed or released; same switch.** Direct answer with rial and percent, executable whole-rial entry price, reachability under the price band (infeasible cells dimmed, extremes among feasible cells), full-loss threshold, interactive chart; payload version 3.
- `172-option-screening-and-iv-history` — **Gate A and Gate B approved 2026-11-29 (OQ-211, OQ-212, OQ-220–222 answered); backend implemented 2026-11-30 (not released, switches off; model-proposed filters deferred, PostgreSQL tests pass 6/6); frontend implemented 2026-11-30 (headless-browser checks pass; real devices open).** Options analytics P3: `OptionDailyAnalytics` daily snapshot (migration), backfill with dry run, IV rank and percentile, cross-underlying screener with liquidity columns, chat `option_screen`, screen card to the owner's UX requirements. Depends on 169 and 170. See the [design](172-option-screening-and-iv-history/design-proposal.md), [story](172-option-screening-and-iv-history/user-story.md), [tasks](172-option-screening-and-iv-history/tasks.md) and [UX requirements](172-option-screening-and-iv-history/ux-requirements.md).
- `173-options-learning-guide` — **Gate A approved 2026-11-30 (OQ-223–228 answered: agent's proposals); Gate B approved 2026-11-30; implemented 2026-11-30, content accepted by the owner 2026-11-30 (AC-09), not released.** Public Persian guide `/options-guide` («راهنما و آموزش اختیار معامله») from beginner to advanced with a glossary (Greeks, Black–Scholes, volatility, scenarios, screening), and a help link in every option card and option text answer (new setting `OptionAnswers:GuideUrl`). Frontend plus text composers; no database change. Depends on 168, 170, 171 (and 172 for its card). See the [design](173-options-learning-guide/design-proposal.md), [story](173-options-learning-guide/user-story.md) and [tasks](173-options-learning-guide/tasks.md).
- `174-option-paper-portfolio` — **Gate A approved 2026-12-01 (OQ-241–252 answered); slice 1 Gate B approved 2026-12-01, built 2026-12-01, released in v1.45.0 on 2026-12-01, open to all signed-in users (OQ-242 settled by the owner); AC-12 and AC-14 with the owner; change `broker-style-terminal`: Gate A approved 2026-12-01, Gate B approved 2026-12-02, implemented 2026-12-02 (group 1 in 62397fc2, groups 2–6 in 51daea71), released in v1.47.0; AC-14 and the real-data measurement (1.5) with the owner; change `underlying-search-plain-balance-words` (underlying box with company names, «قدرت خرید» / «قفل‌شده در سفارش‌ها»): Gates A and B approved together 2026-12-02, implemented 2026-12-02, not released.** Virtual option portfolio on end-of-day data for learning; design proposal, user story and tasks of slice 1.
- `175-monthly-production-sales-alerts` — **Gate A approved 2026-12-01 (OQ-253–260 answered: agent's proposals); slice 1 Gate B approved 2026-12-01 (OQ-261, OQ-262 answered); slice 1 implemented 2026-12-01, released in v1.45.0 on 2026-12-01 with both switches off; slice 2 (`changes/alerts-in-messages`, alerts in «پیام‌ها») Gate A and Gate B approved 2026-12-01 (OQ-278–282 answered), implemented 2026-12-01, not yet released; open: AC-20 owner check on production, the production run of the backtest, two EF migrations pending coordination with Features 176 and 177.** Alerts to subscribed users (Telegram, in the app, Web Push on the PWA) when a new monthly production and sales report shows a large change in company sales amount or product quantity, or a new product; two modes, credits per message, monthly spending cap. See the [design](175-monthly-production-sales-alerts/design-proposal.md), the slice 1 [story](175-monthly-production-sales-alerts/user-story.md) and [tasks](175-monthly-production-sales-alerts/tasks.md), slice 2's [design](175-monthly-production-sales-alerts/changes/alerts-in-messages/design-proposal.md), [story](175-monthly-production-sales-alerts/changes/alerts-in-messages/user-story.md) and [tasks](175-monthly-production-sales-alerts/changes/alerts-in-messages/tasks.md), the BUG-081 change [alert-settings-entry](175-monthly-production-sales-alerts/changes/alert-settings-entry/tasks.md) (settings page «هشدارها» in the account menu; both gates approved 2026-12-02), the BUG-133 change [late-monthly-reports](175-monthly-production-sales-alerts/changes/late-monthly-reports/user-story.md) (Codal catch-up of missing monthly reports and the late-report rule; both gates approved 2026-12-08, switch off), the [backtest](../docs/sql-queries/monthly-production-sales-alert-backtest.sql) and the [operations page](../docs/monthly-activity-alerts.md).
- `177-tsetmc-market-watch-feed` — **Gate A and Gate B (slice 1) approved 2026-12-01; slice 1 implemented and committed to `develop` 2026-12-01, not released when committed, all switches off.** TSETMC market watch (`MarketWatchInit`/`MarketWatchPlus`) as the intraday source for prices, the option order book and the price band, with the web service as fallback; three slices. Slice 1: client, shadow comparison, and the share count stored on `TradingInstruments`. Open: owner checks AC-09 and AC-10 in production; slices 2 and 3 not planned. [Design](177-tsetmc-market-watch-feed/design-proposal.md), [story](177-tsetmc-market-watch-feed/user-story.md), [plan](177-tsetmc-market-watch-feed/tasks.md).
- `178-chat-question-understanding` — **Gate A and Gate B (slice 1) approved 2026-12-02; slice 1 implemented and committed on `develop` 2026-12-02 (`e99a376c`), not released; open: AC-13 (owner's production export, task 7.1), AC-14 (after release), OQ-304.** Chat understands free wording and mistyped symbols. Slice 1: an in-memory symbol catalog (`ISymbolCatalog`, refreshed every 15 minutes) that `CanonicalQueryEntityResolver` and the dialogue gate read; company mentions are found by comparing the message with the catalog, not by word position («روند فروش فغدیر رو میخوام»); Persian-aware similarity (`SymbolSimilarity`); a mistyped symbol one typing slip from exactly one symbol is corrected with a notice (`SymbolCorrectionPolicy`, `CanonicalEntityResolution:AutoCorrectEnabled`), other typos get "did you mean" buttons. Slice 2 (`slice-2-question-understanding/`, Gate A and Gate B approved 2026-12-02 for D7; D9 agent-path repair deferred by the owner, BUG-086 open): implemented 2026-12-02, not committed, not released — interpretation prompt v3 with each capability's Persian names and examples and the catalog facts of the message (`CapabilityPromptSection`, `SymbolPromptFacts`), contract `QueryInterpretationProposal_v3` with `correctedText` (the model's symbol orders the "did you mean" buttons, never corrects), and one question rewrite when the question is not understood (`IQuestionRewriteProvider`, `QuestionRewrite_v1`, notice «پرسش را این‌طور فهمیدم»); switches under `QuestionUnderstanding`; open: AC-12 (owner's live run, `scripts/ai/178-slice2-live-eval.ps1`), OQ-314, OQ-315, OQ-316; see `slice-2-question-understanding/ImplementationReport.md`. Slice 3 (golden set) is not planned yet. Open for slice 1: AC-13 (replay on the owner's production export), AC-14 (owner check after release). See `ImplementationReport.md`.
- `179-fund-portfolio-answers` — **Gate A and Gate B (slices 1–2) approved 2026-12-02; slices 1–2 implemented 2026-12-02 on branch `feature/179-fund-portfolio-answers`, not released, switch `FundPortfolioAnswers:Enabled` off.** A data admin imports a fund's monthly portfolio workbook by hand (`/admin/fund-portfolio`); chat answers «پرتفوی اهرم» with a card of the month's holdings and changes. Supersedes the manual upload of 101/111 and the read side of 105/108/109 (OQ-305); those specs stay as they are. Fixes BUG-067. Slice 3 (follow-up questions) needs its own Gate B. [Design](179-fund-portfolio-answers/design-proposal.md), [Story](179-fund-portfolio-answers/user-story.md), [Tasks](179-fund-portfolio-answers/tasks.md) Change [unresolved-backfill](179-fund-portfolio-answers/changes/unresolved-backfill/user-story.md) (2026-12-05): matching rules shared by the import and a backfill of stored lines without a symbol. Change [unlisted-funds](179-fund-portfolio-answers/changes/unlisted-funds/user-story.md) (2026-12-05): funds with no exchange symbol registered by name (manual and Codal paths), chat by name, cleanup of Codal symbols stored as symbols. Change [multi-sheet-import](179-fund-portfolio-answers/changes/multi-sheet-import/user-story.md) (BUG-110, 2026-12-05): continuation sheets, carry rows, «ریال» unit row, commodity certificates, completeness check and rebuild of stored reports. Change [nonequity-workbooks](179-fund-portfolio-answers/changes/nonequity-workbooks/user-story.md) (BUG-116, 2026-12-07): Codal workbooks of commodity, fixed-income, project and real-estate funds, `.xls`, hidden sheets, period rules, Codal attachments page with `&#39;`. Change [codal-subfund-detection](179-fund-portfolio-answers/changes/codal-subfund-detection/user-story.md) (BUG-127, 2026-12-08): umbrella sub-funds of multi-attachment Codal letters matched by description, file text and one-to-one assignment; manual fund choice on review rows.
  - [Portfolio accuracy](179-fund-portfolio-answers/changes/portfolio-accuracy/design-proposal.md) (BUG-107, OQ-362–OQ-367) — **Gate A and Gate B approved 2026-12-05.** Rights lines are their own instrument, the «افزایش سرمایه» column is read, each holding's month is split into trades / corporate actions / identifier transfers / unexplained difference, round trips and issuer-level concentration on the card, adaptive amounts; admin reprocess of stored reports. Golden test: the official Ebtekar Aban 1405 workbook. [Story](179-fund-portfolio-answers/changes/portfolio-accuracy/user-story.md), [Tasks](179-fund-portfolio-answers/changes/portfolio-accuracy/tasks.md)
- `180-fund-holders-answers` — **Gate A and Gate B (slice 1) approved 2026-12-03; slice 1 implemented 2026-12-03 on branch `feature/180-fund-holders-answers`, not released, switch `FundHoldersAnswers:Enabled` off; migration `AddFundHoldersIndexes`.** Chat answers «کدام صندوق‌ها فولاد دارند؟», «… وارد / خارج شدند», «… خریدند / فروختند» for one share over the last 1–6 months of the monthly fund reports imported for 179, with a card of holders, entries, exits, buyers and sellers. Slice 2 (questions without a share, fund-type filters) is in `specs/backlog.md`. [Design](180-fund-holders-answers/design-proposal.md), [Story](180-fund-holders-answers/user-story.md), [Tasks](180-fund-holders-answers/tasks.md)
- `181-tsetmc-major-shareholders` — **Gate A and Gate B approved 2026-12-03 (OQ-327–332 answered, OQ-330 amended by the owner); implemented 2026-12-03 on branch `feature/181-tsetmc-major-shareholders`, not committed, not released, switches `TsetmcShareholders:Enabled` and `ScheduleEnabled` off; migration `Feature181MajorShareholders`.** Holders of 1% or more of every ordinary share from the TSETMC CDN API, stored only when the list changes, dated with the Tehran day of the read; scheduled attempts Saturday–Tuesday 19:00 and Wednesday 22:00 with retries until Friday 20:00; manual runs for all symbols or one symbol on the admin page «سهامداران عمده». Open: AC-10 owner check in production. Change `history-backfill` (Gate A and Gate B approved 2026-12-03; implemented 2026-12-03 on branch `feature/181-shareholder-history-backfill`, not released; migration `Feature181ShareholderBackfill`; open: AC-12 and AC-13 owner checks): an admin reads the lists of up to 400 earlier days once through TSETMC's dated service, for all symbols or one, as a queued run that pauses for the daily runs and continues after a stop or restart — [Design](181-tsetmc-major-shareholders/changes/history-backfill/design-proposal.md), [Story](181-tsetmc-major-shareholders/changes/history-backfill/user-story.md), [Tasks](181-tsetmc-major-shareholders/changes/history-backfill/tasks.md). Change `latest-session-date` (BUG-102; Gate A and Gate B approved 2026-12-04, OQ-354–356 as proposed; implemented 2026-12-04 on branch `claude/project-thread-mfyidk`, not committed, not released; migration `Change181LatestSessionDate`; open: AC-11 owner check): a snapshot keeps the latest session it was read and found the same on (`ConfirmedThrough`), so the admin page and the Feature 182 card (schema version 2) are dated by that session and show no change when it brought none — [Design](181-tsetmc-major-shareholders/changes/latest-session-date/design-proposal.md), [Story](181-tsetmc-major-shareholders/changes/latest-session-date/user-story.md), [Tasks](181-tsetmc-major-shareholders/changes/latest-session-date/tasks.md). Change `partial-publication` (BUG-126; Gate A and Gate B approved 2026-12-08; branch `claude/project-thread-p16zfi`, PR 71, not released; migration `Change181PartialPublication`; open: production repair after the owner checks the dry-run): TSETMC writes a session's lists row by row, so a scheduled run waits 60 minutes after a new date first shows, the session is read again at 08:00, a dated read with no list for a share with stored holders waits, and `POST …/repair-sessions` re-reads given sessions — [Design](181-tsetmc-major-shareholders/changes/partial-publication/design-proposal.md), [Story](181-tsetmc-major-shareholders/changes/partial-publication/user-story.md), [Tasks](181-tsetmc-major-shareholders/changes/partial-publication/tasks.md). Change `idle-follow-ups` (BUG-138; Gate A and Gate B approved 2026-12-09): follow-ups skip shares with no stored list and stop after one that resolved no share — [Story](181-tsetmc-major-shareholders/changes/idle-follow-ups/user-story.md), [Tasks](181-tsetmc-major-shareholders/changes/idle-follow-ups/tasks.md). [Design](181-tsetmc-major-shareholders/design-proposal.md), [Story](181-tsetmc-major-shareholders/user-story.md), [Tasks](181-tsetmc-major-shareholders/tasks.md), [Operations](../docs/tsetmc-webservice-datasource.md#major-shareholders-feature-181)
- `182-major-shareholders-answers` — **Gate A and Gate B approved 2026-12-03; implemented 2026-12-03 on branch `feature/182-major-shareholders-answers`, not released, switch `MajorShareholdersAnswers:Enabled` off; no migration.** Chat answers «سهامداران عمده فولاد», «تغییرات سهامداران درصدی فولاد», «خرید و فروش سهامداران عمده فولاد» for one share from the lists Feature 181 stores: a card with the latest holders of 1% or more and who bought, sold, entered or left the list (latest change and 7, 30 and 90 days), a text answer for Telegram, and four pictures (changes only, whole card, Instagram post 4:5 and story 9:16). Fixed rules route the plain wordings without a model call; the Feature 178 model routes the rest. Open: owner checks AC-15 (Instagram on a phone, free wordings) and AC-16 (capital increases on production data, before the switch). Change `holder-holdings` (Gate A and Gate B approved 2026-12-04, OQ-357–361 as proposed; implemented 2026-12-04 on branch `claude/project-thread-64yz17`; no migration; behind the same switch; open: AC-12 owner check): the reverse question «سازمان توسعه ونوسازی معادن سهامدار چه سهم‌هایی است؟» — a holder named in full or in part is matched against the newest list of every share, without linking names to symbols; a card lists each share with percent, share count and approximate value — [Design](182-major-shareholders-answers/changes/holder-holdings/design-proposal.md), [Story](182-major-shareholders-answers/changes/holder-holdings/user-story.md), [Tasks](182-major-shareholders-answers/changes/holder-holdings/tasks.md). [Design](182-major-shareholders-answers/design-proposal.md), [Story](182-major-shareholders-answers/user-story.md), [Tasks](182-major-shareholders-answers/tasks.md), [Mockup](182-major-shareholders-answers/mockup.html)
- `183-askable-question-catalog` — **Gate A approved 2026-12-03; Gate B approved 2026-12-04; both slices implemented 2026-12-04 and merged to `develop` the same day (`514d35ee`, merge `d121d740`), not released; no switch and no migration.** One catalog of askable questions in the backend (`AskableQuestionCatalogContent`; 19 questions in 6 topics at release, 20 with Feature 184, «سهامداران عمده ‹نماد›» added by the owner on 2026-12-04), read by web `/chat`, phone `/m`, the Telegram bot (`/ask` in the command menu, registered by the gateway) and the help reply. It replaces the starter cards of changes `153/starter-cards-symbol-picker`, `153/starter-cards-cash-flow-and-industry-comparison`, `159/valuation-gauge-starter-card`, `159/new-chat-introduction` and `168/option-starter-card-switch` (its switch now hides the four option questions) with the headline «الان به چه پرسش‌هایی پاسخ می‌دهم؟». OQ-348–353 answered; owner checks AC-21 to AC-23 open ([design](183-askable-question-catalog/design-proposal.md), [story](183-askable-question-catalog/user-story.md), [tasks](183-askable-question-catalog/tasks.md)). Change `funds-experimental-mark` (Gates A and B approved 2026-12-05): the funds topic carries «آزمایشی» and a note on the web and phone catalog ([story](183-askable-question-catalog/changes/funds-experimental-mark/user-story.md)).
- `184-green-valuation-buyers` — **Gate A and Gate B approved 2026-12-05 (OQ-375–378 as proposed); slice 1 (funds) merged to `develop` 2026-12-06 (PR #34), switch `GreenValueBuyers:FundsEnabled` off; slice 2 (major shareholders) implemented 2026-12-06 on branch `claude/project-thread-2utzeh`, switch `GreenValueBuyers:MajorHoldersEnabled` off; not released; no migration.** Chat answers «کدام صندوق‌ها سهام سه‌سبز خریدند؟»: the shares whose P/E and P/S are below their historical mean (provider status 1 or 2) and whose price is below the equilibrium range median today, and the funds with a net buy (purchase cost without bonus lines − sale proceeds > 0) of them in the latest report month, shown by share and by fund with the coverage. Fixed rules route the question (gate-routed only, no model choice). Slice 2 answers «کدام سهامداران عمده سهام سه‌سبز خریدند؟»: holders that entered the list or raised their holding in the window (30 days by default; 7, 90 days or the latest change on request), on the same card. Open: AC-11 owner check on production before the switch — [Design](184-green-valuation-buyers/design-proposal.md), [Story](184-green-valuation-buyers/user-story.md), [Tasks](184-green-valuation-buyers/tasks.md)
- `183-askable-question-catalog` — **Gate A approved 2026-12-03; Gate B approved 2026-12-04; both slices implemented 2026-12-04 and merged to `develop` the same day (`514d35ee`, merge `d121d740`), not released; no switch and no migration.** One catalog of askable questions in the backend (`AskableQuestionCatalogContent`; 19 questions in 6 topics, «سهامداران عمده ‹نماد›» added by the owner on 2026-12-04), read by web `/chat`, phone `/m`, the Telegram bot (`/ask` in the command menu, registered by the gateway) and the help reply. It replaces the starter cards of changes `153/starter-cards-symbol-picker`, `153/starter-cards-cash-flow-and-industry-comparison`, `159/valuation-gauge-starter-card`, `159/new-chat-introduction` and `168/option-starter-card-switch` (its switch now hides the four option questions) with the headline «الان به چه پرسش‌هایی پاسخ می‌دهم؟». OQ-348–353 answered; owner checks AC-21 to AC-23 open ([design](183-askable-question-catalog/design-proposal.md), [story](183-askable-question-catalog/user-story.md), [tasks](183-askable-question-catalog/tasks.md)). Change `funds-experimental-mark` (Gates A and B approved 2026-12-05): the funds topic carries «آزمایشی» and a note on the web and phone catalog ([story](183-askable-question-catalog/changes/funds-experimental-mark/user-story.md)).
- `185-fund-fair-use` — **Gate A approved 2026-12-06 (OQ-379–386 as proposed); Gate B approved 2026-12-06 with limits Free 2, Plus 5, Pro 10 per day, 3 credits past the limit, Max exempt; implemented 2026-12-06, switch `Billing:FundFairUse:Mode` Off; data-only migration `Feature185FundFairUseLimits`.** A daily fair-use number of fund answers per plan at the normal price; past it each fund answer costs its price × a multiplier (proposed ×3). Limits in admin plan features, mode Off/Shadow/Enforced. [Design](185-fund-fair-use/design-proposal.md), [Story](185-fund-fair-use/user-story.md), [Tasks](185-fund-fair-use/tasks.md)
- `186-sapio-product-guide` — **Gate A approved 2026-12-06 (OQ-387–390 as proposed); Gate B approved 2026-12-06; implemented 2026-12-06, switch `ProductGuide:Enabled` off; no migration.** One guide document (hand-written sections + the Feature 183 catalog) behind the public page `/guide` «راهنمای ساپیو» and `GET /api/ai/v1/guide`. While the switch is on, the generic «این پرسش را نمی‌توانم…» reply (and only that text, after any Feature 163 offer) becomes a short answer from the guide by the cheap model, with the guide link; free, 20 per user and Tehran day. Outcome, billing and telemetry stay `Unsupported`. [Design](186-sapio-product-guide/design-proposal.md), [Story](186-sapio-product-guide/user-story.md), [Tasks](186-sapio-product-guide/tasks.md), [Guide text draft](186-sapio-product-guide/guide-content.md)
- `187-fund-categories` — **Gate A approved 2026-12-06 (OQ-391–395 as proposed); Gate B approved 2026-12-06; implemented 2026-12-06, switches `FundCategories:ClassificationEnabled` and `FundCategories:ChatEnabled` off; migration `Feature187FundClassifications` (new table only).** Each traded fund unit and unlisted Sapio fund gets one category (name rules on the exchange and official names, the provider's type, portfolio evidence; admin decisions win), the «دسته‌بندی صندوق‌ها» admin panel with dry run, chat «فهرست صندوق‌های X» with a card, and the public page `/funds-guide`. [Design](187-fund-categories/design-proposal.md), [Story](187-fund-categories/user-story.md), [Tasks](187-fund-categories/tasks.md)
- `188-protective-put-planner` — **Gate A approved 2026-12-07 (part A 2026-12-06; part B revision 5; OQ-401–412); Gate B approved 2026-12-07; implementation in progress (slice 1 = part A, slice 2 = part B).** Part A: the list of underlyings with listed options (calls, puts, nearest expiry), free, in chat, web and Telegram. Part B: the Protective Put Hedge Optimizer: from an underlying and a holding only, per expiry the maximum-protection hedge, the minimum-cost zero-loss hedge (or the minimum achievable loss) and a Sampled Pareto Frontier of cost vs whole-position max loss, using order-book depth and exact branch and bound. [Design](188-protective-put-planner/design-proposal.md), [Story](188-protective-put-planner/user-story.md), [Tasks](188-protective-put-planner/tasks.md)
  - [Hedge cost and wording](188-protective-put-planner/changes/hedge-cost-and-wording/design-proposal.md) — Gate A and Gate B approved 2026-12-14: protection verdict apart from the cost level, fair-price reference at the 90-day volatility, locked-price and upward breakeven, clearer breakeven / «معادل سالانه» / «قابل خرید» wording.
- `189-free-form-question-routing` — **Gate A approved 2026-12-07 (OQ-397 as proposed); Gate B approved 2026-12-07 (OQ-398 backlog, OQ-399 as drafted); OQ-400 screener turns approved 2026-12-07; implemented 2026-12-07 (no switch; AC-10 live run pending).** Paraphrased questions reach gate-routed answers: the Feature 178 rewrite prompt lists every available gate-routed answer with its canonical wording and meaning words, the fixed rules still decide, and the rewrite also runs when a share-needing answer was picked with no share named. [Design](189-free-form-question-routing/design-proposal.md), [Story](189-free-form-question-routing/user-story.md), [Tasks](189-free-form-question-routing/tasks.md)
- `190-green-valuation-ranking` — **Gate A approved 2026-12-07 (OQ-413–417 as proposed); Gate B approved 2026-12-07; implemented 2026-12-07, switch `GreenValuationRanking:Enabled` off; not released; no migration.** Chat answer «سه سهم سه‌سبز اول رو بگو» / «کدام سهم‌ها سه‌سبزند؟»: today's all-green shares (Feature 184 screen) ordered by how far each gauge sits below its middle (average of the three discounts by default; weakest gauge, P/E, P/S or equilibrium on the card), first N from the question, neutral wording, switch `GreenValuationRanking:Enabled` off by default. [Design](190-green-valuation-ranking/design-proposal.md), [Story](190-green-valuation-ranking/user-story.md), [Tasks](190-green-valuation-ranking/tasks.md). Change [paged-paid-list](190-green-valuation-ranking/changes/paged-paid-list/user-story.md) (Gates A+B 2026-12-07): 5 rows per page, 3 credits per page, paid «۵ سهم بعدی» button.
- `191-telegram-statement-images` — **Gate A approved 2026-12-07; Gate B approved 2026-12-07; implemented 2026-12-07; not released.** Telegram sends the quarterly report, balance sheet and cash flow answers as the web «دانلود تصویر» picture: the web's own canvas code (`npm run build:telegram-image`) runs in the API container's headless Chromium; caption title/period/unit; too-large pictures as a PNG file behind `TelegramStatementImages:DocumentDeliveryEnabled` (off until the gateway is redeployed); readable text fallback. [Design](191-telegram-statement-images/design-proposal.md), [Story](191-telegram-statement-images/user-story.md), [Tasks](191-telegram-statement-images/tasks.md). Released in v1.72.0. Change [valuation-gauge-images](191-telegram-statement-images/changes/valuation-gauge-images/user-story.md) — **Gate A and Gate B approved 2026-12-08; implemented 2026-12-08; not released**: gauge answers as the web share picture (React cards in the same Chromium, light theme; second bundle `answer-pictures.js` + CSS); caption title + data date; gauge text fallback. Change [answer-card-images](191-telegram-statement-images/changes/answer-card-images/user-story.md) — **Gate A and Gate B approved 2026-12-08; implemented 2026-12-08; not released**: seven more cards (fund portfolio, fund holders, major shareholders, holder holdings, green buyers, green ranking, fund category list) as the web share picture; answer pictures now captured in real time over DevTools.
- `192-support-channels` — **Gate A approved 2026-12-08; Gate B approved 2026-12-08; implemented 2026-12-08; not released.** Official support channels (in-app messages, Telegram `@SapioAI_Support`, Instagram Direct `@sapioai.ir`): public page `/support` «پشتیبانی و ارتباط با ما», messages page strip/empty state, account menu and phone account row, sign-in card chips, guide support section and closing card, Telegram `/start`/`/help`/`/ask` line. Static links, no switch, no migration. [Design](192-support-channels/design-proposal.md), [Story](192-support-channels/user-story.md), [Tasks](192-support-channels/tasks.md)
- `193-public-guides-crawlable` — **Gate A approved 2026-12-08; Gate B approved 2026-12-08; implemented 2026-12-08; not released.** Public guides readable by Google and AI crawlers: `/guide` content in server HTML, per-page canonical/meta, JSON-LD, `robots.txt`, `sitemap.xml`, `llms.txt`, `llms-full.txt`, `noindex` on app pages. [Design](193-public-guides-crawlable/design-proposal.md), [Story](193-public-guides-crawlable/user-story.md), [Tasks](193-public-guides-crawlable/tasks.md)
- `194-help-assistant` — **Gate A approved 2026-12-08 (D1–D9 as recommended); Gate B approved 2026-12-08 (generated frontend-guides corpus); slice 1 implemented 2026-12-08, switch `HelpAssistant:Enabled` off; migration `AddHelpAssistantInteractions` (ConversationDbContext).** «دستیار راهنمای ساپیو»: a separate helper that answers only "how do I use Sapio" from the guide text, with its own model settings (OpenAI, Gemini or any OpenAI-compatible Chat Completions service), no routing and no tools; free, 30 questions/user/day, global daily budget, breaker, optional fallback model, 90-day log. Slices: 1 backend engine, 2 web floating panel, 3 all-guides corpus, 4 F186 guide answer through the same engine. Change `admin-review` (2026-12-08, Gates A+B approved): /admin section «دستیار راهنما» with tabs overview/questions/gaps/settings, migration `AddHelpAssistantInteractionReviewColumns` ([story](194-help-assistant/changes/admin-review/user-story.md)). [Design](194-help-assistant/design-proposal.md), [Story](194-help-assistant/user-story.md), [Tasks](194-help-assistant/tasks.md)
- `195-ai-model-provider-routes` — **Gate A approved 2026-12-08 (Q1–Q4 as recommended); Gate B approved 2026-12-08; implemented 2026-12-08, route default `OpenAI` (no CHANGELOG line until the owner switches to Arvan).** One switch `AI_MODEL_ROUTE_PROVIDER` sends every gpt-6-luna / gpt-6.2-sol call (chat tool loop, interpretation, grounded analysis, guide answer, report discussion, Codal summary) to ArvanCloud's Responses API (`apikey` header, `GPT-6-Luna` / `GPT-6.2-Sol`) or back; one fallback call to the other provider on route failures; tool-loop continuations pinned to the answering provider; web search stays on OpenAI unless Arvan declares it; help assistant gets an `Arvan` preset. [Design](195-ai-model-provider-routes/design-proposal.md), [Story](195-ai-model-provider-routes/user-story.md), [Tasks](195-ai-model-provider-routes/tasks.md)
  - Change `claude-chat-fallback` — **Gate A and Gate B approved 2026-12-10.** Arvan's Claude models answer only `/chat/completions`, so Arvan gets a Chat Completions gateway adapter (`OpenAIChatCompletions`, full-history replay, fence-tolerant JSON, 0-output-token guard); both OpenAI models fall back to `Claude-Haiku-5.5`; `AI_MODEL_ROUTE_FALLBACK_ENABLED` defaults to `false`; Arvan price rows = Haiku 5.5 list prices; help assistant sends `Arvan` + `Claude-*` to Chat Completions. [Design](195-ai-model-provider-routes/changes/claude-chat-fallback/design-proposal.md), [Story](195-ai-model-provider-routes/changes/claude-chat-fallback/user-story.md), [Tasks](195-ai-model-provider-routes/changes/claude-chat-fallback/tasks.md)
- `196-option-decision-support` — **Gate A approved 2026-12-08 (rev 2, conditions C1–C9); Gate B approved 2026-12-08 (S1 then S2, additions G1–G7). S1 + S2 implemented on branch `feature/196-option-decision-support` only (not `develop` until staging + owner approval); switches `SemanticIntent:Mode=Off`, `OptionAnswers:SelectionEnabled=false`; migrations `AddOptionSelectionSnapshots`, `AddSemanticIntentTurns` (ConversationDbContext).** Generic Semantic Intent Layer with the options pack (free-form option questions → plan of existing capabilities), and «انتخاب قرارداد»: contract selection by risk groups and objective leaders, sizing with a budget, hypothetical allocation from capital, scenarios, acquisition through exercise, card recalculation on a stored snapshot, admin tab «درک پرسش اختیار». [Design](196-option-decision-support/design-proposal.md), [Story](196-option-decision-support/user-story.md), [Tasks](196-option-decision-support/tasks.md), [Staging](196-option-decision-support/staging-checklist.md), layer doc `docs/ai-semantic-intent-layer.md`
- `197-telegram-support-assistant` — **Gate A approved 2026-12-09 (Q1–Q8 as recommended); Gate B approved 2026-12-09; implemented 2026-12-09, switches `HelpAssistant:TelegramSupport:Enabled` (API) and `TelegramSupport:Enabled` (gateway) off; migration `AddTelegramSupportConversations` (ConversationDbContext).** «پشتیبان هوشمند تلگرام»: the Telegram Business bot `@SapioAIBot` answers customers of `@SapioAI_Support` with the same help assistant as the website (one prompt, one corpus, one pipeline; Telegram is an adapter). Per-chat history, pause on a colleague's reply (12 h), needs-human for non-text and NotInGuide, 20 answers/chat/day, no credits; admin tab «پشتیبانی تلگرام» in /admin «دستیار راهنما». [Design](197-telegram-support-assistant/design-proposal.md), [Story](197-telegram-support-assistant/user-story.md), [Tasks](197-telegram-support-assistant/tasks.md)
- `198-openai-relay-via-foreign-host` — **Gate A and Gate B approved 2026-12-09; slice 1 live on prod 2026-12-09 (ops only, no code).** Every OpenAI call from prod (chat models and the help assistant) goes through `ai-relay.sapioai.ir`, a Caddy reverse proxy on the foreign host that only the prod server may use and that drops `X-Forwarded-*`, so OpenAI no longer sees the Iran IP (BUG-136). ArvanCloud fallback comes from Feature 195 once it is released and `ARVAN_AI_API_KEY` is set. [Design](198-openai-relay-via-foreign-host/design-proposal.md), [Story](198-openai-relay-via-foreign-host/user-story.md), [Tasks](198-openai-relay-via-foreign-host/tasks.md)
- `200-telegram-mini-app` — **Gate A approved 2026-12-11 (A+B+link, OQ-496..501 as recommended); Gate B approved 2026-12-11; implemented 2026-12-11 (PR 128), switch `Authentication:TelegramMiniApp:Enabled` off, no migration.** The PWA opens inside Telegram from `@financialcopilot_bot` at `/tg`: linked Telegram accounts sign in automatically (initData checked with Telegram's Ed25519 third-party signature, no bot token on the API, admin roles dropped), others sign in with email + password and link Telegram in one tap; purchase buttons become plain TahlilApp text; guide section «ساپیو داخل تلگرام». [Design](200-telegram-mini-app/design-proposal.md), [Story](200-telegram-mini-app/user-story.md), [Tasks](200-telegram-mini-app/tasks.md), ops `docs/deployment/telegram-mini-app.md`
- `201-ai-egress-tunnel` — **Gate A and Gate B approved 2026-12-11.** Replaces the spec 198 Caddy relay (large HTTPS bodies to the foreign host break in transit): calls to `api.openai.com` / `api.anthropic.com` leave through the `ai-egress` compose service (SSH SOCKS5 tunnel to the foreign host, login limited to those two hosts). `AiEgress:ProxyUrl` empty = direct (rollback); `/health/ai-egress` shows the tunnel, `/health` unchanged. Runbook: `docs/deployment/ai-egress-tunnel.md`. [Design](201-ai-egress-tunnel/design-proposal.md), [Story](201-ai-egress-tunnel/user-story.md), [Tasks](201-ai-egress-tunnel/tasks.md)
- `202-bale-bot-and-mini-app` — **Gate A and Gate B approved 2026-12-11; implemented in 5 PRs (131, 133, 135, 137 and the messengers/guide/docs PR), all Bale switches off; rollout `docs/deployment/bale.md`.** The Telegram bot and Mini App on Bale (`@SapioBot`): one `Platform` column on the `telegram_*` auth tables and gift grants (Telegram and Bale ids are separate number spaces), the same gateway binary as compose service `bale-gateway` on the Iran server (`tapi.bale.ai`), Bale Markdown converter, per-account gift/allowance, per-messenger alert toggles, `/bale` Mini App (HMAC initData with the bot token), page «اتصال به پیام‌رسان‌ها». [Design](202-bale-bot-and-mini-app/design-proposal.md), [Story](202-bale-bot-and-mini-app/user-story.md), [Tasks](202-bale-bot-and-mini-app/tasks.md)
- `203-help-and-support-hub` — **Gate A and Gate B approved 2026-12-11.** One «راهنما و پشتیبانی» entry in the phone account page (`/m/account/help`) and the desktop account menu (sub-menu): product guide, examples page (renamed «نمونه پرسش‌ها و پاسخ‌ها»), options/hedge/funds guides, option practice, support, help assistant; one list owner `lib/help-hub/entries.ts`. Folds in BUG-146 (back-button loop). Messenger row rename waits for 202's `/messengers`. [Design](203-help-and-support-hub/design-proposal.md), [Story](203-help-and-support-hub/user-story.md), [Tasks](203-help-and-support-hub/tasks.md)
- `204-sapio-data-mcp` — **Gate A approved 2026-12-11 (OQ-508..519 as proposed); Gate B approved 2026-12-11 for phase 1.** Sapio Data Tools over Sapio's own DB with two faces: internal (scanner/chat, phases 3–4) and a private token-authenticated MCP server (Streamable HTTP, separate host `FinancialCopilot.McpServer`, switch `DataTools__Mcp__Enabled` off) for a Noavaran Amin pilot. Phase 1: Market Filter Expression (`avg(volume,20)`, `close_pct[1]`), `screen_market`, daily bars, market day, symbol search; phase 2 Codal/Noavaran tools. [Design](204-sapio-data-mcp/design-proposal.md), [Phase 1 story](204-sapio-data-mcp/phase-1-market-tools/user-story.md), [Phase 1 tasks](204-sapio-data-mcp/phase-1-market-tools/tasks.md)
- `205-ime-monthly-sales-preview` — **Gate A and Gate B approved 2026-12-14 (OQ-522..528); Slice A (ingestion, producer mapping, admin page `/admin/data/ime`, switches off) implemented; Slices B/C pending (OQ-529, OQ-530).** IME (بورس کالا) physical trades (`GetAmareMoamelatList`) as an early preview of monthly sales: Slice A implements Feature 140 ingestion + producer mapping (15:00/08:00 reads, backfill from 1400), Slice B monthly IME aggregate + estimate range from each company's historical IME share, Slice C chat answer, row in the monthly sales answer, MCP tool. [Design](205-ime-monthly-sales-preview/design-proposal.md), [Story](205-ime-monthly-sales-preview/user-story.md), [Tasks](205-ime-monthly-sales-preview/tasks.md)
- `206-fund-symbol-mapping-admin` — **Gate A and Gate B approved 2026-12-14 (OQ-531..534); implemented (admin page `/admin/data/fund-mapping`, no migration, no switch).** «نگاشت صندوق‌ها»: tab «صندوق‌ها» lists funds by mapping state (mapped / name differs / unlisted), change or remove a fund's symbol; tab «اقلام پرتفوی صندوق‌ها» lists every security name of stored reports with its symbol and source (automatic, manual, backfill, no listed symbol, removed), change it, take it off (a sticky "unmapped" decision the import, reprocess and backfill honour) or give it back to the rules, with a preview of the rows that change. [Design](206-fund-symbol-mapping-admin/design-proposal.md), [Story](206-fund-symbol-mapping-admin/user-story.md), [Tasks](206-fund-symbol-mapping-admin/tasks.md)
- `207-tse-trading-hours-1405` — **Gate A and Gate B approved 2026-12-14 (OQ-537/538); implemented, no migration.** The Tehran trading hours by date in one Domain owner `TehranMarketHours`: continuous trading until 12:30 up to 1405/10/07 and until 13:00 from 1405/10/08 (closing-price trading 13:15–13:30). TSETMC polling, the read after the close, market watch, CyclicalWaves slots, market pulse, conditional trackers, microstructure, Data Tools as-of, shareholders, F199 book replay and the option practice follow it. [Design](207-tse-trading-hours-1405/design-proposal.md), [Story](207-tse-trading-hours-1405/user-story.md), [Tasks](207-tse-trading-hours-1405/tasks.md)
- `208-ime-product-price-trend` — **Gate A approved 2026-12-15 (OQ-543..547); Gate B pending.** A product's IME sale price per company (e.g. گندله کگهر): daily/monthly volume-weighted price per ton, base price, competition, demand ÷ supply, Codal rate overlay; Slice A admin tab + MCP tool, Slice B chat answer (switch off). [Design](208-ime-product-price-trend/design-proposal.md), [Story](208-ime-product-price-trend/user-story.md), [Tasks](208-ime-product-price-trend/tasks.md)
- `209-fund-total-assets` — **Gate A and Gate B approved 2026-12-15 (OQ-548, OQ-549 as proposed); implemented, category sum behind `FundCategories:ChatEnabled`.** Total assets of one fund («جمع دارایی صندوق اهرم») and the sum of a fund category («جمع دارایی صندوق‌های اهرمی») from Codal monthly reports: assets view of the F187 list answer (sum, coverage, month, share per fund) and a short one-fund answer. [Design](209-fund-total-assets/design-proposal.md), [Story](209-fund-total-assets/user-story.md), [Tasks](209-fund-total-assets/tasks.md)
- `212-symbol-comparison-card` — **Gate A and Gate B approved 2026-12-16 (OQ-572–575 as recommended); implemented, switch `SymbolSnapshot:ComparisonEnabled` (on).** A message of only 2–3 symbol names («بجهرم و بپیوند») gets a side-by-side card without a model call: price, daily technical gauge, P/E vs own average, monthly sales, quarterly net profit and EPS; 3 credits per column with data; 4–6 names get a free reply with chips. [Design](212-symbol-comparison-card/design-proposal.md), [Story](212-symbol-comparison-card/user-story.md), [Tasks](212-symbol-comparison-card/tasks.md) Change [`comparison-wording`](212-symbol-comparison-card/changes/comparison-wording/user-story.md) (2026-12-16): «مقایسه X و Y» wording, clickable symbol names, BUG-165. Change [`156 market-value`](156-symbol-snapshot-default-card/changes/market-value/user-story.md) (2026-12-16): market value (last price × TSETMC share count, billion toman) on the symbol and comparison cards.
- `213-home-page-ux` — **Gate A and Gate B approved 2026-12-16 (OQ-576–579 as recommended); in progress, slice A first.** Home page UI/UX pass after the owner's senior UI/UX review: composer, watchlist, credit card and market colors (A), session badge, index change and sparkline, value traded, movers by value (C), short conversation titles, kinds, hidden greeting-only threads, grouping and search (D), new headline and «تازه» for 14 days on at most 2 topics (B). [Design](213-home-page-ux/design-proposal.md), [Story](213-home-page-ux/user-story.md), [Tasks](213-home-page-ux/tasks.md)
- `211-fund-types-assets-comparison` — **Gate A and Gate B approved 2026-12-16 (OQ-562–566 as proposed); implemented, behind `FundCategories:ChatEnabled`.** «انواع صندوق‌ها» (type titles by group, free) and «مقایسه جمع دارایی انواع صندوق‌ها» (each type's Feature 209 sum as horizontal bars, share and coverage; subset of named types; 1 credit). [Design](211-fund-types-assets-comparison/design-proposal.md), [Story](211-fund-types-assets-comparison/user-story.md), [Tasks](211-fund-types-assets-comparison/tasks.md)
- `210-screener-answer-table` — **Gate A and Gate B approved 2026-12-16 (all three tables, no sideways scroll; OQ-558–560 as proposed).** One shell for the sales-growth, P/E-P/S and expression screen answers (and the technical screen card header/paging): compact rows, billion toman, coloured growth, Jalali months, no horizontal scroll at any width, 10 rows per page with «۱۰ نماد بعدی · ۲ اعتبار» read from a saved screen snapshot. [Design](210-screener-answer-table/design-proposal.md), [Story](210-screener-answer-table/user-story.md), [Tasks](210-screener-answer-table/tasks.md)
- `167-option-chain-data-and-exercise-ranking` — **Gate A and Gate B approved 2026-11-28; implemented 2026-11-28 on `develop`, not released, both polling switches off.** Listed option contracts (calls and puts) from TSETMC: instrument identity (flow 3, stub symbol backfill), contract terms and open interest (`Option`), latest five order-book levels (`BestLimitsAllIns`), option chain and call exercise ranking API. Open: AC-13 live check and rollout, OQ-170 confirmation (OQ-168 and OQ-169 settled by Feature 168). See the [design](167-option-chain-data-and-exercise-ranking/design-proposal.md), [story](167-option-chain-data-and-exercise-ranking/user-story.md), and [tasks](167-option-chain-data-and-exercise-ranking/tasks.md).
  - [Final read of the session](167-option-chain-data-and-exercise-ranking/changes/final-session-read/design-proposal.md) — BUG-079; Gate A and Gate B approved 2026-12-01, implemented the same day, not released: trades, indices and the option book are read once more from 12:35, with a guard against an emptied book; open: AC-07 ([tasks](167-option-chain-data-and-exercise-ranking/changes/final-session-read/tasks.md)).
- `064-trading-instrument-unification` — `TradingInstruments` promoted to a single provider-neutral dimension owned exclusively by the TSETMC feed. `StockMarketDbSyncService.PersistInstrumentsAsync` converted to no-op; `TsetmcDirectFeedSyncService` auto-creates stub rows for unseen InsCodes so no trade records are silently dropped; `ProviderName` filter removed from instrument map lookups.

---

## Frontend Integration Specs

These specs replace the Lovable/TanStack prototype's Supabase chat persistence and canned financial responses with the implemented .NET backend boundaries:

1. `031-frontend-authenticated-api-bridge` — replace Supabase authentication with backend-owned ASP.NET Core Identity, JWT access tokens, refresh-token rotation, permission policies, Billing-owned plan capabilities, and AI-credit enforcement.
2. `032-frontend-chat-conversation-cutover` — route chat, history, structured explainability, and usage results through the single AI facade; remove `generateMockReply` and local credit decrement.
3. `033-frontend-usage-watchlist-market-summary` — replace sidebar credits, watchlist mocks, and context-panel mocks with normalized backend projections from `LatestMarketQuotes` and `GET /api/v1/usage/me`.
4. `034-frontend-assisted-query-metadata` — populate optional assisted filter controls from governed metadata; prompt still goes only through the AI facade.
5. `036-frontend-local-api-connectivity` — align browser/server API base URL configuration, local credentialed CORS origins, and auth smoke verification.
6. `037-frontend-admin-panel` — permission-aware React administration panel over the Admin Management API.
7. `048-frontend-ai-orchestration-v2-awareness` — frontend awareness of MAF V2 orchestration metadata: diagnostics display, V1/V2 rollout toggle, evaluation mode, and orchestration version badge; preserves existing chat experience.
8. `055-frontend-data-management-console` — Data Management Console for operating archive imports, Noavaran current API syncs, StockMarketDB/TSETMC bridge and direct feed, provider health, run history, and reconciliation from a protected admin UI.
9. `058-live-data-sync-monitor` — live monitoring page: backend `PollingDataSyncActivityMonitor` aggregates all provider run-state rows into a snapshot endpoint and an SSE stream; frontend subscribes and shows live run cards, record counts, error counts, and duration without page refresh.

---

## Administration Specs

These specs expose controlled backend administration surfaces over existing Identity, tenancy, and Billing boundaries:

1. `035-admin-identity-and-entitlement-management` — manage users, roles, permission mappings, tenant memberships, plans, plan capabilities, subscriptions, credit adjustments, immutable usage-ledger reads, and security/Billing audit visibility with granular permission policies.
2. `037-frontend-admin-panel` — expose the implemented admin contracts through a protected, permission-aware React administration experience without moving domain rules into the UI.

---

## Comprehensive Analysis Specs

These specs add a separate bounded context for CyclicalWaves تحلیل جامع (Comprehensive Analysis) content — independent of the financial data ingestion pipeline:

- `065-cyclicalvawes-comprehensive-analysis-sync` — Bearer-token auth client with 10-day token cache and auto-refresh on 401; full sync (all pages × all 7 allowed tag categories); daily Hangfire incremental sync (`filter[from_date]=yesterday`); `ComprehensiveAnalyses`, `ComprehensiveAnalysisTags`, `ComprehensiveAnalysisCategories`, `ComprehensiveAnalysisSyncLog` persistence; `PlainTextSummary` column populated at write time (HTML stripped); health check.
- `066-comprehensive-analysis-ai-query` — close the gap between stored content and AI-answerable questions: `ComprehensiveAnalysis` intent type; `IComprehensiveAnalysisQueryParser` (LLM structured output → symbol names, topic tags, date); `IComprehensiveAnalysisQueryRepository` (EF Core tag-based retrieval, 2 000-char summary cap); `QueryComprehensiveAnalysisUseCase`; `ComprehensiveAnalysisToolAdapter` registered in MAF V2 tool registry; V1 orchestration branch for rollback; `ComprehensiveAnalysisResult` with `DataCitation` per item; confidence score; missing-answer feedback; message persistence for conversation reload.

---

## Coherence Rules

- The React UI submits user Messages only through `POST /api/ai/v1/query`; scanner parser/execution, symbol lookup, and comprehensive analysis operations are internal Application capabilities — never public endpoints.
- `003` defines financial concepts and calculation policy primitives; `006` implements and persists derived metric calculations.
- `004` implements provider clients and provider-health capability; `012` exposes protected admin operations that invoke that capability.
- `005` implements ingestion consumers and synchronization state; `012` exposes admin commands that enqueue/inspect those jobs.
- `013` owns billing domain rules and full billing evolution; `010` is the Phase 1 AI-query metering slice implemented against `013` contracts.
- `009` owns explainable answer presentation and backend Confidence Score; `010`/`013` own usage and charging metadata displayed beside the same answer.
- `011` may improve latency with cache hits, but it must still execute Billing accounting policy and return freshness/usage metadata.
- `004` concerns financial/market data providers; `014` concerns LLM/embedding model providers and keeps vendor SDKs outside business use cases.
- `007` invokes model capabilities through `014` interfaces; model providers never own scanner validation, confidence calculation, or Billing decisions.
- `015` extends `003` metric vocabulary and governs the semantic definition/version contracts used by deterministic calculations in `006`; metric growth must not create hardcoded parser or formula-routing logic.
- `007` resolves user metric language through `015` semantic definitions; `009` cites resolved metric/policy versions in explanations.
- `016` consumes normalized data and versioned metric results for future features; it does not make advanced ranking or ML a Phase 1 prerequisite.
- `017` evaluates parser/orchestration/explanation behavior internally and never becomes a public API dependency.
- `018` observes execution across `014`, orchestration, tools, and Billing; observability is not the accounting source of truth.
- `019` separates optional consent-aware memory from required Conversation and Message persistence.
- `028` feedback collection is fire-and-forget and must never alter the query response or throw exceptions into the scanner/lookup execution path.
- `029` fixes the `StatementType` column and normalizer bugs; all three normalizers (CyclicalWaves, CodalDb/NoavaranArchiveSql, configured HTTP provider) must use the corrected `StatementType` field consistently.
- `031` establishes backend-owned web identity and permission authorization before frontend calls protected .NET endpoints. Billing remains the source of truth for subscription-plan capabilities, quotas, and AI-credit reservation.
- `032` removes mock chat behavior and keeps every user prompt on `POST /api/ai/v1/query`.
- `033` exposes read models for UI widgets; it must return unavailable values honestly instead of fabricating unsupported market analytics.
- `034` may add discovery controls, but it never exposes scanner execution as a frontend API.
- `036` keeps local browser and server API routing aligned without changing Identity domain behavior or weakening credentialed CORS origin restrictions.
- `035` exposes controlled admin APIs over `031` Identity and `013` Billing boundaries. It does not duplicate entitlement logic, mutate wallet projections directly, or authorize by hardcoded role or plan names.
- `037` consumes `035` through the existing `031` frontend auth bridge. Frontend permission checks control navigation and actions for usability only; backend policies remain authoritative.
- `038`–`044`, `050`, `053`, `057`, `059` add `NoavaranCurrentApi` as the recurring financial-data source. Remote payload DTOs remain Infrastructure concerns; normalized PostgreSQL rows, governed metric semantics, deterministic recalculation, and scanner reads remain provider-neutral. All per-company current-API requests target only `NoavaranEligibleCompanies` (`PrecedencyRight = 0`, بورس/فرابورس/پایه); the company-catalog sync stays unscoped.
- `134` extends the existing Noavaran monthly-activity path: `NoavaranEligibleCompanies` remains the bounded scope, ProductSales-first/ServiceSales-on-successful-empty is evaluated per company-month, and service-sales chart data must flow through the existing normalized persistence and trend snapshot pipeline. Do not add permanent company-type inference or query-time provider calls.
- `044` schedules automatic NADPCO incremental synchronization only by invoking the bounded orchestration from `043`; it must not introduce a second ingestion, normalization, recalculation, or scanner-cache invalidation path.
- `045` adds a `SymbolLookup` intent branch to the existing AI facade; it must not add a new public endpoint, duplicate billing accounting logic, or introduce a separate conversation persistence path. The scanner screener path (`007`/`008`) remains unaffected.
- `046` adds aliases only; it must never create metric definitions, formulas, calculators, SQL, or billing behavior from user prompts or LLM output.
- `047`/`056` introduce MAF V2 orchestration as a backward-compatible layer; existing Application services (`IScannerQueryParser`, `IScannerExecutionService`, `ISymbolLookupParser`, `ISymbolMetricLookupService`, `IExplainableAnswerBuilder`, `IConfidenceScoreCalculator`, `IBillingFacadeHook`) remain the source of truth; the MAF framework is isolated to Infrastructure/composition and must not be referenced from Domain, Billing, or scanner deterministic services.
- `049` adds DeepSeek behind the existing `014` provider-neutral contracts; it must not change business logic, billing behavior, or scanner/lookup deterministic execution.
- `051` is the source-model authority: `NoavaranArchiveSql` is frozen archive; `NoavaranCurrentApi` is the only recurring fundamentals target. No spec may introduce a recurring hosted worker that ingests from `NoavaranArchiveSql`; the architecture test `NoavaranArchiveSource_IsNotDrivenByARecurringHostedWorker` enforces this.
- `054`/`064` migrate market data ownership: `TradingInstruments` is owned exclusively by the TSETMC feed; `StockMarketDb` no longer writes to `TradingInstruments`; `LatestMarketQuotes` source is config-driven via `IMarketQuoteSourcePriority`.
- `065`/`066` form a pair: `065` owns the sync pipeline and persistence schema; `066` owns the AI query boundary. `066` must not duplicate the upsert or sync logic; `065` must populate `PlainTextSummary` and expose `SyncedAt` in the read model (see `065-amendment.md` in `066`). The `ComprehensiveAnalysisToolAdapter` is an Infrastructure concern; `QueryComprehensiveAnalysisUseCase` and `IComprehensiveAnalysisQueryRepository` are Application concerns. LLM must never receive raw HTML.

---

## Recommended Delivery Dependencies

```text
001 Project Foundation
  -> 002 Authentication and Tenant Context
  -> 013 Billing and Credits Domain Foundation
  -> 003 Financial Domain Model
     -> 015 Financial Semantic Layer
     -> 004 Third-Party Data Provider Abstraction
        -> 005 Data Ingestion and Normalization
           -> 006 Derived Metrics Engine
  -> 014 AI Model Provider Abstraction
     -> 018 AI Observability and Telemetry
     -> 007 AI Query Orchestration and Scanner Parsing
        -> 008 Scanner Execution Engine
           -> 009 Explainable Results
              -> 010 Phase 1 Usage Metering Integration
                 -> 011 Cache and Performance
                    -> 012 Admin Data Operations
        -> 045 Symbol Metric Point Lookup
        -> 047 Microsoft Agent Framework V2
           -> 056 Native MAF Workflows
        -> 049 LLM Provider Switching (DeepSeek)
  -> 028 Missing-Answer Feedback Pipeline
  -> 046 Dynamic Metric Alias Learning
```

Financial data provider chain (coexisting sources, after MVP):

```text
003 + 004 + 005
  -> 021-027  Noavaran Archive (CodalDB) — one-time import
  -> 051      Noavaran Source Strategy (rename + provenance)
     -> 052   Noavaran Archive One-Time Import lifecycle
     -> 038-044 + 050 + 053 + 057 + 059  NADPCO Current API
  -> 020      CyclicalWaves (financial data only, no catalog writes)
  -> 029      Financial Statement Schema Fix
  -> 030      StockMarketDB Trading Statistics
     -> 054   TSETMC Direct Feed Migration
     -> 064   Trading Instrument Unification
```

Frontend and administration (after `031`):

```text
031 Backend Identity
  -> 032 Chat Cutover
  -> 033 Usage / Watchlist / Market Summary
  -> 034 Assisted Query Metadata
  -> 036 Local API Connectivity
  -> 035 Admin Management APIs
     -> 037 Admin Panel
  -> 048 AI Orchestration V2 Awareness
  -> 055 Data Management Console
     -> 058 Live Data Sync Monitor
```

Comprehensive Analysis content:

```text
001 + 002 + 012
  -> 065 Comprehensive Analysis Sync
     -> 066 Comprehensive Analysis AI Query (depends also on 047/056, 009, 028)
```

Future platform capabilities:

```text
003 + 015 + 006
  -> 016 Derived Feature Foundation

014 + 007/009
  -> 017 AI Evaluation and Regression
  -> 018 AI Observability and Telemetry

Conversation persistence
  -> 019 Consent-Aware Memory Strategy
```

Payment gateway automation, invoice delivery automation, deep research, portfolio tools, Elasticsearch/OpenSearch, and vector retrieval remain later increments unless separately promoted into delivery scope.

# Monthly Production and Sales Trend Specs

This package adds two specs for turning Noavaran Amin monthly production/sales history into an AI-readable trend layer and a chart-ready AI response.

## Specs

| Spec | Purpose |
|---|---|
| `076-nadpco-monthly-activity-trend-snapshot` | Persist deterministic company-month production/sales trend snapshots from Noavaran monthly activity data. |
| `077-ai-monthly-production-sales-trend-query` | Route Persian trend/chart questions to a dedicated AI provider and return chart-ready annual comparison data. |

[BUG-048 implementation plan](162-context-aware-financial-report-follow-up/changes/monthly-sales-report-routing-and-suggestions/tasks.md) covers deterministic report routing, product sales-rate suggestions, and analysis defaults for the monthly sales conversation.
| `078-frontend-monthly-activity-trend-chart` | Render `monthlyActivityTrendResult` in the chat UI as a chart using the existing AI facade payload. |

Changes to 077:

- [Monthly production and sales quantity chart](077-ai-monthly-production-sales-trend-query/changes/production-sales-quantity-chart/design-proposal.md) ([story](077-ai-monthly-production-sales-trend-query/changes/production-sales-quantity-chart/user-story.md), [tasks](077-ai-monthly-production-sales-trend-query/changes/production-sales-quantity-chart/tasks.md)) — Gate A and Gate B approved 2026-11-30 (OQ-236 a); released in v1.44.0 (2026-11-30), switch on in production; AC-16 confirmed by the owner; AC-13 (real device) open.
- [Previous-year bars of the sales chart](077-ai-monthly-production-sales-trend-query/changes/fix-previous-year-bars/design-proposal.md) ([tasks](077-ai-monthly-production-sales-trend-query/changes/fix-previous-year-bars/tasks.md)) — BUG-060, Gate A and Gate B approved 2026-11-30.

## Implementation Order

1. Implement spec 076 first.
2. Backfill snapshots from 1403 onward.
3. Implement spec 077 after the snapshot table is available.
4. Add frontend rendering later using the `monthlyActivityTrendChart` structured content block.
5. Implement spec 078 to render the returned trend payload in the frontend chat experience.

## Core Rule

The AI must not calculate historical production/sales trends from raw Noavaran line items at query time. It should read one derived trend table, plus company resolution if needed.

Exception (OQ-236, owner, 2026-11-30): the monthly production and sales quantity answer (077 change `production-sales-quantity-chart`) reads the stored product-report line items of one company, at most 25 months, and computes them in the deterministic `ProductionSalesQuantityPolicy`. The LLM does no arithmetic there either.


# Telegram Proactive Market Assistant — Spec Pack

This package defines the Telegram delivery channel and the proactive monitoring capabilities proposed after Features 084–086. It intentionally reuses the existing TahlilApp-AI Identity, Billing, AI orchestration, financial semantic layer, company identity, market data, Codal data, and persisted insight-event boundaries.

## Proposed Features

| Order | Spec | Purpose | Main dependencies |
|---:|---|---|---|
| 87 | [087-telegram-account-linking-and-channel-identity](./087-telegram-account-linking-and-channel-identity/user-story.md) | Link a Telegram user to a canonical TahlilApp actor without creating a second identity or billing model. | See story |
| 88 | [088-telegram-channel-membership-and-free-entitlement](./088-telegram-channel-membership-and-free-entitlement/user-story.md) | Require membership in the configured Telegram channel for free bot access and grant five daily free AI credits. Change `channel-gift-and-credits-reply` (Gate A and Gate B approved 2026-12-06): the daily allowance is replaced by a 10-credit welcome gift once per Telegram account and 5 credits per Persian month while a member; `/credits` shows plan, expiry and remaining credit in plain Persian. | See story |
| 89 | [089-telegram-ai-assistant-adapter](./089-telegram-ai-assistant-adapter/user-story.md) | Expose the existing FinancialCopilot AI query experience through Telegram while preserving orchestration, explainability, citations, and credit accounting. | See story |
| 90 | [090-smart-codal-announcement-alerts](./090-smart-codal-announcement-alerts/user-story.md) | Notify users immediately when a relevant Codal announcement is published and optionally provide an evidence-bound AI summary. | See story |
| 91 | [091-conditional-symbol-tracker](./091-conditional-symbol-tracker/user-story.md) | Let users define price, volume, money-flow, fundamental, and Codal conditions and receive a notification when the condition becomes true. | See story |
| 92 | [092-market-microstructure-event-detectors](./092-market-microstructure-event-detectors/user-story.md) | Extend proactive insight detection with large trades, queue events, buyer-power anomalies, money flow, and volume anomalies. | See story |
| 93 | [093-personal-market-radar](./093-personal-market-radar/user-story.md) | Continuously monitor followed symbols and deliver only material market events ranked by importance. | See story |
| 94 | [094-professional-scanners-and-ready-filters](./094-professional-scanners-and-ready-filters/user-story.md) | Provide governed ready-made filters and professional-market menus with explainable, reproducible results. | See story |
| 95 | [095-market-pulse-and-key-statistics](./095-market-pulse-and-key-statistics/user-story.md) | Publish a canonical real-time market pulse containing turnover, money flow, queue values, breadth, and leading industries. | See story |
| 96 | [096-ai-market-report-and-personal-digest](./096-ai-market-report-and-personal-digest/user-story.md) | Generate evidence-bound market narratives and a personalized end-of-day digest for each user’s followed symbols. | See story |
| 97 | [097-notification-orchestration-and-noise-control](./097-notification-orchestration-and-noise-control/user-story.md) | Deliver timely Telegram notifications without duplicates, spam, or repeated low-value alerts. | See story |
| 98 | [098-telegram-subscriptions-credit-purchases-and-entitlements](./098-telegram-subscriptions-credit-purchases-and-entitlements/user-story.md) | Allow Telegram users to buy plans or credits while keeping Billing as the single source of truth. | See story |
| 99 | [099-telegram-alert-history-and-explainability](./099-telegram-alert-history-and-explainability/user-story.md) | Let users review previous alerts, understand why each alert fired, and inspect its evidence and subsequent market reaction. | See story |

## Recommended Implementation Sequence

1. **Channel foundation:** 087 → 088 → 089.
2. **Notification foundation:** 097 should be implemented before any production alert delivery.
3. **Canonical event generation:** 092.
4. **User capabilities:** 090, 091, 093, and 094.
5. **Market reporting:** 095 → 096.
6. **Commercialization and trust:** 098 and 099.

## Scope Boundary

This pack does not introduce portfolio holdings, brokerage integration, order execution, or guaranteed trading signals. Followed symbols remain a lightweight interest list. Portfolio quantity, cost basis, P/L, allocation, and risk require a separate future bounded-context specification.

# Conversational Query Semantic and Guidance Layer — Spec Pack

This package turns the findings in
[`docs/ai-query-semantic-dialogue-layer-review.md`](../docs/ai-query-semantic-dialogue-layer-review.md)
into an incremental implementation plan. It adds an application-governed conversational semantic
boundary around the existing financial metric semantic layer and specialized query use cases. It
does not replace deterministic financial calculations, source faithfulness, Billing, or the single
public `POST /api/ai/v1/query` facade.

## Proposed Features

| Order | Spec | Purpose |
|---:|---|---|
| 117 | [AI Dialogue Outcome Safety and Localization](./117-ai-dialogue-outcome-safety-and-localization/user-story.md) | Make clarification, ambiguity, no-data, unsupported, and failure states explicit and deterministically localized; guard raw unknown prose. |
| 118 | [Conversational Capability Registry and Query Frame](./118-conversational-capability-registry-and-query-frame/user-story.md) | Define the authoritative enabled-capability catalog and schema-constrained interpretation frame. |
| 119 | [Canonical Query Entity and Slot Resolution](./119-canonical-query-entity-and-slot-resolution/user-story.md) | Resolve company/symbol and other slots through typed canonical outcomes instead of local token heuristics. |
| 120 | [Conversational Task State and Clarification Orchestration](./120-conversational-task-state-and-clarification-orchestration/user-story.md) | Add safe multi-turn slot reuse, pending clarification, expiry, task-switch, and concurrency behavior. |
| 121 | [Capability Guidance and Suggested Actions](./121-capability-guidance-and-suggested-actions/user-story.md) | Generate contextual help, choices, and next actions only from enabled executable capabilities. Change [`capability-questions`](./121-capability-guidance-and-suggested-actions/changes/capability-questions/tasks.md) (Gates A+B 2026-12-16): «چی بپرسم؟» and paraphrases answer with the whole question catalog and an «همهٔ پرسش‌ها» action. |
| 122 | [Semantic Route Migration and Legacy Retirement](./122-semantic-route-migration-and-legacy-retirement/user-story.md) | Move existing routes behind the semantic boundary, starting with monthly trend and direct metric lookup, then retire duplicated phrase/token logic. |
| 123 | [Semantic Dialogue Evaluation and Learning Governance](./123-semantic-dialogue-evaluation-and-learning-governance/user-story.md) | Measure routing/dialogue quality and govern reviewed phrase promotion, canary, and rollback. |

## Required Implementation Sequence

```text
117
  -> 118
     -> 119
        -> 120
           -> 121
           -> 122
              -> 123 production completion gate
```

- Feature 117 may ship independently as the immediate safety slice.
- Features 118 and 119 establish interpretation and canonical resolution before any route becomes
  semantic-primary.
- Feature 120 is required before multi-turn follow-ups are enabled.
- Feature 121 may be developed alongside late Feature 120 work but cannot publish unregistered
  actions.
- Feature 122 migrates monthly activity trend and direct metric lookup first, then the remaining
  capabilities under per-capability rollout flags.
- Feature 123 evaluation foundations should begin early; its rollout and learning gates are required
  before the package is marked production-complete.

## Coherence Rules

- Feature `015` remains the source of truth for metric definitions, aliases, formulas, units, and
  policies; Feature `118` governs user objectives/capabilities and composes with it.
- Feature `019` general/consent-aware memory remains separate from Feature `120` short-lived typed
  task state.
- Feature `028` feedback remains fire-and-forget; Feature `123` extends coverage and reason taxonomy
  without making feedback part of the critical answer path.
- The LLM may propose a schema-constrained interpretation but cannot create executable metrics,
  formulas, SQL, entities, routes, or capabilities.
- V1 is frozen for new work: see [`specs/POLICY-V1-FREEZE.md`](./POLICY-V1-FREEZE.md). New capability,
  slot, entity, outcome, and Billing semantics ship on native MAF V2 only; the V1↔V2 config toggle is
  kept only for emergency rollback of already-migrated features, not as an ongoing parity contract.
- Web and Telegram may render differently but must preserve the same semantic outcome and actions.
- No spec in this pack introduces a public parser/tool endpoint or synchronous external provider
  call from the AI response path.
