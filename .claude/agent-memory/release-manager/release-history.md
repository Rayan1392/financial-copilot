# release-manager history

Detailed release records moved out of `MEMORY.md` on 2026-11-23 to keep it under its read limit. `CHANGELOG.md`
remains the source of truth for what each version contains.

## Release 2.10.0

- Released on 2026-12-19 (MINOR by the owner's rule). Carries everything in 2.9.0, plus BUG-174 (PR #264) and the C4.1 native
  divergence focus (Feature 215). The prod merge commit is 6309763d; its tree equals develop f2f71a7a.
- BUG-174: deploy builds keep a BuildKit NuGet/npm cache, five NuGet versions are pinned, builds run in their own process group
  with a 45-min limit, and a lock held only by leftovers of an earlier deploy is recovered. Ops/Dockerfile only; it has no
  CHANGELOG line.
- Deploy run 50458485225:
  - Attempt 1 stopped at the 45-min limit while restoring from api.nuget.org. The site stayed on v2.8.0 and nothing was left
    running.
  - Attempt 2 restored from the kept cache in under a minute and deployed at 08:26 UTC (image 6309763). All health checks
    passed.
- Migration `Feature215ChartLayouts` (from 2.9.0) ran. The NuGet cache on the server is about 2 GB.

## Release 2.9.0

- Tagged on 2026-12-19 on prod 722361a4 (Feature 217 phase 0 released dark with the switch off, PR #263; Peyrouz's chart
  C2.3/C4.1 work; migration `Feature215ChartLayouts`). **It was never deployed.**
  - The deploy stalled in `dotnet restore`.
  - A cancelled attempt left an orphaned buildx holding the deploy lock.
  - The re-dispatched run 50452114401 was cancelled with the owner's OK, and its leftover chain was stopped.
- Everything in 2.9.0 reached production with 2.10.0.

## Release 1.88.0

- Released on 2026-12-10 (MINOR by the owner's rule; Fixed only). BUG-142 / Feature 196 change «prod-fallback-underlying»
  (PR #115): option selection on the fixed-rule fallback (listed underlying anywhere, «دارم» = capital, «%» kept,
  missing symbol asked free), SemanticIntent:TimeoutMilliseconds 6000 → 8000 in appsettings.json (a prod .env override
  wins if set). Also carries PR #114 (Feature 198 OpenAI relay docs only). No migration, gateway or hedge-solver change.

## Release 1.83.0

- Released on 2026-12-08 (MINOR by the owner's rule; Fixed only). BUG-131 / Feature 188 change «hedge-targets»
  (PR #89): compound numbers, holding + maximum-loss target routes without a hedge word, symbol asked and the rest kept,
  loss baseline = entry when given, «هدف شما» block (met / above budget / unreachable), plans «در بودجهٔ شما» /
  «رسیدن به هدف», shown expiry meeting the target. Payload v2 optional fields; no migration, gateway or hedge-solver
  change. Redone on 2026-12-08 before the tag to fold in PR #90 (icon-only desktop main header with hover/focus
  hints, Changed line; frontend only). Tag pushed by the owner.

## Release 1.82.0

- Released on 2026-12-08 (MINOR by the owner's rule; Fixed only). BUG-130 / Feature 188 change «hedge-answer-clarity»
  (PR #82): expiry reason + shorter expiry beside it (never ranked), selected plan drives verdict/reasons/table/chart,
  «افزایش زیان» label, cash today vs max loss at expiry with a traceable breakdown, «واحد صندوق» for fund underlyings,
  toman in table/tooltips. Payload v2 optional fields only; no migration, gateway or hedge-solver change.
- The 1.82.0 tag was not pushed before the next fix landed, so on the owner's word (2026-12-08) the release was redone
  as 1.82.0 and also carries BUG-126 follow-up PR #86 (morning re-read learns its session; waiting-only follow-ups
  read nothing without a session) and PR #85 (docs/handoff.md, no CHANGELOG line). A 1.83.0 cut of PR #86 was pushed
  to prod (85be76f4) but never tagged; its CHANGELOG section was folded into 1.82.0. Tag pushed by the owner.

## Release 1.81.0

- Released on 2026-12-08 (MINOR: Added). Feature 193 (PR #81): public guides readable by search engines and AI
  crawlers — /guide guide read during SSR (3 s limit), per-page canonical/meta/JSON-LD, robots.txt (open on
  sapioai.ir only), sitemap.xml, llms.txt, llms-full.txt, noindex elsewhere. Frontend only; no migration, gateway or
  env change. Tag pushed by the owner.

## Release 1.80.0

- Released on 2026-12-08 (MINOR: Added). Feature 188 change «hedge-guide» (PR #80): public `/hedge-guide`
  «راهنمای پوشش ریسک» (what, how to ask, each answer part, FAQ); links from the hedge card (`#answer`), the form, the
  options guide, /guide «hedge» and the hedge text answers (`OptionGuideLine.HedgeLine`). No migration, no gateway or
  hedge-solver change. Tag pushed by the owner.

## Release 1.79.0

- Released on 2026-12-08 (MINOR by the owner's rule; Fixed only). BUG-129 (PR #79): `AuthSync` uses `resetQueries()`
  instead of `clear()`, so a page loading while the session refreshes (new tab on /guide) no longer stays pending.
  Frontend only. Tag pushed by the owner.

## Release 1.78.0

- Released on 2026-12-08 (MINOR: Added). Feature 186 change «telegram-connect-illustrated» (PR #78): /guide «تلگرام»
  section with six steps and pictures (light/dark), `/guide#section` scrolls after load, copy-link per section; API
  guide sections gain optional `images`. No migration, no gateway or hedge-solver change. Tag pushed by the owner.

## Release 1.77.0

- Released on 2026-12-08 (MINOR by the owner's rule for develop releases; Fixed only). BUG-127 (PR #77): «دریافت از کدال»
  matches umbrella sub-funds of multi-attachment Codal letters (description rules, workbook text, one-to-one assignment),
  sub-funds get the letter's Codal symbol, admin «انتخاب صندوق» on review rows. Data-only migration
  `Change179CodalSubfundStopPointReset` clears the Codal stop point once. No gateway or hedge-solver change. Tag pushed by
  the owner.

## Release 1.76.0

- Released on 2026-12-08 (MINOR: Added, Fixed). Feature 188 change «hedge-input-form» (PR #76): hedge form in the
  question list (web + phone), `underlyings?detail=true` rows carry `lastPrice`/`priceDate`, new hedge wordings
  («چه اختیار فروشی بخرم», «پوشش ریسک» alone), BUG-128 (hedge question shown instead of the generic clarification).
  No migration, no gateway or hedge-solver change. Tag pushed by the owner.

## Release 1.75.0

- Released on 2026-12-08 (MINOR: Added). Feature 188 change «hedge-beta-launch» (PR #75): «پوشش ریسک» experimental
  catalog topic (gated by `OptionAnalytics:HedgeEnabled` only), hedge answer with contracts now 3 credits (hold raised
  before the optimizer runs), mobile jump chips show «تازه/آزمایشی». No migration, no gateway or hedge-solver change.
  Tag pushed by the owner.

## Release 1.72.0

- Released on 2026-12-07 (MINOR: Changed). Feature 191 (PR #68): Telegram sends the quarterly report, balance sheet and
  cash flow answers as the web download picture (web canvas code bundled by `npm run build:telegram-image`, run in the
  API container's Chromium). PR 68 was merged into develop after the v1.71.0 release commit, and the merge put its
  CHANGELOG line under 1.71.0; this release moves it to 1.72.0 (prod v1.71.0 does not contain Feature 191).
  `api.Dockerfile` gained a Node stage. `TelegramStatementImages:DocumentDeliveryEnabled` stays off until the Linode
  gateway is rebuilt with sendDocument support. No migration. Tag pushed by the owner.

## Release 1.71.0

- Released on 2026-12-07 (MINOR: Changed). Feature 188 change «investor-centric-hedge-answer» (PR #69): hedge payload
  version 2 (`insight`: verdict, reasons, main plan, drops, payoff, entry answers), new chat text and web card,
  `OptionHedge:Effectiveness:*` settings (defaults in code). Hedge switch already on. No migration, no Telegram gateway
  change, no hedge-solver change. Tag pushed by the owner.

## Release 1.70.0

- Released on 2026-12-07 (MINOR). Added: Feature 188 protective-put hedge optimizer CHANGELOG line, now that the
  owner turned `OptionAnalytics:HedgeEnabled` on in prod (shipped earlier with the switch off: PR #52, #64 hedge-solver
  service, #65), plus the frontier chart redesign (PR #67). Fixed: BUG-124 cut-off model answer in question
  understanding (PR #66). Owner pushes the tag.

## Release 1.69.0

- Released on 2026-12-07 as MINOR on the owner's decision (contents are Fixed only, but the owner wanted the
  hedge solver release to bump the minor). First cut as 1.68.2 (prod 6d43b690, then e1ffdfde); 1.68.2 was never
  tagged and is not a version. BUG-117 needs_input rewrite (PR #50),
  BUG-119 leaked credit holds (PR #58 on prod / #59 on develop), BUG-120 monthly report wording (PR #60), BUG-121 Persian
  Codal alert card (PR #61), BUG-122 Feature 143 fetch starvation (PR #63). Shipped with switches off and no CHANGELOG
  line: Feature 190 paged paid list + gauge cells (PR #51, #62; `GreenValuationRanking__Enabled`), Feature 188 hedge
  part 2 (PR #52; `OptionAnalytics__HedgeEnabled`) and its CP-SAT `hedge-solver` service (PR #64, optional compose
  service built by prod-deploy.sh; build/health failures are warnings, API falls back in process), F190 label
  «کمترین فاصله» (PR #65). No migration, no Telegram gateway change. After deploy: BUG-119
  data repair (815 stale holds, 15 periods). Tag pushed by the owner.

## Release 1.68.0

- Released on 2026-12-07 (MINOR: Added + Fixed). Feature 189 free-form questions reach gate-routed answers (PR #46),
  BUG-116 non-equity fund workbooks + .xls + Codal attachment-page `&#39;` fix (PR #48). Shipped with switches off and
  no CHANGELOG line: Feature 188 slice 1 underlyings with listed options (PR #47), Feature 190 all-green ranking
  (PR #49). Feature 188 part B (hedge optimizer) was still in progress and is not included.

## Release 1.67.0

- Released on 2026-12-06 (MINOR: Added + Fixed). Feature 187 fund categories (PR #41, #43; switches off; only the
  /funds-guide page line ships, the chat line waits for ChatEnabled), BUG-114 fund-unit symbols (PR #44), Feature 186
  change free non-answers (BUG-115) + guide answers for where-questions (PR #45). Prod also carries the v1.66.1 hotfix.

## Release 1.66.1

- Released on 2026-12-06 (PATCH: Fixed, hotfix cut from prod, not develop, because develop holds unreleased
  Feature 187). BUG-113 (PR #42): gateway rejected every signed API call (body consumed before HMAC); API client
  read camelCase gateway answers case-sensitively and ignored RequestTimeoutSeconds. Needs the Telegram gateway
  image rebuilt on the Linode host as well as the normal deploy. prod merged back into develop.

## Release 1.66.0

- Released on 2026-12-06 (MINOR: Added). Feature 186 Sapio product guide (PR #38): public `/guide` page and
  `GET api/ai/v1/guide`. The LLM guide answer for generic Unsupported turns is off by default; turn on with
  `PRODUCT_GUIDE_URL=https://sapioai.ir/guide` and `PRODUCT_GUIDE_ENABLED=true` in the prod `.env` + `docker compose up -d api`.

## Release 1.65.0

- Released on 2026-12-06 (MINOR: Added + Changed). Change 088 `channel-gift-and-credits-reply` (PR #39): channel gift
  (10 once per Telegram account, 5 per Persian month) replaces the daily allowance; readable `/credits`. Ships the held
  Telegram `/ask` line: the Linode gateway was redeployed at 578fed12 on 2026-12-06. Needs
  `TELEGRAM_REQUIRED_CHANNEL_ID=@sapioai_ir` in the prod `.env` (set before the tag so deploy-prod's api recreate picks it up).

## Release 1.64.0

- Released on 2026-12-06 (MINOR: two Added). Feature 184 green-valuation buyers, funds (PR #34) and major holders
  (PR #35), switches `GreenValueBuyers:FundsEnabled` / `MajorHoldersEnabled` default off until the owner's AC-11 check;
  the lines ship now because turning a switch on needs no release. Feature 185 fund fair-use (PR #36,
  `FUND_FAIR_USE_MODE` default Off, data-only seed migration) has no user-facing line until Enforced. Telegram `/ask`
  line still held back under `[Unreleased]`.

## Release 1.61.0

- Released on 2026-12-05 (MINOR: one Added, three Fixed). One tag for everything on develop at the owner's request:
  BUG-110 multi-sheet fund workbook import and stored-report rebuild (PR #26, migration
  `Change179MultiSheetRebuild`), BUG-111 subscription counts (PR #28), funds with no exchange symbol (PR #29), admin
  data menu (PR #30). The Telegram `/ask` line stays held back under `[Unreleased]`.
- After deploy: owner runs «بازخوانی کامل از فایل ذخیره‌شده» dry-run on `/admin/fund-portfolio` (BUG-110 Gate C).

## Releases 1.41.3–1.43.0 (moved from MEMORY.md on 2026-12-02)

### Release 1.43.0

- Released on 2026-11-29 (MINOR: six Added items). The owner chose to announce the option features with this release
  and turn their switches on in the server `.env` right after the deploy: option comparison answers, starter card and
  symbol-menu item (Features 167/168), contract analysis and volatility (170), P&L scenarios (171) with change
  `scenario-direct-answer-and-feasibility` (`3a8f1c00`; `OptionAnalytics` payload now version 3).
- No migration. No Telegram gateway change. No new `.env` key.
- Release commit `be2c05d1`; prod merge `a4a81e19`; annotated tag `v1.43.0`. Release check and release-note tests
  passed. Deploy run 46287136011 succeeded in about 12 minutes; `/releases` lists 1.43.0 first.
- Open: the owner turns the switches on (order: TSETMC option contracts, order book, AdjPrice, instrument state →
  `OPTION_ANSWERS_ENABLED`, starter card → after one session of state data, the three `OPTION_ANALYTICS_*`); until
  then the 1.43.0 lines describe features that are still off. Owner checks: 167 AC-13, 168 AC-23, 170 AC-12,
  171 AC-11, change AC-12. TSETMC host 403 on one of two addresses still unverified from production.

### Release 1.42.1

- Released on 2026-11-29 (PATCH: one small Changed item). Feature 171 (option scenario P&L grid, `7a3367a2`)
  shipped dark: switch `OPTION_ANALYTICS_SCENARIO_ENABLED` default false; the Changed line says nothing changes in
  the app yet. The `OptionAnalytics` answer payload is now version 2 (Feature 170 answers too).
- No migration. No Telegram gateway change. One new optional `.env` key (default false).
- Release commit `b4503e49`; prod merge `d931afdf`; annotated tag `v1.42.1`. Release check and release-note tests
  passed. Deploy run 46264714631 succeeded in about 14m20s;
  `/releases` lists 1.42.1 first.
- Open: Feature 171 AC-11 (owner's production check after the switch is on) and its CHANGELOG line (171 task 6.4);
  Feature 170 rollout still open (instrument-state sync, then its two switches).

### Release 1.42.0

- Released on 2026-11-29 (MINOR: one Added item). Login-page live-session banner (`0d202bd9`, another session's
  work); Changed line for the option comparison label «اهرم» → «اهرم ساده» (option answers are still off on
  production). Feature 170 (option contract analytics and volatility, `0ce2e998`) shipped dark: switches
  `OPTION_ANALYTICS_CONTRACT_ANALYSIS_ENABLED` and `OPTION_ANALYTICS_VOLATILITY_ENABLED` default false, no
  CHANGELOG line until one is turned on (170 task 6.4).
- No migration. No Telegram gateway change. Two new optional `.env` keys (both default false).
- Release commit `3aeac353`; prod merge `fb90a4b4`; annotated tag `v1.42.0` (tag object `f5a93c37`). Release
  check and release-note tests 12/12 passed. Deploy run 46248101238 succeeded in about 13m; `/health` returned
  `Healthy`; `/releases` lists 1.42.0 first.
- Open: Feature 170 rollout (instrument-state sync for one session, then the two switches) and AC-12 (owner).

### Release 1.41.6

- Released on 2026-11-29 (PATCH: one Fixed item). BUG-058: the TSETMC daily trades and daily index syncs refetch
  the latest three stored trading dates (`TsetmcWebService:DailyRefetchTradingDays`, default 3), so a day stored
  incompletely (2026-11-28 for part of the market) is completed by the next run (`2dfc1da6`).
- No migration. No Telegram gateway change. No new required `.env` key.
- Release commit `8c68f056`; prod merge `51f7f754`; annotated tag `v1.41.6`. Release check and release-note tests
  12/12 passed. Deploy run 46235716471 succeeded in about 12m30s;
  `/health` returned `Healthy`; `/releases` lists 1.41.6 first.
- Open: owner runs `POST /api/v1/admin/tsetmc/dailytrades/sync` (or waits for the 17:00 run) and checks the Feature
  169 coverage: the 13 underlyings should show `lastTradingDate` 2026-11-28 or later.

### Release 1.41.5

- Released on 2026-11-29 (PATCH: one honest Changed line, same reason as 1.41.4). Feature 169 stage 2 shipped
  dark (`44a91950`): AdjPrice event evaluation (H3 rule) after each sync and on the admin evaluate endpoint,
  shared adjusted-price service, 168 HV on adjusted closes (option answers still off).
- No migration. No Telegram gateway change.
- Release commit `ddc3be20`; prod merge `f32f0e5b`; annotated tag `v1.41.5`. Release check and release-note
  tests 12/12 passed. Deploy run 46230594897 succeeded in about 11m;
  `/health` returned `Healthy`; `/releases` lists 1.41.5 first.
- Open: owner runs `POST …/price-adjustments/evaluate` and checks status counts; task 2.5 fixtures wait for the
  owner's tsetmc.com adjusted history (کاشانه, وصنعت, شستا, تجلی, اهرم).

### Release 1.41.4

- Released on 2026-11-29 (PATCH: one honest Changed line; owner chose it because a deploy needs a CHANGELOG
  version and nothing was user-visible). Feature 169 P0 stages 1, 3, 4 shipped dark (`7471b963`): AdjPrice
  events, pricing kernel (168 uses it; option answers still off), price band/status, risk-free rate history.
  All worker switches off (`TSETMC_ADJPRICE_ENABLED`, `TSETMC_INSTRUMENT_STATE_ENABLED`).
- **Migration ran:** `20261128221928_Feature169OptionsAnalyticsFoundation` (additive: 3 nullable columns on
  `DailyInstrumentTrades`, tables `PriceAdjustmentEvents`, `InstrumentTradingStates`, `OptionContractTermChanges`,
  `RiskFreeRates` + seed row). Owner acknowledged no DB backup before tagging. No Telegram gateway change.
- Release commit `980f4bcf`; prod merge `e829ee6f`; annotated tag `v1.41.4` (tag object `05b240d4`).
  Release check and release-note tests 12/12 passed. Deploy run 46223625752 succeeded; `/releases` lists 1.41.4.
- Open: owner's checkpoint 1.7 on production (adjprice sync, boundary check, coverage, instrument-state sync).

### Release 1.41.3

- Released on 2026-11-29 (PATCH: one Fixed item). The option comparison card no longer scrolls sideways on phones:
  table at a card width ≥ 40rem, one card per contract below that and in `/m`; stale-book view keeps its
  four-column table (change 168 `option-card-no-sideways-scroll`, `0567c54a`). Option answers are still off on
  production. Release commit `49378504`; prod merge `4efb3df1`; annotated tag `v1.41.3` (tag object `87603fc6`).
  No migration, no Telegram gateway change.
- Release check passed (Git Bash; WSL `bash` from PowerShell fails on CRLF with "no '## [Unreleased]' section");
  release-note tests 12/12. Card Vitest 17/17 and the browser check 28/28 passed before the release.
- Deploy run 46189408257 succeeded in about 5m. `https://api.sapioai.ir/health` returned `Healthy`;
  `https://sapioai.ir/releases` shows 1.41.3 first.

## Releases 1.38.0–1.41.2 (moved from MEMORY.md on 2026-11-29)

### Release 1.41.2

- Released on 2026-11-28 (PATCH: one small Changed item). The new-chat option starter card is behind its own switch
  `OptionAnswers:StarterCardEnabled` (default off); typed option questions and the symbol menu follow
  `OptionAnswers:Enabled` only (change 168 `option-starter-card-switch`, `853c6ad2`). Option answers are still off
  on production, so users see no difference yet. Release commit `de7fc44e`; prod merge `8ead7e21`; annotated tag
  `v1.41.2` (tag object `97130068`). No migration, no Telegram gateway change.
- Release check passed and release-note tests passed 12/12. Full solution and frontend suites were not run.
- Deploy run 46162999085 succeeded in 14m54s. `https://api.sapioai.ir/health` returned `Healthy`;
  `https://sapioai.ir/releases` shows 1.41.2 first.

### Release 1.41.1

- Released on 2026-11-28 (PATCH: release-note correction only, no code). OQ-184 answered: TahlilApp updates P/E, P/S
  and the equilibrium range once a day and on a new report, so production keeps the market-hours run off. Wording fix
  of the released 1.41.0 entry (summary line and first Changed bullet) in its own commit `6c8ad0a3`; 1.41.1 Fixed
  entry says the 1.41.0 note was wrong. Release commit `86855fda`; prod merge `f5a9df40` (merge-tree, dirty main
  worktree held another session's Feature 168 work); annotated tag `v1.41.1` (tag object `be6c1bce`).
- Release check passed; release-note tests 12/12. Deploy run 46162524677 succeeded (deploy job 4m41s). `/health`
  HTTP 200 `Healthy`; `/releases` lists 1.41.1.
- Open: the notes describe 06:00/19:00 Full runs and the CodalMirror refresh; the server `.env` steps (cron
  `30 2,15 * * *`, `CYCLICALWAVES_V2_CODAL_GAUGE_REFRESH_ENABLED=true`) were not verified by the release session.

### Release 1.41.0

- Released on 2026-11-28 (MINOR: two notable Changed items). Changed: CyclicalWaves v2 gauges and equilibrium
  ranges refresh during market hours and after CodalMirror filings, full runs at 06:00 and 19:00 Tehran
  (`acda444d`); the equilibrium card shows today's last trade price after the close (`29c88f4f`). Fixed: BUG-055,
  instruments sync stores the Persian symbol (`a3ae4633`). Shipped dark, no CHANGELOG line: Feature 167 option
  data (`aae83fef`, `TsetmcPolling:OptionContractsEnabled`/`OptionOrderBookEnabled` off) and Feature 168 option
  answers (`024e420f`, `OptionAnswers:Enabled` off); intraday and Codal gauge switches also default off.
  Release commit `1e8b2103`; prod merge `b5040432`; annotated tag `v1.41.0` (tag object `ada66196`).
- Migrations (run at API start, no backup; acknowledged by the owner): `20261128095025_Feature167OptionMarket`,
  `20261128150000_AddCyclicalWavesV2SyncRunNotBefore`.
- Release check passed and release-note tests passed 12/12. Full solution and frontend suites were not run.
- Deploy run 46159225899 succeeded in 14m18s. `https://api.sapioai.ir/health` returned HTTP 200 `Healthy`;
  `https://sapioai.ir/releases` shows 1.41.0.
- Open: CHANGELOG line for options when `OPTION_ANSWERS_ENABLED` is turned on; option rollout (instruments sync,
  stub backfill, option switches) and Feature 168 AC-23; BUG-055 production re-check after the first instruments
  sync; intraday/Codal gauge switches in the server `.env`.

### Release 1.40.0

- Released on 2026-11-28 (MINOR: one Added item). Added year-wide manual acquisition of completed Shamsi monthly
  company production/sales reports; the operator can still refresh one chosen month. Feature commit `ddf96c19`;
  release commit `3343f5f2`; prod merge `41de3e80`; annotated tag `v1.40.0` (tag object
  `70082bb2`). No database migration.
- Release check passed and release-note tests passed 12/12. Focused calendar tests passed 22/22, completed-month
  endpoint integration tests passed 3/3, and frontend production build passed. Full solution and frontend Vitest
  suites were not run. Frontend repository-wide ESLint reported pervasive CRLF errors; typecheck reported known
  existing failures.
- Deploy run 46119466994 succeeded in 14m11s. `https://api.sapioai.ir/health` returned HTTP 200 `Healthy`;
  `https://sapioai.ir/releases` lists 1.40.0 as «نسخهٔ جاری».
- Open: targeted monthly form Vitest coverage remains outstanding. Full frontend test suite and full solution
  suite remain unverified.

### Release 1.39.0

- Tagged on 2026-11-28 (MINOR: one notable Changed item). The equilibrium range card measures the distance to the
  lower bound, the midpoint and the upper bound from today's price, with the direction as a word («رشد» / «افت»)
  instead of a sign (change `159-…/equilibrium-distance-from-price`, `3863a943`). Backend and frontend; no migration,
  no Telegram gateway change.
- Develop release commit `25e09869`, prod merge `df79d8d8` (temporary worktree), annotated tag `v1.39.0`
  (tag object `e40a58e3`). Release check passed; release-note tests 12/12. Gauge unit tests (235) and the gauge
  frontend tests (69) passed before the release.
- Deploy run 46115565776 succeeded (about 11m40s). `/releases` lists 1.39.0 and
  `https://api.sapioai.ir/health` returned HTTP 200 `Healthy`.
- Open: the four-tile layout of the equilibrium card was verified by tests only, not in a browser or on a device;
  the owner is to look at it. BUG-053 still blocks the gauge card E2E tests. `specs/README.md` still says "not
  released" for this change and for the two changes of 1.38.0.

### Release 1.38.0

- Tagged on 2026-11-28 (MINOR: two Added items). Added the provider's forward P/E and P/S on the valuation gauge
  cards, with ingestion and storage of the gauge `forward` member (changes `148-…/gauge-forward-field` and
  `159-…/valuation-gauge-provider-forward`), and copy/share of the product revenue mix answer as an image
  (feature 075 change). All in commit `1c42ec79` (subject "valuation", committed by the owner).
- Develop release commit `0d9e3497`, prod merge `dfb8e858` (temporary worktree), annotated tag `v1.38.0`
  (tag object `3bbdf228`). Release check passed; release-note tests 12/12. Gauge unit tests (452), architecture
  tests (24) and the gauge card frontend tests (49) passed before the release; the product-mix change was not
  tested by the releasing session.
- **Migration:** `20261128090000_AddCyclicalWavesV2GaugeForwardValue` (five nullable `Forward*` columns and two
  check constraints on `cyclicalwaves."GaugeDetails"`). The owner acknowledged the missing database backup.
- Deploy run 46107436341 succeeded (about 11m30s). `/releases` lists 1.38.0 and
  `https://api.sapioai.ir/health` returned HTTP 200 `Healthy`.
- Open: the stored forward values fill on the next gauge sync (daily 23:30 UTC, or
  `POST /api/v1/admin/cyclicalwaves-v2/gauges/sync`); comparing them with TahlilApp's page and the read-only count in
  the 148 change's `tasks.md` are with the owner. BUG-053 still blocks the gauge card E2E tests. The production
  value of the Sapio estimate flag was not verified. `specs/README.md` still says "not released" for these changes.

## Releases 1.32.1–1.37.0 (moved from MEMORY.md on 2026-11-28)

### Release 1.37.0

- Tagged on 2026-11-28 (MINOR: an Added item). Added the public market research guide `/market-guide`
  (feature 166, `3e530c2f`); Changed the new-chat introduction (`ea317ab0`). Frontend and docs only; no backend,
  migration or Telegram gateway change.
- Develop release commit `79b01656`, prod merge `776ef099` (temporary worktree), annotated tag `v1.37.0`
  (tag object `98232ddd`), created and pushed by the owner. Release check passed; release-note, market-guide,
  experience, starter-card and auth tests passed (6 files, 105 tests); frontend build passed. The full frontend
  suite, lint, type check and backend tests were not run.
- Deploy run 46066135101 succeeded (deploy job about 4m). `/releases` shows 1.37.0 as «نسخهٔ جاری»;
  `/market-guide` returned HTTP 200 and `https://api.sapioai.ir/health` returned `Healthy`.
- Open: feature 166 verification tasks 5–7 are unchecked. `specs/bugs.md` still says "Not yet released" for
  BUG-052 and BUG-049, and `specs/README.md` still says feature 166 is "implemented locally"; both are outside
  the release records and were left for the owner. Legacy tags `v1.2.3`–`v1.3.6` remain on origin.

### Release 1.36.0

- Tagged on 2026-11-27 (MINOR: one Added item). Added copy/share of an own-industry comparison answer as an
  image (`908ecbfa`, frontend only; no backend, config or migration change).
- Develop release commit `b5db642e`, prod merge `f0ee1e4f` (merge-tree/commit-tree), annotated tag `v1.36.0`
  (tag object `b15b4b14`). Release check passed; release-note tests plus the two answer-image test files passed
  (3 files, 34 tests). Backend and the rest of the frontend suite were not rerun.
- Deploy run 46017335498 succeeded (deploy job 9m03s). `/releases` shows 1.36.0 as «نسخهٔ جاری»;
  `https://api.sapioai.ir/health` returned HTTP 200 `Healthy`.
- Open: `specs/README.md` still says "not released" for change `comparison-answer-image-share` (feature 125);
  left for the owner, as that file is outside the release records. Real-device check of image copy/share
  (iOS/Android/Telegram paste) was not done by this agent.

### Release 1.35.0

- Tagged on 2026-11-27 (MINOR: an Added item). Added copy/share of a valuation gauge answer as an image
  (`8175d846`); Changed deep analysis to weigh evidence (`8c86849d`); Fixed BUG-052, gauge fetch time on
  unchanged vendor values, so industry comparison and P/E, P/S gauge cards work on closed market days (`ed1059a7`).
- Develop release commit `53f6756b`, prod merge `25ffbdbb` (merge-tree/commit-tree), annotated tag `v1.35.0`
  (tag object `948a8f7d`). The three change commits were already on prod through untagged merges; this merge
  added only the changelog and docs commit `004acd31`. Release check passed; release-note tests 12/12. Backend
  and other frontend tests were not rerun for this release.
- Deploy run 45993560736 succeeded (17m44s). `/releases` shows 1.35.0 as «نسخهٔ جاری»;
  `https://api.sapioai.ir/health` returned HTTP 200 `Healthy`.
- Open: `specs/bugs.md` still says "Not yet released" for BUG-052 (and BUG-049, shipped in 1.32.1); the release
  process does not cover that file, so it was left for the owner. BUG-052 production check (task 0) and BUG-053
  (19 gauge E2E tests fail at host start) are open. Commit `c52739d9` (subject ".") set
  `ValuationGaugeCards:Enabled` and `ForwardEstimate:Enabled` to true and two `CapabilitySources` in the tracked
  `appsettings.json`; runtime values in production were not verified.

### Release 1.34.0

- Tagged on 2026-11-27 (MINOR). Added Sapio's forward P/E and P/S estimates to valuation gauge cards
  (OQ-136, `57fbbc3f`) and made new-chat starter cards ask for a symbol (`63346dea`).
- Develop release commit `9fe62ccb`, prod merge `d4b62c32`, annotated tag `v1.34.0` (tag object
  `1a93f76a`). The release check passed, as did 91 focused frontend and 79 focused backend tests.
  No migration or Telegram gateway change.
- Deploy run 45960803820 succeeded (11m36s from run start to completion). The public `/releases` page
  showed 1.34.0 as current, and `https://api.sapioai.ir/health` returned HTTP 200 `Healthy`.
- The forward-estimate flag defaults to off in the released commit. Its runtime value was not verified
  or changed. The local uncommitted appsettings edit was excluded.

### Release 1.33.0

- Published on 2026-11-26 (MINOR at the owner's request; the single Changed item is small, so the rules alone would
  have allowed a PATCH). OQ-137: «زیر حد پایین» with the absolute value when the price is below the equilibrium range,
  card and text answer. Change commit `909b7351`, develop release commit `49fab715`, prod merge `515cc066`, annotated tag
  `v1.33.0` (tag object `4be8d3f6`).
- Release check passed and release-note tests passed 12/12. No migration, no Telegram gateway change.
- Deploy run 45850567270 succeeded (deploy job 11m15s). `/releases` lists 1.33.0 first;
  `https://api.sapioai.ir/health` returned HTTP 200 `Healthy`.
- Open: OQ-136 blocked on the provider (Gate A pending). Untracked `tools/research/` (another session) was left out.
  Legacy tags `v1.2.3`–`v1.3.6` remain on origin.

### Release 1.32.1

- Published on 2026-11-26 (PATCH, Fixed: BUG-049, light-theme emerald text on the new-chat page reaches 4.5:1). Fix
  commit `28942fab`; also carries `0f34df4c` (OQ-136 forward ratio design proposal, docs only). Develop release commit
  `ec81c500`, prod merge `0ebcbdc8`, annotated tag `v1.32.1` (tag object `888a60ae`).
- Release check passed and release-note tests passed 12/12. No migration, no Telegram gateway change.
- Deploy run 45841835788 succeeded (deploy job 3m47s). `/releases` lists 1.32.1 first;
  `https://api.sapioai.ir/health` returned HTTP 200 `Healthy`.
- Open: OQ-136 blocked on the provider (Gate A pending). OQ-137 answered by the owner on 2026-11-26 («زیر حد پایین»),
  change in progress. Legacy tags `v1.2.3`–`v1.3.6` remain on origin.

## Releases 1.27.0–1.32.0 (moved from MEMORY.md on 2026-11-27)

### Release 1.32.0

- Published on 2026-11-26 (MINOR: an Added item, the «گیج‌های ارزش‌گذاری گدنا» starter card). Feature commit
  `ef7ef4cd` (159 change `valuation-gauge-starter-card`), develop release commit `9ed45529`, prod merge `d2a5a23a`,
  annotated tag `v1.32.0` (tag object `b0a1b2eb`).
- Release check passed and release-note tests passed 12/12. No migration, no Telegram gateway change.
- Deploy run 45838072183 succeeded (deploy job 4m08s). `/releases` lists 1.32.0 first;
  `https://api.sapioai.ir/health` returned HTTP 200 `Healthy`.
- Open: BUG-049 (light-theme emerald text below 4.5:1, pre-existing); OQ-136 forward needle blocked on the provider
  (design proposal, Gate A pending); OQ-137 open. Legacy tags `v1.2.3`–`v1.3.6` remain on origin.

### Release 1.31.0

- Published on 2026-11-26 (MINOR: a notable Changed item, the gauge price).
  - Changed: Feature 159 change `valuation-gauge-per-card-credits`, one credit per usable gauge card (three for the
    combined answer), with the hold raised before any read; a replayed turn reuses its original hold in every mode.
  - Changed: the equilibrium card no longer shows the quote provider name or the «بازه:» footer prefix.
- Commits:
  - copy edit `8ef840fd`, credits `03747161`, starter-card proposal `2c726b31` (docs only, Gate A pending);
  - develop release commit `af586bbc`;
  - prod merge `8033f4d1`;
  - annotated tag `v1.31.0` on `8033f4d1`.
- Checks:
  - the release check passed and release-note tests passed 12/12;
  - no migration and no Telegram gateway change;
  - backend failures compared by test name with clean HEAD `a6b9ed9f` and base `864b7344`: none new except
    load-related ones that pass alone; architecture 24/24; frontend build and lint passed.
- Deploy run 45823553842 succeeded (deploy job 11m26s). `/releases` returned HTTP 200 and lists 1.31.0 first;
  `https://api.sapioai.ir/health` returned HTTP 200 `Healthy`.
- Open:
  - OQ-136 (forward P/E), OQ-137 (negative lower-bound label), OQ-141 and OQ-142 (starter card, Gate A pending);
  - prod and develop still differ in the same four pre-existing files.

### Release 1.30.0

- Published on 2026-11-26 (MINOR).
  - Added: the valuation gauge cards, already enabled in production by the owner after 1.29.2.
  - Changed: the Feature 159 change `valuation-gauge-cards-visual-refresh`: two-decimal ratios, whole-rial prices,
    green/black/red bounds, derived figures, the price band, and the segmented control on phones.
- Commits:
  - feature `f9de68e4` and label fix `efdf00a4`;
  - develop release commit `e318e0d5`;
  - prod merge `b4ddedf7`;
  - annotated tag `v1.30.0` (tag object `99ff80b5`).
- Checks:
  - the release check passed and release-note tests passed 12/12;
  - no migration and no Telegram gateway change;
  - backend failures were compared by test name with `864b7344`: none new once load-related timeouts were rerun alone.
- Deploy run 45809746873 succeeded (deploy job 10m45s). `/releases` returned HTTP 200 and lists 1.30.0 first;
  `https://api.sapioai.ir/health` returned HTTP 200 `Healthy`.
- Open:
  - OQ-136, the forward P/E needle (provider data needed);
  - OQ-137, the wording of the «بالای حد پایین» tile when the figure is negative;
  - prod and develop still differ in four pre-existing files (compose override and its backup on prod;
    `.deepcode/settings.json` and a skill file on develop).

### Release 1.29.2

- Published on 2026-11-26 (PATCH, Fixed: «ترکیب فروش/درآمد ماهانه ‹نماد›» in a monthly sales conversation opens the
  product mix table). Fix commit `a7fe38b2`; also carries `3c9593b2` (Feature 159 change
  `standalone-valuation-gauge-cards`, off by default via `VALUATION_GAUGE_CARDS_ENABLED`, so not in the changelog).
  Develop release commit `ead299fe`, prod merge `ee28d1eb`, annotated tag `v1.29.2` (tag object `29627bb7`).
- Release check passed and release-note tests passed 12/12. No migration, no Telegram gateway change.
- Deploy run 45768239733 succeeded (deploy job 11m27s). `/releases` returned HTTP 200 and lists 1.29.2 first;
  `https://api.sapioai.ir/health` returned HTTP 200 `Healthy`.
- Open: the gauge cards stay off in production until the owner enables them (staging check pending, see the change's
  `tasks.md`); enabling them is a configuration change, and a changelog «Added» entry belongs to the release in which
  they become visible. The live Fajr monthly mix wording has not been exercised by an authenticated user.

### Release 1.29.1

- Published on 2026-11-25 (PATCH, Fixed). BUG-048 fix commit `c9103364`, develop release commit
  `2f301185`, prod merge `23850a47`, and annotated tag `v1.29.1` (tag object `4cfd17ac`).
  The release check passed and release-note tests passed 12/12. No migration is required.
- Deploy run 45582343689 succeeded, with a deploy job of 11m20s. The public release page returned HTTP 200
  and showed 1.29.1 as current with the Fajr entry. The public API health endpoint returned HTTP 200 and Healthy.
- The release corrects monthly sales report routing, prioritizes leading products in rate suggestions,
  and opens monthly sales report discussions in Simple mode with web search off. The public checks verified the
  deployment. The authenticated Fajr conversation has not been exercised against live data.

### Release 1.29.0

- Published on 2026-11-25 (MINOR: Added user-initiated support requests from the existing web inbox).
  Feature commit `9b414351`, develop release commit `24396ac9`, prod merge `216a9f5c`, and annotated tag
  `v1.29.0` (tag object `b5b8d0a2`). Deploy run 45550145476 succeeded, with a deploy job of 10m31s.
  The public release page returned HTTP 200 and showed 1.29.0 as current, with the support entry.
  The public API health endpoint returned HTTP 200 and Healthy.
- The tag/changelog check passed and release-note tests passed 12/12. No new Auth migration is needed.
  Feature 165's existing schema shipped in 1.22.0. Queue ownership and the internal response target remain open in OQ-129.

### Release 1.28.0

- Published on 2026-11-24 (MINOR: Added «‹نماد› را با صنعت خودش مقایسه کن» to the desktop symbol menu
  (watchlist, market movers) and the mobile symbol sheet). Feature commit `bc6d521b`; also carries
  `0a15e2b0` (BUG-047 tests) and `bb9d8f16` (BUG-046 docs), neither in the changelog. Develop release commit
  `8f22ff11`, prod merge `bd5aeafe` (merge-tree/commit-tree), annotated tag `v1.28.0` (tag object `4769dd7e`).
- Release-note tests passed 12/12 and the tag/changelog check passed. Deploy run 45443715705: success
  (about 4m30s); `/releases` returned HTTP 200 and lists 1.28.0 first. `gh run watch` dropped on a transient
  api.github.com connection error; the result was confirmed with `gh run view`.

### Release 1.27.0

- Published on 2026-11-24 (MINOR: Added new-chat starter cards for own-industry comparison and cash flow +
  Fixed whole-rial equilibrium price in the industry comparison). Commits `4c0e7a36` (fix), `dbec5919`
  (feat), develop release commit `ef48972a`, prod merge `f8c31cf4` (merge-tree/commit-tree), annotated tag
  `v1.27.0` (tag object `b39ed230`).
- Release-note tests passed 12/12 and the tag/changelog check passed. Deploy run 45424581870: success (12m8s); verified 2026-11-24 with `gh run list` and https://sapioai.ir/releases (HTTP 200).
- Owner's uncommitted edits (054 fix-instrument-catalog-coverage tasks.md, BUG-046 row in specs/bugs.md) were
  left out of the release.

## Releases 1.21.0–1.26.0 (moved from MEMORY.md on 2026-11-26)

### Release 1.26.0

- Published on 2026-11-24 (MINOR: Changed responsive industry comparison table + Fixed own-industry
  follow-ups that 1.25.0 shipped as stock reviews). Commits `c933de52` (fix), `865fcbf7` (feat), develop
  release commit `883d7a0f`, prod merge `409685c7` (built with merge-tree/commit-tree), annotated tag
  `v1.26.0` (tag object `8b29496f`).
- Release-note tests passed 12/12 and the tag/changelog check passed. Deploy run 45415321300 succeeded
  in 16m1s. `/releases` returned HTTP 200 and lists 1.26.0 first.
- Open (pre-existing, not caused by this release): 6 IndustryComparisonRoutingEndpointTests cases,
  ProductRevenueMixFollowUp075Tests baseline entries, 6 frontend tests listed in the 125
  responsive-comparison-table tasks.md.

### Release 1.25.0

- Published on 2026-11-24 (MINOR, added industry comparison follow-up suggestions). Feature commit
  `ee988b8c`, develop release commit `dc0fdeaa`, prod merge `f97a6a68`, annotated tag `v1.25.0`
  (tag object `b3b243e4`).
- Release-note tests passed 12/12 and the tag/changelog check passed. Deploy run 45400545788 succeeded
  in 14m25s. The public releases page lists 1.25.0 first, the API health endpoint returned Healthy,
  and all three deployed containers use image tag `f97a6a6` with zero restarts.

### Release 1.24.1

- Published on 2026-11-24 (PATCH, BUG-046). Fix commit `d1f6fd90`, develop release commit `19fc6ee0`,
  prod merge `ed54795e`, annotated tag `v1.24.1` (tag object `066b8b1c`).
- Release-note tests passed 12/12 and the tag/changelog check passed. Deploy run 45390728992 succeeded
  in 11m43s. The public releases page lists 1.24.1 first, API health is healthy, and all three deployed
  containers use image tag `ed54795` with restart count zero.
- The one-time production Instruments sync and valuation coverage verification are separate operations
  following deployment.

### Release 1.24.0

- Published on 2026-11-23 (MINOR: Changed with new capability and additive API fields). Feature commit
  `0b5f3014`, develop release commit `9936c234`, prod merge `3f2d361a`, annotated tag `v1.24.0` (tag object
  `80df2845`). Deploy run 45256376423 succeeded in about 10m20s. `/releases` returned the new build and lists
  1.24.0 first.
- Admin conversation log: rows without a tenant user account show the actor kind (configured API client name or
  unknown) and ID, with an actor dialog (copy, filter by ID). No database migration or Telegram gateway change.
  Release-note tests passed 12/12 and the tag/changelog check passed.
- Open: confirm on production that these rows resolve to API client names (client list is server configuration
  only). Backlog: API-client conversations are labelled «وب».

### Release 1.23.1

- Tagged on 2026-11-23 (PATCH: Fixed). Fix commit `998a1082`, develop release commit `79187b89`, prod
  merge `59bce290`, annotated tag `v1.23.1` (tag object `a5757658`). Deploy run 45226817725 succeeded
  (outcome confirmed while releasing 1.24.0).
- BUG-045: the admin conversation log opens Customer 360 for accounts in the effective tenant and retains
  the question and answer for rows with no account. No database migration or Telegram gateway change.
  Release-note tests passed 12/12 and the tag/changelog check passed.

### Release 1.23.0

- Published on 2026-11-23 (MINOR: Added). Feature commit `81525218`, develop release commit `4fb27a7f`, prod
  merge `50c652c7`, annotated tag `v1.23.0` (tag object `a8c2198`). Deploy run 45211036100 passed and
  `/releases` was verified to show 1.23.0 as current.
- The admin conversation log opens Customer 360 from the user cell. The shared dialog supports manual credit
  grants for authorized administrators and has a responsive RTL layout. No database migration or Telegram
  gateway change. Release-note tests passed 12/12 and the tag/changelog check passed.

### Release 1.22.0

- Published on 2026-11-22 (MINOR: Added). Develop release commit `4e7a4cfc`, prod merge `32810830`, annotated tag
  `v1.22.0`. Deploy run 45065263416 succeeded in about 9m40s. `/releases` returned HTTP 200 and lists 1.22.0.
- Ships Feature 165 in-app messages (`3ac47a08`) and the 162 change `local-company-data-context` (`136a131a`, which
  also carries Feature 125 CyclicalWaves v2 relative valuation, off in production by default).
- Migrations ran with no backup, acknowledged by the owner: `Feature165InAppMessages` (Auth) and
  `AddCyclicalWavesV2RelativeValuation` (FinancialIngestion, nullable columns and an index only).
- Open: 165 verification tasks (browser walkthrough, access tests, rollout docs; OQ-129); 162 owner live check AC-12
  (T25); 4 frontend 165 tests timed out locally; unit tests `AnalyticalAnswerAndReportScoreTests` and
  `NavigatorEvaluationReliabilityTests` failed outside the baseline and are uninvestigated. No Telegram gateway changes.

### Release 1.21.0

- Published on 2026-11-21. Annotated tag `v1.21.0` points to prod merge `5beaa9b4`.
- Deploy run 44945400621 succeeded in 9m46s. The public release page returned the new version. The 23 release-note and cash-flow tests passed.

## Releases 1.13.1–1.17.1 (detail, recorded 2026-11-18)

- Latest released version: **1.17.1** (PATCH: Fixed only), annotated tag `v1.17.1` (tag object
  `b685c747d28be36c683c931ae8a2b26a78d8b843`) on prod merge commit `bc38de3e` ("Merge develop into prod for
  v1.17.1"; parents prod `3c68b8f`, develop release commit `da7fe4ef`). Deploy run 44307527081 succeeded in 8m53s.
  `/releases` returned HTTP 200 with 1.17.1 marked as the current version; API health returned HTTP 200 `Healthy`.
- 1.17.1 ships the BUG-033 billing fix: successful financial-report discussions settle at the fixed two-credit price
  instead of failing when the selected base operation would otherwise charge more. Focused integration tests passed
  35; 7 PostgreSQL tests were skipped because database connection configuration was unavailable. Release-note tests
  passed 12/12. No database migration.
- Base for "commits since last release": `v1.17.1`.
- Previous: 1.17.0 (MINOR: notable Changed), annotated tag `v1.17.0` (tag object `88b9093`) on
  prod merge commit `3c68b8f` ("Merge develop into prod for v1.17.0"; parents prod `dfd4730`, develop release commit
  `33aefd8`). Deploy run 44228930762 succeeded in 3m58s. `/releases` returned HTTP 200 with 1.17.0 as the newest
  heading. The server reported API healthy (migrations/startup), frontend 200, and worker running without restarting.
- 1.17.0 ships Dastkhat Main and FaNum typography for desktop and mobile PWA, with the Dastkhat font assets cached
  offline. No database migration. Release-note tests passed 12/12. Broader frontend baseline failures and the open
  desktop overflow criterion are documented in `specs/153-mobile-pwa-workspace/changes/dastkhat-font-typography/ImplementationReport.md`.
- Previous: 1.16.0 (MINOR: notable Changed), annotated tag `v1.16.0` (tag object `d46ebc1`) on
  prod merge commit `dfd4730` ("Merge develop into prod for v1.16.0"; parents prod `63161ec`, develop release commit
  `71df9ed`). Deploy run 44158131482 succeeded in 9m30s. `/releases` HTTP 200, newest heading 1.16.0.
- 1.16.0 ships Feature 163 change `answer-readability` (`3c696e6`, merge `7718f98`): shared answer layout rules for
  the 163 and 162 prompts, `GroundedAnswerLayout.Normalize` (thousands separators), web typography for all Markdown
  answers, Telegram bold in the API renderer (not the gateway host). No migrations. The real-model layout check (T7)
  was still open at release. The owner had merged develop into prod (`63161ec`) before the CHANGELOG commit, so the
  release commit was merged into prod a second time (merge-tree + commit-tree) before tagging.
- Previous: 1.15.1 (PATCH, Fixed only), annotated tag `v1.15.1` (tag object `d4f4fae`) on prod
  merge commit `842fa37` ("Merge develop into prod for v1.15.1"; parents prod `738c926`, develop release commit
  `3131c52`). Deploy run 44051050496 succeeded in 9m4s. `/releases` HTTP 200, newest heading 1.15.1.
- 1.15.1 ships BUG-032 (`9431584`, merge `219d5a3`): «سهم X را تحلیل/بررسی کن» take the comprehensive-analysis
  route; the agent-tool "not found" card keeps the 30-day sentence. No migrations. The 163 fallback behind it needs
  `SymbolGroundedFallback__Enabled=true` in the server `.env`; on 2026-11-17 the owner's key was misspelled
  («SymbloGroundedFallback»), so 163 was likely off in prod — not verified after the release.
- 2026-11-17 (1.15.1): a worktree under the scratchpad failed (path too long), so the prod merge was built with
  `git merge-tree --write-tree` + `git commit-tree` and pushed as `<sha>:refs/heads/prod`.
- prod differs from develop in 4 non-app files (`docker-compose.override.yml`, its `.bak-20261103`,
  `.deepcode/settings.json`, an `implementing-domain-driven-design/SKILL.md`); unchanged since at least 1.15.0.
- Previous: 1.15.0 (MINOR: notable Changed), annotated tag `v1.15.0` (tag object `81a8814`) on
  prod merge commit `738c926` ("Merge develop into prod for v1.15.0"; parents prod `7070079`, develop release
  commit `dd1947b`). Deploy run 44018545211 succeeded in 8m23s. `/releases` HTTP 200 and its HTML contains 1.15.0.
- 1.15.0 ships financial-query credit pricing (`e6c0d02`): answered financial-statement table/analysis and
  monthly sales/product trend turns cost 2 credits (were 1 via `AiQuery.Scanner`); NoData stays free. No
  migrations. The owner had merged develop into prod (`7070079`) before the CHANGELOG commit, so the release
  commit was merged into prod a second time before tagging.
- 2026-11-17: the owner ran the worktree commands from PowerShell, where `$TMP` was empty; the worktree landed at
  `C:/prod-release` and its removal failed while the shell's cwd was inside it (empty folder left behind, git
  worktree metadata gone). Use an explicit absolute path when handing PowerShell commands to the owner.
- Previous: 1.14.0 (MINOR: Added), annotated tag `v1.14.0` (tag object `565f990`) on prod
  merge commit `0e2838e` ("Merge develop into prod for v1.14.0"; parents prod `cd2ae25`, develop release commit
  `041fad9`). Deploy run 43882866503 succeeded in 9m8s. `/releases` HTTP 200 and its HTML contains 1.14.0.
- 1.14.0 ships Feature 163 symbol-grounded fallback (+ fix `15f1e84`), the 30-day TahlilApp analysis window
  (`66cd449`, `9f6bff8`), and the owner's untagged prod merge `cd2ae25` (Report Discussion 2 credits per answered
  turn `b917c28`, «… را تفسیر کن» suggestion `a94617f`); the owner decided cd2ae25 ships with 1.14.0, and the
  release manager added its two changelog lines. 163 (`SymbolGroundedFallback:Enabled`) and 162
  (`ReportDiscussion:Enabled`) are flag-gated, default off; whether prod `.env` enables them was not verified.
- Lesson 2026-11-16: check `git log v<last>..origin/prod` before a release; prod may carry untagged merges.
- 2026-11-16 (1.14.0): the main worktree had the owner's uncommitted work, so the prod merge was done in a
  temporary worktree `D:/wt/release-prod` (removed afterwards). Only `CHANGELOG.md` was staged on develop.
- Previous: 1.13.1 (PATCH, Fixed only), `v1.13.1` on `71c0614`, run 43802887944 success.
- 1.13.1 ships BUG-031 (`d8ff5f9`): Report Discussion analysis follow-ups no longer end in zero-credit fallbacks.
  The feature sits behind `ReportDiscussion:Enabled` (default off; prod could enable it via server `.env`, which
  reaches the API through env_file). Live end-to-end check T6 for BUG-031 was still pending at release.
- 2026-11-16: main worktree had develop checked out, no worktree had prod; the prod merge was made with
  `git merge-tree --write-tree` + `git commit-tree` + `git update-ref` (clean). This MEMORY.md was identical on
  prod and develop at that time; it was left uncommitted (not part of the release commit).
- Owner runs git from Windows PowerShell 5.1: give one command per line, no `&&`, no unset `$VARS` in paths.
- prod carries owner commit `1e68bd6` ("a": this MEMORY.md + deleted `.deepcode/settings.json` and a `.roo` skill)
  that develop lacks; it stays on prod only. This file therefore differs between prod and develop; committing
  it on develop will conflict with prod on the next develop->prod merge (resolve by taking the newer content).
- Pattern since 1.4.0: release commit on develop, `Merge branch 'develop' into prod` (--no-ff) in the main
  worktree (prod checked out there), tag the prod merge commit. develop may be checked out in `D:\wt\a`.
- Note: `da623ed` (analysis-card line breaks fix) landed on develop after the 1.8.0 release commit but was
  merged into prod before tagging `v1.8.0`, so it shipped in 1.8.0 without a changelog line.
- `src/frontend/node_modules` exists only in the main worktree; to run the changelog vitest in another worktree,
  junction it temporarily (gitignored) and remove the junction afterwards.

## Release log

| Version | Date | Commit (prod) | Deploy | Notes |
|---|---|---|---|---|
| 1.104.0 | 2026-12-14 | (see prod merge "Merge develop into prod for v1.104.0") | owner pushes tag | PR 149 (BUG-150 same-user token refresh keeps the page) + PR 150 (F204 MCP phase-2 fixes) + PR 151 (F199 B3–B7 adjusted bars, B11 instrument-kind census; admin only, switch TechnicalBars__Enabled off). Migration Feature199AdjustedBars (2 new tables). |
| 1.105.0 | 2026-12-14 | (see prod merge "Merge develop into prod for v1.105.0") | owner pushes tag | PR 153 (F199 B9 latest base volume + below-base-volume flag, B10 InsCode continuity links with audited confirm/reject, C1 coverage report endpoint, C2 admin page /admin/data/technical) + PR 154 (F199 phase-1 plan draft, docs). Migration Feature199InsCodeLinksBaseVolume. v1.104.0 tag was not on origin yet when cut. |
| 1.106.0 | 2026-12-14 | (see prod merge "Merge develop into prod for v1.106.0") | owner pushes tag | PR 155 (F205 Slice A: IME physical trades ingestion + producer mapping, admin page /admin/data/ime, IME_TRADES_ENABLED / IME_TRADES_BACKFILL_ENABLED off, no CHANGELOG line) + PR 156 (BUG-149 follow-up: numbered «شخص حقیقی») + PR 157 (BUG-151 trade verbs not option symbols). Migration Feature205ImeTrades. |
| 1.91.0 | 2026-12-10 | (see prod merge "Merge develop into prod for v1.91.0") | owner pushes tag | PR 121 (F194 fixed answers for help assistant starter questions, no model call). No migration, no Telegram gateway change. |
| 1.90.0 | 2026-12-10 | (see prod merge "Merge develop into prod for v1.90.0") | owner pushes tag | Owner stopped the v1.89.0 deploy after pushing its tag; 1.90.0 = 1.89.0 content + PR 117 (gateway support logs, per-bot offset, @SapioAIBot support bot) + PR 118 (F197 answer-on-resume) + PR 120 (BUG-143 hedge implausible put asks). Migration AddTelegramSupportWaitingQuestion. Telegram gateway on Linode must be rebuilt. |
| 1.89.0 | 2026-12-10 | (see prod merge "Merge develop into prod for v1.89.0") | owner pushes tag | PR 119 (F195 Claude Haiku 5.5 chat/completions fallback via ArvanCloud, AI_MODEL_ROUTE_FALLBACK_ENABLED default false, no CHANGELOG line) + PR 116 (F197 activation docs, gateway HttpClient logging off so bot tokens never reach logs; Security line). No migrations. Gateway appsettings/compose changed (rebuild optional; Linode already had the override). PR 120 (BUG-143) not included: merge was blocked from the cloud session. |
| 1.87.0 | 2026-12-09 | (see prod merge "Merge develop into prod for v1.87.0") | owner pushes tag | F196 option decision support + semantic intent layer (PR 102, SemanticIntent:Mode Off, OptionAnswers:SelectionEnabled false, no CHANGELOG line) + F195 Arvan provider routes (config, OpenAI default) + F197 Telegram support (switches off, no line) + PR 104 (BUG-137, option fee 0.103%) + PR 105 (BUG-138) + PR 110 (BUG-139) + PR 113 (user stats credit report, BUG-141) + F194 admin review page. Migrations: AddHelpAssistantInteractionReviewColumns, AddOptionSelectionSnapshots, AddSemanticIntentTurns, AddTelegramSupportConversations. |
| 1.86.0 | 2026-12-08 | (see prod merge "Merge develop into prod for v1.86.0") | owner pushes tag | PR 98 (BUG-136 help assistant repeats OpenAI intermittent region 403, QuickRefusalRetries=4) + PR 97 (BUG-135 «… را تفسیر کن» routing). No migration/gateway/solver change. |
| 1.85.0 | 2026-12-08 | (see prod merge "Merge develop into prod for v1.85.0") | owner pushes tag | PR 96 (BUG-134 help assistant 403: OpenAI via Responses API, provider error code in log, 1500 tokens / 20 s) + PR 94 (F186 guide answer on the help engine once HELP_ASSISTANT_API_KEY is set) + PR 95 (BUG-133 late monthly reports, switch MonthlyReportCatchUp off, CHANGELOG line held). Migration 20261208185732_Bug133LateMonthlyReports (Financial ingestion, additive). No gateway/solver change. |
| 1.84.0 | 2026-12-08 | (see prod merge "Merge develop into prod for v1.84.0") | owner pushes tag | Feature 194 help assistant (PR 91–94). CHANGELOG Added line ships with this release because the owner turns `HELP_ASSISTANT_ENABLED=true` (OpenAI, gpt-6-luna) on right after deploy. No migration listed here; no gateway/solver change. |
| 1.24.0 | 2026-11-23 | 3f2d361a | run 45256376423 success (10m20s) | admin conversation log identifies actors without a user account (API client name or unknown ID, actor dialog) |
| 1.23.1 | 2026-11-23 | 59bce290 | run 45226817725 success | BUG-045: Customer 360 only for tenant accounts in the conversation log |
| 1.23.0 | 2026-11-23 | 50c652c7 | run 45211036100 success | Customer 360 from the conversation log; manual credit grants |
| 1.22.0 | 2026-11-22 | 32810830 | run 45065263416 success (9m40s) | Feature 165 in-app messages; 162 local company data context; 2 migrations |
| 1.21.0 | 2026-11-21 | 5beaa9b4 | run 44945400621 success (9m46s) | |
| 1.20.1 | 2026-11-21 | c4daca91 | run 44819110116 success (3m52s) | PATCH: BUG-038, Feature 161 cash flow report keeps a fixed light surface in both site themes (`dark:` classes followed the OS, not the site theme). Fix `dc31e32b`, docs `13c5a07c`, release `adba40db`. prod merge built with `git merge-tree --write-tree` + `git commit-tree` (no prod checkout); the coordinator pushed and tagged on the owner's direct approval in the session. `/releases` lists 1.20.1. No migrations, no Telegram gateway change. Open: BUG-039 (legend contrast), BUG-040 (2 pre-existing Vitest failures). |
| 1.20.0 | 2026-11-20 | 82970ec3 | run 44810836856 success (9m03s) | Feature 164 admin page «تاریخچه پرسش و پاسخ کاربران» (read-only, admin.users.read) + BUG-037 fix in 149 customer chat history. Migration `20261120193227_AddMessagesUserCreatedAtIndex` (partial index on Messages, CREATE INDEX CONCURRENTLY) ran at API start; owner acknowledged no backup. API Healthy, frontend 200, worker steady; `/releases` shows 1.20.0 as current. prod was merged twice for this version (`de728c78`, then `82970ec3` with the admin menu overflow fix `d5a4e833`); the tag is on the second. Open: OQ-120 (status-filter count exceeds 5 s timeout), 164 task 7.2 production read-only EXPLAIN; user-search slowness reported by the owner was not reproduced locally (DB steps 2–16 ms), no index added. No Telegram gateway change. |
| 1.19.0 | 2026-11-20 | f975690e | run 44801484039 success (20m40s) | grounded analysis on (Simple/Deep, web search, 8/12/16/25 credits, 163 offer after «تحلیل کن»); Feature 081 period summary switched off (its questions get the 163 offer); BUG-035 fix. No migrations. Telegram gateway change (offer button answered first) needs the separate gateway host updated. Launch items left to the owner: `.env` WebSearch capability on the OpenAI provider, `TELEGRAM_GATEWAY_REQUEST_TIMEOUT_SECONDS=120` on the gateway host, reverse proxy ≥120 s; T00/T15 of change sol-deep-analysis-web-search still open. Not merged: `feature/release-1.17.0-dastkhat` (rollback override, skill deletion), Feature 164 (uncommitted in another worktree). |
| 1.18.0 | 2026-11-18 | 420382fe | run 44326157068 success | analytical financial-report answers (162/163): amounts in همت / میلیارد تومان, newest-period analysis, 0–100 score for quarterly income statements |
| 1.17.1 | 2026-11-18 | bc38de3e | run 44307527081 success | BUG-033: fixed-price settlement for successful Report Discussion answers |
| 1.17.0 | 2026-11-18 | 3c68b8f | run 44228930762 success | Dastkhat Main + FaNum typography for web/mobile PWA; offline font cache |
| 1.16.0 | 2026-11-17 | dfd4730 | run 44158131482 success | readable layout for grounded report answers (163/162), web typography, Telegram bold |
| 1.15.1 | 2026-11-17 | 842fa37 | run 44051050496 success | «سهم X را تحلیل/بررسی کن» take the analysis route (BUG-032) |
| 1.15.0 | 2026-11-17 | 738c926 | run 44018545211 success | financial-statement and monthly sales-trend answers cost 2 credits |
| 1.14.0 | 2026-11-16 | 0e2838e | run 43882866503 success | answers from the quarterly income statement for unanswered single-symbol questions (flag-gated); TahlilApp analyses only from the last 30 days; Report Discussion 2 credits + «… را تفسیر کن» suggestion |
| 1.13.1 | 2026-11-16 | 71c0614 | run 43802887944 success | Report Discussion analysis follow-ups no longer fail (BUG-031; feature flag-gated) |
| 1.13.0 | 2026-11-15 | 1f4ab9ef | run 43747994724 success | self-service profile editing on web and mobile; assistant response system update |
| 1.11.0 | 2026-11-12 | 34e0b32 | run 43160802312 success | answers from financial statements (one income-statement item, multi-company comparison) and monthly product reports, safe refusal; desktop shows the question while its answer is prepared (BUG-023) |
| 1.10.0 | 2026-11-11 | 7b69391 | run 43054189283 success | follow-up suggestion boxes on balance sheet and other single-symbol answers; «تحلیل X» takes the comprehensive-analysis route |
| 1.107.0 | 2026-12-14 | (see prod merge "Merge develop into prod for v1.107.0") | owner pushes tag | PR 158 (F199 B11 universe classification + eligibility, admin GET technical-data/universe, sub-tab) + PR 159 (F199 B13 band sampling per market, table TechnicalBandPeriods). Migration Feature199TechnicalBandPeriods. |
| 1.108.0 | 2026-12-14 | (see prod merge "Merge develop into prod for v1.108.0") | owner pushes tag | Carries 1.107.0 (owner cancelled its deploy) + PR 160 (BUG-152: IME admin producer list and coverage 500 on PostgreSQL). No migration/config change. |
| 1.109.0 | 2026-12-14 | (see prod merge "Merge develop into prod for v1.109.0") | tag pushed; deploy ROLLED BACK (BUG-154 migration timeout) | PR 161 (IME bulk confirm), 162 (F206 fund mapping page, line), 163 (F205 export stats, migration Feature205ImeExportTrades), 164/169/170 (F199 B11, C3, phase-1 engine; admin/off), 165 (F205 Slice B, migration Feature205ImeMonthlySales), 166 (BUG-153, line), 171 (F205 Slice C, IME_SALES_PREVIEW_ENABLED off, line held). |
| 1.110.0 | 2026-12-14 | (see prod merge "Merge develop into prod for v1.110.0") | owner pushes tag | 1.109.0 content + PR 175 (BUG-154 migration command timeout 1800 s) + PR 167/172/173/174 (F199 phase-1 docs, inputs/snapshots with migration Feature199TechnicalSnapshots, close-outside-range fact, overview). |
| 1.111.0 | 2026-12-15 | (see prod merge "Merge develop into prod for v1.111.0") | owner pushes tag | PR 177/178/180/182 (F199 phase 1: Telegram overview picture, /technical-guide (noindex), snapshot history run, technical screen + 12 TA_* ready filters + radar; TECHNICAL_OVERVIEW/SCREENER/RADAR switches off, lines held). Redone 2026-12-15 after the owner cancelled the first tag (41480daf, tag deleted): + PR 176 (F207 TSE hours from 1405/10/08), PR 179 (F204 phase 3 tasks 1-3, no line), PR 181 (F188 hedge cost/wording). No migration. |
| 1.112.0 | 2026-12-15 | (see prod merge "Merge develop into prod for v1.112.0") | owner pushes tag | PR 183 (F204 screen_market loads only universe instruments, no line) + PR 184 (BUG-155 admin snapshot runs: TechnicalSnapshotRuns.Trigger varchar 32 -> 128, migration Bug155SnapshotRunTriggerLength) + CHANGELOG Added lines for F199 overview/screener/radar (owner turned the switches on in prod before v1.111.0). |
| 1.113.0 | 2026-12-15 | (see prod merge "Merge develop into prod for v1.113.0") | owner pushes tag | PR 185 (F208 Slice A: admin IME product prices tab + MCP get_ime_product_prices, no migration/switch) + PR 186 (F204 adjusted factor query reads current generation only). |
| 1.114.0 | 2026-12-15 | (see prod merge "Merge develop into prod for v1.114.0") | owner pushes tag | F199 PR 187 (crossings drawer), 188 (fundamental+technical screen, 3 credits), 189 (live price on card), 190 (pivot tabs, AlgorithmVersion 199.1.1) + PR 191 (F208 Slice B IME product price chat, switch IME_PRODUCT_PRICE_ENABLED off, line held). No migration. |
| 1.115.0 | 2026-12-15 | (see prod merge "Merge develop into prod for v1.115.0") | owner pushes tag | F199 PR 192 (admin full refresh + nightly re-reads daily trades), 193, 194, 197 (catalog/guide), 198 (BUG-156), 199/201/202 (scanner TA_*, ta.* fields, crossings), 204 (index gauges, TECHNICAL_INDEX_OVERVIEW_ENABLED off), 206 (ETF band groups) + PR 195/196 (F205 IME), 200 (F209 fund total assets), 203/205 (F204). No migration. After deploy: GRANT SELECT ON "TechnicalDailySnapshots" TO sapio_mcp_reader. |
| 1.116.0 | 2026-12-16 | (see prod merge "Merge develop into prod for v1.116.0") | owner pushes tag | PR 207 (F116 named-month sales growth, BUG-157) + PR 209/210/212/213 (F204 phase 4 chat screener expressions, CHAT_SCREENER_EXPRESSIONS_ENABLED off, no line) + PR 211 (BUG-158 derived adjustments, TechnicalBars__DerivedAdjustments off, no line) + package bump 10.0.13→10.0.16 / Microsoft.Bcl.Cryptography 10.0.16 (restore failed with NU1902/NU1903). No migration. |
| 1.117.0 | 2026-12-16 | (see prod merge "Merge develop into prod for v1.117.0") | owner pushes tag | v1.116.0 (tag pushed on f933df6f, deploy cancelled by owner) + PR 214 (F204 monthly sales growth + market expression, same switch CHAT_SCREENER_EXPRESSIONS_ENABLED off, no line). No migration. |
| 1.118.0 | 2026-12-16 | (see prod merge "Merge develop into prod for v1.118.0") | owner pushes tag | PR 215 (F210 screener table + paging of ten, migration Feature210ScreenResultSnapshots) + PR 216 (BUG-159) + PR 217 (BUG-160 Jalali report month) + PR 218/219 (BUG-158 dry-run fixes, TechnicalBars__DerivedAdjustments still off, no line). After deploy: owner re-runs «ساخت گزارش» for the derived-adjustment dry run. |
| 1.119.0 | 2026-12-16 | (see prod merge "Merge develop into prod for v1.119.0") | owner pushes tag | PR 220 (F204 routing words from live eval) + 221 (BUG-158 sparse days, switch off) + 222 (fund name «صندوق اهرم») + 223 (P/E/P/S sort) + 224 (period label + admin timing); F204 phase 4 Added line shipped because the owner turns CHAT_SCREENER_EXPRESSIONS_ENABLED on right after deploy. No migration. |
| 1.120.0 | 2026-12-16 | (see prod merge "Merge develop into prod for v1.120.0") | owner pushes tag | First cut b5791fcb never tagged; redone with PR 226 (F211 fund types list + total-assets comparison, FundCategories:ChatEnabled already on) and PR 228 («چی بپرسم؟» answers). No migration. |
| 1.121.0 | 2026-12-16 | (see prod merge "Merge develop into prod for v1.121.0") | owner pushes tag | PR 229 (symbol snapshot gauges, 3 credits) + 230 (chat screener live-test fixes) + 231 (funds topic not experimental) + 232 (BUG-164) + 233 (multi-symbol comparison card, SymbolSnapshot:ComparisonEnabled true in appsettings) + 234 (BUG-158 Fixed line, derived adjustments on). No migration. |
| 2.0.0 | 2026-12-16 | (see prod merge "Merge develop into prod for v2.0.0") | owner pushes tag | Milestone (owner's choice): same code as 1.121.0 (tag pushed on 55c9e58e, deploy stopped by owner); Persian milestone notes for technical analysis + market filter + funds. No migration. |
| 2.2.0 | 2026-12-16 | (see prod merge "Merge develop into prod for v2.2.0") | owner pushes tag | PR 241 (F163 technical view in company analysis) + PR 242–244 (F212 comparison wording, clickable names, market value, BUG-165/166) + PR 245 (F214 IME company products Slice A, switch IME_COMPANY_PRODUCTS_ENABLED off, line held). No migration. |
| 2.1.0 | 2026-12-16 | (see prod merge "Merge develop into prod for v2.1.0") | owner pushes tag | v2.0.0 (tag pushed on 38f31006, deploy failed in npm run build:telegram-image) + PR 235 (that fix) + PR 236–240 (F213 home page UI/UX, migration Feature213ConversationKind: adds Conversations.Kind/IsSubstantive and backfills them with one UPDATE). |
| 2.3.0 | 2026-12-17 | (see prod merge "Merge develop into prod for v2.3.0") | owner pushes tag | PR 246 (BUG-167 RSI oversold) + 247 (Telegram/Bale suggestion inline buttons; gateway image on Linode must be rebuilt) + 248–253. No migration. |
| 2.4.0 | 2026-12-17 | (see prod merge "Merge develop into prod for v2.4.0") | owner pushes tag | PR 254 (fund holders read the latest report). No migration. |
| 1.9.0 | 2026-11-11 | 8465aa9 | run 43041307287 success | full TahlilApp analysis text for Max; technical-analysis route; unavailable valuation topics refused without charge; price-unit and "Found metric data" fixes |
| 1.8.0 | 2026-11-11 | 6c960b1 | run 42917616701 success | TahlilApp comprehensive-analysis card (preview); Telegram /unlink and link-failure reasons |
| 1.7.0 | 2026-11-10 | 14dadae | run 42830596519 success | |
| 1.6.0 | 2026-11-09 | 48b8fd9 | run 42686015806 success | |
| 1.5.0 | 2026-11-09 | dfda6b9 | run 42631239073 success | |
| 1.4.0 | 2026-11-09 | bae1c5e | run 42615018199 success | user analytics dashboard, conditional CyclicalWaves valuation queries and P/S gauge, product-mix sales trend fix |
| 1.2.0 | 2026-11-07 | 4f34a2b | run 42397525865 success | balance sheet in symbol menu, Sapio name+link on copied/shared answers, lower server load (indexes), stock-screening null-threshold fix |
| 1.1.0 | 2026-11-07 | 0cdcd4c | success, run 42289387091 | monthly-sales summary cards, answer actions, analysis stages, market-column symbol menu, Persian number style, /releases page |
| 1.0.0 | 2026-11-06 | 9cf098c | success (as v1.3.6) | first stable; renumbered from v1.3.6 |
| 2.5.0 | 2026-12-17 | (see prod merge "Merge develop into prod for v2.5.0") | owner pushes tag | PR 256 (F188 hedge profiles, Changed line) + PR 255 (F215 Sapio chart C1, switch TechnicalChart__Audience Off, no line yet) + PR 257 (handoff docs). No migration. |
| 2.6.0 | 2026-12-18 | (see prod merge "Merge develop into prod for v2.6.0") | owner pushes tag | PR 259 (BUG-170 three green gauges) + PR 258 (F216 DPS phase 1 parsers, nothing runs yet, no line). No migration. |
