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

- [ ] 1.1 `Domain/Financial/MarketFilters`: tokens, lexer (Persian digits, `5e9`, `_`), Pratt/recursive parser, AST, normalized printer.
- [ ] 1.2 Type check (bool/number), fields, functions, ambiguous names, limits (`FilterLanguageLimits`), errors with position.
- [ ] 1.3 Lookback analysis (max bars needed) and cross-day price-span detection.
- [ ] 1.4 Evaluator over `IInstrumentBarSeries` (market-day aligned arrays) → `FilterOutcome` (Match/NoMatch/Unknown + reason) and sub-expression values for explain-why.

### 2. Application — Data Tools

- [ ] 2.1 Ports: `IMarketBarWindowReader`, `IMarketCalendarReader`, `IInstrumentDirectoryReader`, `IPriceAdjustmentSpanReader`.
- [ ] 2.2 `MarketAsOfResolver` (default date, Jalali, session state, reason) with `TimeProvider`.
- [ ] 2.3 `MarketUniversePolicy` (shares/etfs/all_traded, markets).
- [ ] 2.4 Use cases: `ScreenMarket`, `GetDailyBars`, `GetMarketDay`, `SearchSymbols`, `DescribeFilterLanguage`; request/response records; `DataToolsOptions`.
- [ ] 2.5 `DataToolCatalog` (names, descriptions, data-source class) — single owner of tool names.

### 3. Infrastructure

- [ ] 3.1 EF read adapters over `FinancialIngestionDbContext` (no tracking, command timeout).
- [ ] 3.2 Live EOD sync upserts `MarketCalendarDays` for its date.
- [ ] 3.3 `DataToolsDbContext` + migration `Feature204McpClients` + design-time factory + API startup migration.
- [ ] 3.4 `IMcpClientStore` (create with hashed token, find by hash, revoke, list, touch), `IMcpCallAudit` (write, list, count today, retention purge).
- [ ] 3.5 `AddSapioDataTools(configuration, readConnectionString?)` registration used by API and McpServer.

### 4. McpServer host

- [ ] 4.1 Project `FinancialCopilot.McpServer` (net10.0, `ModelContextProtocol.AspNetCore` 2.4.x), added to the solution.
- [ ] 4.2 Bearer auth handler (hash lookup, revoked/expired, profile check), per-client rate limiter (minute window + concurrency), global concurrency, daily quota.
- [ ] 4.3 Tools mapped from the Application use cases; per-tool timeout; audit + metrics + structured log; resource `sapio://filter-language`.
- [ ] 4.4 Kill switch, `/health/live` and `/health/ready` (DB), retention worker.
- [ ] 4.5 `docker/mcp.Dockerfile`, compose service `mcp` (profile `mcp`, internal port, env), `.env` keys documented.

### 5. Admin

- [ ] 5.1 `AdminDataToolsController` (clients, calls).
- [ ] 5.2 Frontend tab «ابزارهای داده (MCP)» with sub-tabs, API client, Vitest.

### 6. Docs

- [ ] 6.1 `docs/sapio-data-tools-mcp.md`: architecture, tools, expression reference, switches, read-only role SQL, demo runbook (create token, connect Claude Desktop/Claude Code, golden question).
- [ ] 6.2 `specs/README.md` entry; `docs/handoff.md` §4 line.

## Tests

- [ ] Unit: lexer/parser/type check/limits/errors; evaluator (windows, lag, missing days, unknown, division by zero); cross-day span; as-of resolver per session state; universe policy; owner's example on a fixture.
- [ ] Integration (PostgreSQL): screen reads only L+1 days and is deterministic; calendar union; client store (hash, revoke, expiry); audit count.
- [ ] McpServer: in-process `WebApplicationFactory` tests for 401/429/503, tools/list, a screen call through the MCP client SDK.
- [ ] Architecture tests (AC-10).
- [ ] Frontend (Vitest): tab renders, create shows token once, revoke, call filters.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md` (and the known cloud-only failures).
- [ ] `dotnet ef migrations has-pending-model-changes` reports none for `DataToolsDbContext` and `FinancialIngestionDbContext`.
- [ ] In `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no error.
- [ ] Acceptance criteria checked (AC-9 after release, by the owner).
- [ ] Docs updated.
- [ ] No CHANGELOG line (admin/ops only, switch off) unless the owner asks.
- [ ] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`.
