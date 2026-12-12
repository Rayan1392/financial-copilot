# Tasks: Feature 204 Phase 1 — Market Data Tools and the private MCP pilot

Status: Gate B: Approved by Kamran on 2026-12-11

Gate B recorded from the owner's message of 2026-12-11 22:30 UTC in the project thread («با گیت B هم موافقم ادامه بده
پیشنهادات تو رو قبول دارم»), right after Gate A. It covers this phase only; phases 2–4 get their own Gate B.

## Feature Folder

`204-sapio-data-mcp/phase-1-market-tools`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done (none required for code).
- [x] Read `user-story.md`, the design, and the references.
- [x] No open question blocks this spec (OQ-508 … OQ-519 answered).

## Implementation Tasks

### 1. Domain — Market Filter Expression

- [x] 1.1 `Domain/Financial/MarketFilters`: tokens, lexer (Persian digits, `5e9`, `_`), Pratt/recursive parser, AST, normalized printer.
- [x] 1.2 Type check (bool/number), fields, functions, ambiguous names, limits (`FilterLanguageLimits`), errors with position.
- [x] 1.3 Lookback analysis (max bars needed) and cross-day price-span detection.
- [x] 1.4 Evaluator over `IInstrumentBarSeries` (market-day aligned arrays) → `FilterOutcome` (Match/NoMatch/Unknown + reason) and sub-expression values for explain-why.

### 2. Application — Data Tools

- [x] 2.1 Ports: one `IMarketDataReader` (calendar, instruments, bars, adjustments, last bar dates) instead of four; same reads.
- [x] 2.2 `MarketAsOfResolver` (default date, Jalali, session state, reason) with `TimeProvider`.
- [x] 2.3 `MarketUniversePolicy` (shares/etfs/all_traded, markets).
- [x] 2.4 Use cases: `ScreenMarket`, `GetDailyBars`, `GetMarketDay`, `SearchSymbols`, `DescribeFilterLanguage`; request/response records; `DataToolsOptions`.
- [x] 2.5 `DataToolCatalog` (names, descriptions, data-source class) — single owner of tool names.

### 3. Infrastructure

- [x] 3.1 EF read adapters over `FinancialIngestionDbContext` (no tracking, command timeout).
- [x] 3.2 Live EOD sync upserts `MarketCalendarDays` for its date.
- [x] 3.3 `DataToolsDbContext` + migration `Feature204McpClients` + design-time factory + API startup migration.
- [x] 3.4 `IMcpClientStore` (create with hashed token, find by hash, revoke, list, touch), `IMcpCallAudit` (write, list, count today, retention purge).
- [x] 3.5 `AddSapioDataTools()` + `AddSapioDataToolsDatabases(read, write)` used by API and McpServer.

### 4. McpServer host

- [x] 4.1 Project `FinancialCopilot.McpServer` (net10.0, `ModelContextProtocol.AspNetCore` 2.4.x), added to the solution.
- [x] 4.2 Bearer auth handler (hash lookup, revoked/expired, profile check), per-client rate limiter (minute window + concurrency), global concurrency, daily quota.
- [x] 4.3 Tools mapped from the Application use cases; per-tool timeout; audit + metrics + structured log; resource `sapio://filter-language`.
- [x] 4.4 Kill switch, `/health/live` and `/health/ready` (DB), retention worker.
- [x] 4.5 `docker/mcp.Dockerfile`, compose service `mcp` (started by prod-deploy.sh only when `DATA_TOOLS_MCP_ENABLED=true`, loopback port, env), `.env` keys documented.

### 5. Admin

- [x] 5.1 `AdminDataToolsController` (clients, calls).
- [x] 5.2 Frontend tab «ابزارهای داده (MCP)» with sub-tabs, API client, Vitest.

### 6. Docs

- [x] 6.1 `docs/sapio-data-tools-mcp.md`: architecture, tools, expression reference, switches, read-only role SQL, demo runbook (create token, connect Claude Desktop/Claude Code, golden question).
- [x] 6.2 `specs/README.md` entry; `docs/handoff.md` §4 line.

## Tests

- [x] Unit: lexer/parser/type check/limits/errors; evaluator (windows, lag, missing days, unknown, division by zero); cross-day span; as-of resolver per session state; universe policy; owner's example on a fixture.
- [x] Integration (PostgreSQL): screen reads only L+1 days and is deterministic; calendar union; client store (hash, revoke, expiry); audit count.
- [x] McpServer: in-process TestServer tests for 401/429/503, tools/list, a screen call (raw MCP JSON-RPC over HTTP).
- [x] Architecture tests (AC-10).
- [x] Frontend (Vitest): tab renders, create shows token once, revoke, call filters.

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md` (and the known cloud-only failures).
- [x] `dotnet ef migrations has-pending-model-changes` reports none for `DataToolsDbContext` and `FinancialIngestionDbContext`.
- [x] In `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no error.
- [x] Acceptance criteria checked. AC-9 run on prod 2026-12-12 (as-of 2026-12-09): Sapio 49, iran-bourse-mcp 37,
  33 common; differences explained by the avg window (today included then), universe (OL market, iran-bourse's
  630-instrument universe) and Arabic ي/ك in symbols. No data or adjustment difference.

## Post-release fixes (2026-12-12)

- [x] Owner decision (card): window statistics avg/sum/min/max/std/median(x, n) cover the n trading days BEFORE the
  evaluated day; count(condition, n) still includes it. Lookback of the golden expression is 21 bars.
- [x] Symbols and names returned with Persian ی/ک (`DataToolText.PersianLetters`).
- [x] `asOf.tradingDateFinal`; `asOf.sessionState` documented as today's session at call time.
- Known: open/high/low are null on stored rows 2026-06-01..2026-11-23 until F199 PR 140's fillMissingOhlc backfill runs.
- Prod setup note: use a hex-only password in DATA_TOOLS_MCP_READ_CONNECTION_STRING (`$`/`%` broke parsing).
- [x] Docs updated.
- [x] No CHANGELOG line (admin/ops only, switch off) unless the owner asks.
- [x] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`.
