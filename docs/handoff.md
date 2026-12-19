# Agent Handoff — Sapio (financial-copilot)

Read this first when you are a fresh Claude Code session (or any agent) picking up work in this repository. It tells
you what the product is, where things live, how work and releases flow, what is in flight, and what your environment
cannot do. It links to the authoritative documents instead of repeating them; when this file and a linked document
disagree, the linked document wins and this file should be fixed.

- Snapshot date of sections 4 and 5: **2026-12-17 18:00 UTC**. Treat them as working notes: re-check `CHANGELOG.md`,
  `specs/bugs.md`, `specs/open-questions.md` and `git log` before acting on them.
- No secrets live here. Section 6 says where they are.
- Keep this file short. Update sections 4–5 when you finish something they list; put detail in specs, not here.

---

## 0. Rules you must follow (summary)

1. Reply to the owner (Kamran, «کامران») in the language he writes, which is almost always **Persian**. Code, file
   names, commit messages and new specs stay English. Full rule: `AGENTS.md` → "Agent Communication Language".
2. **No production code before approval.** New feature, change, bug fix or hotfix: discovery → `design-proposal.md`
   → **Gate A** (design) → `user-story.md` + `tasks.md` → **Gate B** (plan) → implement. The owner may approve both
   gates in one message only when he clearly says so. Existing spec files are not approval.
   Policy: `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`; summary in `CLAUDE.md`.
3. Never pick work yourself. Never decide an open question silently: add it to `specs/open-questions.md` and ask.
4. Read the rules in `.claude/rules/` before coding (Clean Architecture, DDD, Release It!, Pragmatic Programmer,
   spec-driven workflow). `.codex/rules/` mirrors them: change both or neither.
5. New AI capabilities go on the **V2** path only (`specs/POLICY-V1-FREEZE.md`).
6. Only `CHANGELOG.md` holds version numbers. Every user-visible change merged to `develop` adds a Persian,
   user-facing line under `## [Unreleased]` (unless its feature switch is still off — see section 3).
7. Never push, move or delete a `v*` tag yourself: a tag push deploys production (and is refused from cloud
   sessions anyway, see section 6).

---

## 1. Product

Sapio («ساپیو», sapioai.ir; repo/solution name "Financial Copilot", older docs "TahlilApp-AI") is an AI assistant for
the Tehran Stock Exchange / Iran Fara Bourse. Users ask Persian questions in chat; the backend routes them to
deterministic, data-backed answers (cards, tables, charts) and uses an LLM only to understand the question or for
grounded text.

Delivery surfaces:

| Surface | Where | Notes |
|---|---|---|
| Web app | `src/frontend` (React + TanStack Start, Vite) → https://sapioai.ir | `/chat`, `/m/*` mobile web, `/admin/*` admin, public guides `/guide`, `/options-guide`, `/hedge-guide`, `/funds-guide`, `/market-guide`, `/support`, `/releases` |
| Android app | `src/android` | Native shell (Feature 176 sessions) |
| Telegram bot | API side in `FinancialCopilot.API`/`Infrastructure`; transport in `src/backend/FinancialCopilot.TelegramGateway` | Bot `@financialcopilot_bot`; channel `@sapioai_ir` (membership gift); support `@SapioAI_Support`. Statement/gauge/answer cards are sent as PNG pictures. |
| TahlilApp | Partner app | Users launch Sapio from TahlilApp (`/launch`); plans Free / Plus / Pro / Max and credit top-ups are sold there (`docs/integrations/`). Analyses («تحلیل جامع») come from TahlilApp's CyclicalWaves source. |
| Public API | `POST /api/ai/v1/query` and others | `docs/api-design.md` |

Main capabilities (spec folder in brackets; `specs/README.md` is the index):

- Market data answers: price, P/E, P/S, EPS, monthly production/sales and trends, quarterly reports, balance sheet,
  cash flow, valuation gauges (P/E, P/S, equilibrium price) and the Noavaran/Codal alerts.
- Funds: monthly fund portfolios from Codal (`179-fund-portfolio-answers`), fund holders of a share (180), fund
  categories (187), fair-use limit for fund questions (185).
- Major shareholders from TSETMC, daily lists and changes (181, 182).
- All-green valuation: who buys shares whose three gauges are green (184), ranking of all-green shares (190).
- Options: contract analysis, screens, scenarios, option practice with virtual money (174), protective-put hedge
  optimizer «پوشش ریسک» with a separate CP-SAT solver service (`188-protective-put-planner`).
- Product guide and guide-grounded answer for unsupported questions (186), support channels (192), public guides
  crawlable by search/AI (193), askable question catalog «چه بپرسم؟» (183), free-form routing (189).
- Billing: credits per answer, subscription periods, holds/reservations (`docs/billing-and-credits-domain.md`).

---

## 2. Architecture and infrastructure

- Stack: .NET 10 / C#, PostgreSQL + EF Core, Redis, RabbitMQ, Clean Architecture modular monolith, Microsoft Agent
  Framework V2 for the AI path. Read `docs/architecture.md`, `docs/domain-glossary.md`, `docs/data-strategy.md`.
- Backend projects (`src/backend/FinancialCopilot.sln`): `API` (composition root, controllers, migrations run on start),
  `Application`, `Domain`, `Infrastructure`, `Billing` (bounded context), `Worker` (scheduled jobs/consumers),
  `TelegramGateway`, `HedgeSolver` + `HedgeSolver.Contracts`.
- Tests (`tests/`): `UnitTests`, `IntegrationTests` (need PostgreSQL), `ArchitectureTests` (dependency rules),
  `SolverOracleTests`, `Benchmarks`. Frontend: `vitest`, plus browser checks under `src/frontend/scripts/*.browser.mjs`.
- Decisions after 2026-11-09: `docs/adr/`.

### Hosts

| Host | Runs | Deployed by |
|---|---|---|
| Production server (Iran), compose dir `/opt/sapio/financial-copilot` | postgres, redis, rabbitmq, api, worker, frontend, hedge-solver (Caddy in front; `api.sapioai.ir`, `sapioai.ir`) | `v*` tag → `.github/workflows/deploy-prod.yml` → `ops/deploy/prod-deploy.sh`. Builds api/worker/frontend on the server, sets `IMAGE_TAG`, health-checks, rolls containers back (not the DB) on failure. hedge-solver is optional and never fails the deploy. |
| Linode host (outside Iran) | Telegram gateway (`/opt/financial-copilot-telegram-gateway`, state `/var/lib/financial-copilot/telegram-gateway` — never delete) | **Manually**, not by the tag deploy. Reached by the API at `https://tg-gw.sapioai.ir/` (Caddy, allow-listed to the prod IP). Procedure: `docs/deployment/deploy-develop-to-vps.md` → "Deploying TelegramGateway to Linode". |

Host addresses and SSH ports are in `docs/deployment/`. Deploy details: `docs/deployment/deploy-prod-ci.md`,
`docs/deployment/docker-compose.md`. SEO/crawler setup: `docs/deployment/seo-and-crawlers.md`.

### Data sources

| Source | What | Notes |
|---|---|---|
| Noavaran / NADPCO API | Statements, monthly reports, company master data | `docs/nadpco-*.md`, `docs/noavaran-*.md`. Monthly reports arrive mainly through Noavaran's **Telegram channel posts** (Feature 133/143); a missed post is not retried. |
| Codal (codal.ir) | Fund monthly portfolios (letter type 8), announcements | `179-.../changes/codal-fetch*`; daily schedule on Jalali days 5–25. |
| TSETMC | Prices, market watch, share counts, options, major shareholders (`cdn.tsetmc.com`) | `181-*`, `docs/stockmarketdb-*.md` |
| CyclicalWaves (TahlilApp) | Comprehensive analyses, P/S data | `docs/providers/cyclicalwaves-v2/`; per-capability source choice in ADR 0001 (`FinancialData:CapabilitySources`). |
| LLM providers | Question understanding, guide answers | `docs/ai-provider-switching.md` |
| IME (ime.co.ir) | Physical commodity trades per day (Feature 205; early preview of monthly sales) | `docs/ime-physical-trades.md`; reachable only from Iran. |

### Feature switches

Most features ship **off** and the owner turns them on in the production `.env` after his production check, then
`docker compose up -d api` (or `api worker`). `docker-compose.yml` maps `.env` names (e.g. `PRODUCT_GUIDE_ENABLED`) to
config keys (`ProductGuide__Enabled`); `.env.example` lists them. Last known production state (verify before relying):

| Switch | State | Waiting for |
|---|---|---|
| `OptionAnalytics__HedgeEnabled` (F188 hedge) | on since v1.70.0 | — |
| `ProductGuide__Enabled` (F186 guide answer) | on | — |
| `TELEGRAM_REQUIRED_CHANNEL_ID=@sapioai_ir`, `Telegram__Gateway__Enabled=true` | set | — |
| `GreenValueBuyers__FundsEnabled` / `__MajorHoldersEnabled` (F184) | off at release | owner's AC-11 production check |
| `GreenValuationRanking__Enabled` (F190) | off; CHANGELOG line held | owner's AC-10 check |
| `FUND_FAIR_USE_MODE` (F185) | `Off` | 7 days `Shadow`, then `Enforced` + CHANGELOG line |
| `FundCategories__ClassificationEnabled` / `__ChatEnabled` (F187) | off | owner's dry run on `/admin/fund-portfolio` |
| `OptionAnswers__UnderlyingsListEnabled` (F188 part A) | off at release | owner |
| `SEMANTIC_INTENT_MODE` / `OPTION_ANSWERS_SELECTION_ENABLED` (F196, branch `feature/196-option-decision-support` only) | `Off` / `false`; not on `develop` | staging test (`specs/196-option-decision-support/staging-checklist.md`) + owner's approval; layer doc `docs/ai-semantic-intent-layer.md` |
| `FRONT_DOOR_EVAL_ENABLED` (F217 phase 0 offline eval endpoint, admin only; production chat never uses it) | `false` | owner turns it on only for an eval run, saves the report, turns it off + `docker compose up -d api`; cost cap per run `FRONT_DOOR_EVAL_MAX_COST_USD` (default 3; 2 for the Holdout run, OQ-653); `docs/ai-semantic-intent-layer.md` |
| `HELP_ASSISTANT_TELEGRAM_SUPPORT_ENABLED` (API) + `TELEGRAM_SUPPORT_ENABLED` (Linode gateway) (F197 Telegram support assistant) | off; no CHANGELOG line | owner: Business Mode + Chatbots on `@SapioAI_Support`, then checks A-1…A-4 (`docs/deployment/deploy-develop-to-vps.md`) |
| `AI_MODEL_ROUTE_PROVIDER` (F195: OpenAI models via `OpenAI` or `Arvan`) | `OpenAI` | owner sets `ARVAN_AI_API_KEY`, then `Arvan` + `docker compose up -d api worker`; startup log line "AI model route" shows the route |
| `AI_MODEL_ROUTE_FALLBACK_ENABLED` (F195 change claude-chat-fallback: one paid call on Arvan's Claude-Haiku-5.5 when OpenAI fails) | `false` | owner sets `true` + `docker compose up -d api worker`; "AI model route" log shows "fallback"; count with `grep -c "used Arvan/"` |
| `TELEGRAM_MINI_APP_ENABLED` + `TELEGRAM_MINI_APP_BOT_ID=8405781191` (F200 Telegram Mini App) | on since 2026-12-11 (owner checked sign-in in Telegram); CHANGELOG Added line in [Unreleased] | — |
| `BALE_GATEWAY_ENABLED`, `BALE_ENABLED`, `BALE_MINI_APP_ENABLED` (F202 Sapio on Bale, `@SapioBot`) | on since 2026-12-12 (owner's checks passed); CHANGELOG Added line in [Unreleased] | — (`docs/deployment/bale.md`) |
| `IME_TRADES_ENABLED`, `IME_TRADES_BACKFILL_ENABLED` (F205 Slice A, IME trades ingestion) | `false`; no CHANGELOG line (admin only) | owner: one admin import from prod, then on + backfill + producer mapping (`docs/ime-physical-trades.md`) |
| `TechnicalBars__Enabled`, `TechnicalSnapshots__Enabled` (F199 nightly adjusted bars and snapshots) | bars on since 2026-12-14; snapshots: verify | — (`docs/technical-analysis.md`) |
| `TECHNICAL_OVERVIEW_ENABLED`, `TECHNICAL_SCREENER_ENABLED`, `TECHNICAL_RADAR_ENABLED`, `TECHNICAL_INDEX_OVERVIEW_ENABLED` (F199 phase 1 overview card, screens + `TA_*` ready filters, radar, index cards) | `false`; no CHANGELOG lines | snapshots + 60-day history run, A7 TradingView comparison, OQ-491 legal check (`docs/technical-analysis.md`) |
| `DATA_TOOLS_MCP_ENABLED` (F204 private MCP host, service `mcp`) | `false`; no CHANGELOG line | owner: read-only role, `.env`, token in «ابزارهای داده (MCP)», golden check AC-9 (`docs/sapio-data-tools-mcp.md`) |

Rule: a feature whose switch is off gets **no** CHANGELOG line; add the line in the release after the owner turns it
on.

---

## 3. Workflow and release

### Specs

- One folder per feature: `specs/NNN-<name>/` with `design-proposal.md` (carries `Status:`), `user-story.md`,
  `tasks.md` (its `Status:` line records Gate B). Changes and bug fixes to a feature:
  `specs/NNN-<name>/changes/<kebab-name>/`. Templates: `specs/_template/`. Highest feature number today: 201.
- Gates: A = design, B = implementation plan. The owner approves with a decision card or a message; write
  "Approved by Kamran on <date>" in the `Status:` line. **Gate C** is used informally for data repairs: the owner
  reviews a production dry-run result before the real run.
- Numbers: `BUG-NNN` in `specs/bugs.md`, `OQ-NNN` in `specs/open-questions.md`. Parallel threads keep colliding on
  these (BUG-120→121, OQ-401..405→413..417, OQ-438/439→441/442, …). Take the next free number from **current
  `origin/develop`** right before you merge, and renumber at merge if someone took yours. Last used on 2026-12-08:
  BUG-130, OQ-444 (BUG-131 is provisionally reserved for late monthly reports).
- Out-of-scope ideas → `specs/backlog.md`. Known test failures → `specs/test-baseline.md` ("green" = nothing new).

### Branches and PRs

- `develop` = integration branch; `prod` = what may be tagged. Work on a `claude/...` branch, open a PR into
  `develop`. The owner gave **standing permission** to merge PRs into `develop` and to merge `develop` into `prod`
  for releases; auto mode sometimes refuses the merge API anyway — then ask on a decision card. For some features
  the owner prefers to merge himself; follow what he says in the thread.
- Amend/force-push is refused in cloud sessions: fix with a follow-up commit, or start a new branch name.
- After a full test run, **never `git add -A`**: integration tests rewrite `specs/141-*/evaluation/artifacts/*.json`
  and GitGuardian flags their hashed ids. Add explicit paths.

### Release (policy: `docs/release/release-process.md`; procedure: `.claude/skills/cut-release/SKILL.md`, agent `.claude/agents/release-manager.md`)

1. Move `[Unreleased]` lines under `## [X.Y.Z] - <date>`; Persian, user-facing lines only.
2. Number: a normal `develop` → `prod` release bumps **MINOR even when it holds only fixes** (owner rule
   2026-12-07). PATCH only for a hotfix cut from `prod`. MAJOR only for breaking changes.
3. Update the compare links at the bottom of `CHANGELOG.md` (`[Unreleased]: …compare/vX.Y.Z...develop` and a new
   `[X.Y.Z]: …compare/vPREV...vX.Y.Z`). Run `bash ops/release/check-release-version.sh vX.Y.Z CHANGELOG.md` and
   `npx vitest run src/lib/release-notes` in `src/frontend`. Commit `chore(release): vX.Y.Z` on `develop`.
4. Merge `develop` into `prod` (from the cloud: `git merge-tree --write-tree` + `git commit-tree`, then push).
   Conflicts in `CHANGELOG.md` / `release-history.md` resolve to develop's version (superset).
5. Give the owner the exact tag commands with the **full prod commit sha** (never `origin/prod`, which moves when
   another thread releases):
   `git tag -a vX.Y.Z -m "vX.Y.Z: <summary>" <full-sha>` and `git push origin vX.Y.Z`.
6. Record the release in `.claude/agent-memory/release-manager/` (`MEMORY.md`, `release-history.md`).
7. Say in the reply whether the release has a migration (the deploy takes **no DB backup**; the owner acknowledges
   migrations), a Telegram gateway change (needs the manual Linode deploy), `.env` changes, or a hedge-solver change.

Watch for:
- A PR merged right after another thread's release commit can put its CHANGELOG line under the just-released
  version (happened at v1.72.0). Check the diff of `CHANGELOG.md` before every release commit.
- Other threads release the same day. Fetch `origin/develop` and `origin/prod` right before each step.
- Hotfix: branch from `prod`, PATCH number, then bring the fix back to `develop` (cherry-pick or a prod→develop PR).
- A number is never reused once tagged. An untagged number may be reused only when the owner says so.

---

## 4. Current state (2026-12-17 ~18:00 UTC)

### 4.1 Releases (done)

- **Production: v2.4.0** on `prod` `9e0d23ff38394de8161204edebc8a7d8a42e9c01` (PR 254, BUG-169 fund holders judged by
  each fund's newest report). Before it, **v2.3.0** on `1ef33069da042105eb38cec59a3c7fe4d33b8afc` (PR 246–253). Both tags
  are on origin (owner pushed them). The Telegram gateway image on Linode was rebuilt for 2.3.0.
- The next release is **v2.5.0** (MINOR). Check `git ls-remote --tags origin` before numbering.

### 4.2 On `develop`, not released

- **PR 256** (F188 hedge answer: three profiles «حداکثر محافظت / متعادل / کم‌هزینه», time value, implied volatility,
  «بسیار بالا» above 60 % yearly cost, longer-expiry hint; OQ-617..621). CHANGELOG `### Changed` line is already under
  `[Unreleased]`. No migration, payload stays v2 (fields added). Advisor review docs: project files
  `options-hedging/advisor-review-2026-12-17/`.
  - **Remaining:** phase 0, exact replay of the اهرم case. Waits on the owner sending either the stored answer payload or
    book-probe / `export-snapshot.sql` output for 1405/09/25 (2026-12-16). Only طهرم۱۰۴۵ figures in the current test are
    real. Thread: "Review hedging engine advisor proposal".

### 4.3 Open pull requests

- **PR 255** `claude/project-thread-6gvr4a`: F215 Sapio chart phase C1 (KLineChart, Sapio's own TS indicators with golden
  parity test, routes `/chart/$symbol` and `/m/chart/$symbol`, API `charts/status` + `charts/bars`). Switch
  `TechnicalChart__Audience` (env `TECHNICAL_CHART_AUDIENCE`) defaults **Off**; no migration. Gates A and B (C1) approved.
  Spec: `specs/215-technical-chart/` (phase plan in `phase-c1-chart/`).
  - **Remaining:** owner review + merge (conflicts were fixed), release, set audience **Admins**, check acceptance in web
    and in the real Telegram and Bale Mini Apps, then **All** + CHANGELOG Added line + guide section (task 5.3).
  - Later phases, each needs its own Gate B: **C2** drawings + saved chart layouts (own `ChartLayout` JSON, not library
    state), **C3** support/resistance and channels, **C4** patterns. Only D/W/M bars (no intraday data stored).

### 4.4 In progress

- **F216 DPS from Codal** (`specs/216-codal-dividend-per-share/`, branch `claude/project-thread-4gf1g8`, Codal ن-۵۲
  letters): Gate A approved 15:56 UTC; **Gate B approved for phases 1–3 at 17:58 UTC**; implementation was just starting.
  Phase 4 (chat/credits, OQ-614) needs its own plan and Gate B.
  - Needs from the owner (OQ-607): Codal `Total` counts for 1404/1405 with `Childs=true/false`, and sample letter HTML
    (شپدیس 1405/06/31, an amendment, one ~1398, one ~1395). Codal returned 429 + CAPTCHA to the owner's built-in browser
    on 2026-12-17; do not retry from there. Reference golden: شپدیس 1405/06/31 DPS 1400, EPS 1468.
  - Use `CompanyResolverService.ResolveAsync`, not `ResolveBySymbolAsync` (falls back to name match). The Codal client's
    pace gate is static per process.
  - Thread: "Plan automatic DPS fetch from Codal".

### 4.5 Waiting on the owner (do not do these for him; remind when relevant)

| Thread | Waiting for |
|---|---|
| Fix email verification not arriving | PR 253 shipped in 2.3.0. Owner: remove duplicate Gmail SMTP keys in prod `.env`; send the other user's screenshot / device for the «disabled email field» report. |
| Plan wider use of IME data (F205) | Owner confirms the Slice A product card numbers; then Slice B starts. PR 252 (سلف fix) shipped in 2.3.0. |
| افزودن تحلیل تکنیکال به «X را تحلیل کن» | PR 241 shipped in 2.2.0. Owner sets `GROUNDED_ANALYSIS_TECHNICAL_ENABLED=true`; then check one شاراک analysis end to end and add the CHANGELOG Added line. |
| Redesign sales growth screener table | PR 224 (timings in admin log, «مرداد ۷۸۴» fix) shipped in v1.119.0. Owner asks «سهم‌های با P/E زیر ۸» a few times; with the real timings, design the daily cache and get its own approval. |
| Hedge phase 0 / chart C1 / DPS | See 4.2–4.4. |

- Older owner actions from the 2026-12-08 snapshot (BUG-126 repair run, BUG-127 Codal fetch, F193 Search Console,
  F184/F185/F187/F190 switch checks, BUG-119 credit-hold repair) were not re-verified; ask before assuming either way.
- Not approved, owner decides when: later options phases (collar, conversion, fund hedging); late monthly reports
  reconciler (proposal in project files `late-monthly-reports/`); F204 MCP phases 3–4 (planned together with F199
  phase 1).
- `specs/open-questions.md` holds the open decisions; never decide them silently. `specs/bugs.md` holds open defects.

### 4.6 How releases are done here (summary of section 3)

1. Gate A (design) → Gate B (plan) → implement. One gate never approves the next.
2. Each user-visible change on `develop` adds a Persian, user-facing line under `[Unreleased]` (held back while its
   switch is off).
3. A normal release from `develop` bumps **MINOR** even if it holds only fixes; PATCH only for hotfixes cut from `prod`.
4. Release commit `chore(release): vX.Y.Z` on develop: CHANGELOG section + both compare links at the end
   (`[Unreleased]: …compare/vX.Y.Z...develop`, `[X.Y.Z]: …compare/vPREV...vX.Y.Z`); run
   `bash ops/release/check-release-version.sh vX.Y.Z CHANGELOG.md`. Then merge develop into `prod`.
5. Give the owner the tag commands with the **full prod commit sha**, never `origin/prod`:
   `git tag -a vX.Y.Z <sha> -m "vX.Y.Z"` and `git push origin vX.Y.Z`. He pushes it; the tag deploys production.
6. If a PR merges right after another thread's release commit, check its CHANGELOG line did not land under the released
   version.

---

## 5. Known debt and risks

- **No DB backup before deploy**; migrations run on API start and are not rolled back.
- **Production container logs are lost when a container is recreated** (every deploy, every `up -d`). Capture logs
  or correlation ids before recreating; prefer database evidence for incidents.
- Telegram gateway is outside the tag deploy; it can drift from `prod`. Last deployed gateway image: v2.3.0
  (2026-12-17). Any `TelegramGateway` change needs the manual Linode deploy before its CHANGELOG line ships.
- Monthly reports: no market-wide catch-up; `MonthlyReports.PublishedAt` is null everywhere, so alerts cannot tell a
  late report from a new one (see section 4).
- Major shareholders: history backfill fills only days before the oldest list, not a missing day in between.
- Credits: some Free accounts had wallet/period drift (BUG-118/119); the drift's original source is not proven.
- OpenAI refuses ~45 % of calls from the prod IP (403 `unsupported_country_region_territory`, BUG-136). Feature 195
  routes the OpenAI models to ArvanCloud (`AI_MODEL_ROUTE_PROVIDER=Arvan`) with one fallback call to the other provider
  (off unless `AI_MODEL_ROUTE_FALLBACK_ENABLED=true`); Arvan serves both models with Claude-Haiku-5.5 over
  `/chat/completions` (change claude-chat-fallback); web-search analysis never leaves OpenAI.
- Hedge solver: a few deep option books (e.g. اهرم, فزر) hit the 2 s cap; accepted by the owner.
- Test baseline (2026-12-17: about 4 unit failures on clean `develop`): 2 `Feature141DeveloperUatAuthorizationTests` fail; in cloud containers about 37 integration tests,
  `TelegramAssistantResponseRenderer089Tests` (2) fail on clean `develop` and `FundPortfolioAdminEndpointTests` flap;
  frontend has 37 known type errors and known vitest failures (`markdown-message`, `monthly-product-trend-chart`,
  `fa-terminology`). Frontend `npm run lint` hangs if `dist-telegram-image` exists; delete it or lint changed files.
  Compare against a clean worktree of your base commit before calling a failure new.
- Old `docker-compose.yml.bak*` files and stray files in the repo root; V1 AI path frozen but still present.
- `prod` and `develop` differ by release bookkeeping; always diff before merging.

---

## 6. Access and environment limits

| Need | How | Limits |
|---|---|---|
| .NET build/tests in a cloud container | `apt-get update && apt-get install -y dotnet-sdk-10.0 postgresql`; run Postgres on a free port; set `FINANCIAL_COPILOT_TEST_POSTGRES_CONNECTION_STRING`; endpoint tests need `Authentication__Smtp__UserName=""` (or a dummy SMTP password) | `dot.net` downloads and NuGet from docker builds may be blocked; if setup fails, run builds via Remote Control on the owner's PC in a temporary git worktree. |
| Production reads (admin pages, API) | Owner's Chrome profile **«Browser 1»** (Claude in Chrome) is signed in to `sapioai.ir/admin`; API token in sessionStorage `financial_copilot_access_token` | Read-only GETs only. The desktop app's built-in browser is **not** signed in. The cloud container cannot reach `sapioai.ir` reliably. |
| Production DB / server | Remote Control on the owner's Windows PC (`C:\Source\financial-copilot`), SSH to the prod host, `psql` inside `BEGIN READ ONLY` | The auto-mode classifier blocks prod SSH unless the owner allows it in the thread. Never write to prod without his explicit go-ahead. |
| Telegram gateway deploy | Remote Control on the owner's PC, SSH key to the Linode host; build the image there from the GitHub archive of the prod commit, retag, recreate only the gateway | Cloud and the Cowork VM cannot reach the SSH port. |
| Codal, TSETMC CDN, Fipiran | Owner's Chrome or Remote Control on Windows | Unreachable from the cloud container and the device VM. |
| Tags / GitHub releases | Owner pushes them | `git push` of a tag and the tag/release API return 403 from cloud sessions, even with permission. |

Secrets: production `.env` on the prod server (backups `*.bak-<date>` beside it), gateway `.env` on the Linode host,
deploy SSH keys in the GitHub `production` environment. The repository is **public**: never commit secrets, user data
or `.env` values, and never print them in Actions logs.

---

## 7. Where else to look

| Topic | File |
|---|---|
| Agent primer, rules list | `CLAUDE.md`, `AGENTS.md`, `.claude/rules/`, `.claude/docs/ddd/` |
| Feature index | `specs/README.md`, `specs/implementation-checklist.md` (history only) |
| Lifecycle | `specs/FEATURE_DEVELOPMENT_WORKFLOW.md` |
| Releases | `CHANGELOG.md`, `docs/release/release-process.md`, `.claude/agent-memory/release-manager/` |
| Deploy and ops | `docs/deployment/`, `ops/`, `docs/help/` (DB migration, backup/restore) |
| Domain language | `docs/domain-glossary.md`, `docs/ui-copy-glossary-fa.md` |
| AI path | `AGENTS.md` (tools, intents), `docs/ai-*.md`, `specs/POLICY-V1-FREEZE.md` |
