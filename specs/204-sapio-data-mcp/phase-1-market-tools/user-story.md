# User Story: Feature 204 Phase 1 — Market Data Tools and the private MCP pilot

## Feature Folder

`204-sapio-data-mcp/phase-1-market-tools`

## Layers / Area

Layers: backend | database | frontend | ops
Area: FinancialData | Scanner | Administration

## Priority

P1

## Complexity

L

## Depends On

None for the code (uses tables already on prod: `DailyInstrumentTrades`, `TradingInstruments`, `MarketCalendarDays`,
`PriceAdjustmentEvents`). F199 phase 0 B5 (adjusted bars) only changes §FR-7 later.

## References

- `specs/204-sapio-data-mcp/design-proposal.md` (Gate A approved 2026-12-11; §5, §6 market tools, §8, §9, §11, §15)
- `specs/199-technical-analysis/design-proposal.md` §4.4, §4.5, §13.1 (calendar, adjustment, versions)
- Data model: `FinancialIngestionDbContext` (`DailyInstrumentTradeRow`, `TradingInstrumentRow`, `MarketCalendarDayRow`,
  `PriceAdjustmentEventRow`, `OptionContractRow`)
- `src/backend/FinancialCopilot.API/Security/*` (admin policies), `RateLimitPolicies`
- MCP C# SDK `ModelContextProtocol.AspNetCore` 2.4.x (official)
- Answered decisions: OQ-508 … OQ-519

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As the owner of Sapio,
I want Sapio's own market data exposed as typed, deterministic Data Tools with a filter-expression screener, and a
private, token-protected MCP endpoint over them,
so that questions such as «حجم بیش از دو برابر میانگین ۲۰ روزه، دیروز بیش از ۱٪، امروز مثبت، ارزش بالای ۵ میلیارد ریال»
can be answered from our data, and Noavaran Amin can try Sapio through their own AI client in a pilot.

## Business Context

Pitch to Noavaran Amin (data vendor, owner's former company); competitor BourseView is reported to build an MCP. The
same tools become the scanner's and chat's expression conditions in later phases (3, 4).

## Scope

- Domain: Market Filter Expression (parser, type check, limits, evaluator, outcome true/false/unknown + reason).
- Application: Data Tools `screen_market`, `get_daily_bars`, `get_market_day`, `search_symbols`,
  `describe_filter_language`; as-of resolver; universe policy; ports.
- Infrastructure: EF read adapters (no tracking, command timeout); MCP client store and call audit (new
  `DataToolsDbContext`); the live EOD sync records the trading day in `MarketCalendarDays`.
- New host `FinancialCopilot.McpServer` (Streamable HTTP, stateless) with bearer-token auth, per-client limits, audit, kill
  switch; Dockerfile; compose service under profile `mcp` (not started by default).
- Admin API on the API host: create / list / revoke MCP clients; list calls.
- Admin tab «ابزارهای داده (MCP)» with sub-tabs «کلاینت‌ها» and «فراخوانی‌ها».
- Docs: `docs/sapio-data-tools-mcp.md` (operations, demo runbook, read-only DB role script).

## Out Of Scope

- Codal/Noavaran tools (phase 2), scanner contract (phase 3), chat (phase 4), intraday as-of, real/legal money, OAuth,
  `gold_etfs` universe (needs F199 B11 / F187 classification; `etfs` covers all fund units for now).

## Functional Requirements

1. **Expression grammar and limits** as design §5.1: `and/or/not` (also `&&`, `||`, `!`), comparison, `+ - * /`,
   unary minus, parentheses, postfix lag `[n]` on any primary, functions `avg sum min max std median (series, n)`,
   `count(condition, n)`, `abs(x)`. Numbers accept `5e9`, `5_000`, Persian/Arabic digits. Limits from config: length
   ≤ 1,000, ≤ 64 nodes, `n` 1…250, lag 0…250, total lookback ≤ 260 bars. Errors carry position and a fix hint.
2. **Fields** as design §5.2. `price`, `change`, `pct`, `percent` are rejected: "ambiguous: use close_pct (قیمت
   پایانی) or last_pct (آخرین قیمت)". Unknown identifiers list the valid fields.
3. **Types:** the root must be boolean; arithmetic on booleans or comparison of booleans is a parse error.
4. **Windows:** over the last n **market** trading days. A day without a bar for the instrument: `volume`, `value`,
   `trades` = 0, price fields unknown. A price window with more than 20% unknown bars is unknown; otherwise the function
   uses the known bars. Division by zero is unknown.
5. **As-of:** `asOf` optional (Gregorian `yyyy-MM-dd` or Jalali `1405/09/19`). Default = latest market day with stored
   EOD bars (at least a configured minimum count of rows, default 300). Response: `asOfTradingDate`, `asOfJalali`,
   `sessionState` (`pre_open | open | closed_pending_eod | closed_final`, Tehran time, Sat–Wed 09:00–12:30 session; a
   holiday is known only from the calendar), `asOfReason` in Persian and English.
6. **Market calendar:** trading days = `MarketCalendarDays` with `HasTrades` ∪ dates with ≥ the minimum rows in
   `DailyInstrumentTrades`. The live EOD sync upserts its date into `MarketCalendarDays` (idempotent).
7. **Adjustment:** when an expression compares price fields across more than one day, an instrument with a
   `PriceAdjustmentEvent` (ex-date, else source date) inside the span is `unknown` with reason
   `price_adjustment_in_window`. Volume/value windows across such an event are evaluated and the row carries
   `adjustmentInWindow: true`.
8. **Universe** (OQ-519): `shares` (default) = active instruments whose ISIN starts with `IRO` and ends with `0001`
   and that are not option contracts; `etfs` = ISIN starts with `IRT`; `all_traded` = every instrument with a bar on the
   as-of date. Optional `markets` (stored `MarketCode` values) filter. The response gives `universeCount`.
9. **screen_market output:** `matchedCount`, `evaluatedCount`, `excluded` (counts by reason), rows (symbol, name,
   insCode, close, close_pct, last_pct, volume, value and every distinct sub-expression value used), `sort`
   (expression, default `value`, `desc`), tie-break `value` desc then symbol, `limit` 1…100 (default 50), `offset`
   paging, `units.money = "IRR"`, `dataSources`, `computedInMs`, `expressionNormalized`.
10. **get_daily_bars:** symbol or insCode, from/to or last n (≤ 500), raw bars + adjustment events in the range (raw only
    until F199 B5), oldest first.
11. **get_market_day:** one date, universe, sort by value desc, paging ≤ 100.
12. **search_symbols:** text (symbol or name, Persian normalization as the chat catalog), ≤ 20 results, with ISIN kind,
    market code, active flag, last bar date.
13. **describe_filter_language:** fields, functions, limits, units, as-of rule, 5 examples incl. the owner's question;
    also an MCP resource `sapio://filter-language`.
14. **MCP endpoint** `/mcp` (Streamable HTTP, stateless): `Authorization: Bearer <token>`; 401 without/invalid/revoked/
    expired token; client's profile must be `noavaran-demo` or `internal-test`; tool list = the five tools.
15. **Limits per client** (OQ-518 defaults, stored per client): requests/min, tool calls/day (counted from the audit),
    concurrent requests; global host concurrency (config, default 8); over limit → HTTP 429 with `Retry-After`. Tool
    timeout 5 s (screen 8 s) → tool error `timeout`.
16. **Audit:** one `McpToolCalls` row per tool call (client, tool, argument summary ≤ 1,000 chars, duration, rows,
    outcome, error code); daily retention cleanup (90 days) in the MCP host.
17. **Kill switch:** `DataTools__Mcp__Enabled=false` → the host answers 503 on `/mcp` and logs once at startup.
18. **Admin API** (`DataAdmin` policy): `POST /api/v1/admin/data-tools/mcp-clients` (name, profile, expiryDays ≤ 365,
    limits) returns the token once; `GET …/mcp-clients`; `DELETE …/mcp-clients/{id}` revokes; `GET
    /api/v1/admin/data-tools/mcp-calls?clientId&tool&outcome&from&to&page`.
19. **Admin UI:** tab «ابزارهای داده (MCP)» in the admin nav, sub-tabs «کلاینت‌ها» (table, create dialog that shows the
    token once with copy, revoke with confirm) and «فراخوانی‌ها» (filters client/tool/outcome/date, paged table).

## Data / Schema

New `DataToolsDbContext` (shared `__EFMigrationsHistory` table, like the other contexts), migration `Feature204McpClients`:

- `McpClients`: `Id` (uuid PK), `Name` (text ≤ 100), `Profile` (text ≤ 40), `TokenHash` (bytea 32, unique),
  `TokenPrefix` (text 8, shown in admin), `CreatedAt`, `CreatedBy`, `ExpiresAt`, `RevokedAt?`, `RevokedBy?`,
  `RequestsPerMinute`, `CallsPerDay`, `MaxConcurrent`, `LastUsedAt?`.
- `McpToolCalls`: `Id` (bigint identity PK), `ClientId` (uuid, index with `CalledAt`), `Tool` (text ≤ 60),
  `ArgumentSummary` (text ≤ 1,000), `CalledAt`, `DurationMs`, `Rows?`, `Outcome` (text ≤ 20), `ErrorCode?` (≤ 60),
  `CorrelationId` (≤ 64). Index `CalledAt` for retention.

The API applies the migration at startup like the other contexts. Deviation (implementation): one
`FinancialIngestionDbContext` migration, `Feature204DailyTradesDateIndex`, adds index `IX_DailyInstrumentTrades_TradingDate`;
the screen reads one date range for the whole market and no index on the date alone existed.

## API (if any)

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| POST | `/mcp` | MCP JSON-RPC | MCP | McpServer host; bearer token |
| POST | `/api/v1/admin/data-tools/mcp-clients` | `{name, profile, expiryDays?, requestsPerMinute?, callsPerDay?, maxConcurrent?}` | client + `token` (once) | DataAdmin |
| GET | `/api/v1/admin/data-tools/mcp-clients` | — | clients (no token) | DataAdmin |
| DELETE | `/api/v1/admin/data-tools/mcp-clients/{id}` | — | 204 / 404 | DataAdmin, audited by log |
| GET | `/api/v1/admin/data-tools/mcp-calls` | filters + page | paged calls | DataAdmin |

## AI Query Path (if any)

None in phase 1 (chat comes in phase 4).

## UI (if any)

Admin tab only, RTL, compact with sub-tabs (owner rule 2026-12-08).

## Non-Functional Requirements

- Read path: `AsNoTracking`, command timeout 5 s, one query for the window (L+1 market days × universe).
- No SQL from the expression; AST only.
- MCP host: own connection pool (`Maximum Pool Size` from its connection string), optional separate read-only connection
  string `DataTools__Mcp__ReadConnectionString` for market reads.
- Logs: one structured line per tool call (client name, tool, outcome, ms, rows, correlation id); no token values ever.
- Metrics on meter `FinancialCopilot.DataTools`: `data_tools.calls` (tags tool, outcome; `throttled` is an outcome) and
  `data_tools.latency_ms`.

## Acceptance Criteria

- [x] AC-1 The owner's expression parses, normalizes to `volume > 2 * avg(volume, 20) and close_pct[1] > 1 and close_pct > 0 and value > 5000000000`, and evaluates correctly on a fixture (unit test with hand-computed set).
- [x] AC-2 Every screen/market response states `asOfTradingDate`, `asOfJalali`, `sessionState`, `asOfReason`, `units.money = IRR`.
- [x] AC-3 `price > 100` is rejected with the close/last hint; unknown fields list valid ones; limits are enforced with positions.
- [x] AC-4 An instrument with an adjustment event inside a cross-day price span is excluded as `price_adjustment_in_window`; a day-local expression is not affected.
- [x] AC-5 The same call on the same data returns identical ordered rows twice (integration).
- [x] AC-6 `/mcp` returns 401 without, with an unknown, revoked or expired token; 429 over the per-minute limit; 503 with the switch off; tools/list shows exactly the five tools (tests).
- [x] AC-7 Each tool call writes one audit row; token values are never logged or stored in plain text.
- [x] AC-8 Admin can create (token shown once), list, revoke clients and filter calls (API tests + Vitest).
- [ ] AC-9 Golden parity on prod (after release, owner-run via the demo runbook): as-of 2026-12-09 result vs iran-bourse-mcp's 37, differences listed.
- [x] AC-10 Architecture tests: Domain `MarketFilters` and Application `DataTools` reference no ASP.NET, EF or MCP SDK; only `FinancialCopilot.McpServer` references the MCP SDK.

## Implementation Notes (deviations from the plan, 2026-12-11)

- Field `mcap` is dropped from phase 1: the TSETMC daily feed stores 0 in `MarketValue` (design §5 note).
- Session state adds `non_trading_day` (Thursday/Friday or a holiday) beside the planned states.
- `sum(x, n)` is unknown if any day in the window is unknown; `avg/min/max/std/median` tolerate up to 20 % unknown days.
- Compose: service `mcp` has no compose profile; `ops/deploy/prod-deploy.sh` builds and starts it only when
  `DATA_TOOLS_MCP_ENABLED=true` (same pattern as `bale-gateway`). Published on `127.0.0.1:${MCP_PORT:-5075}`.
- The admin page lives in the data console (`/admin/data/mcp`, group «ابزارهای داده»), since the endpoints use the
  DataAdmin policy.
- AC-6 revoked/expired tokens are covered by the store test and the handler's code path; the HTTP test covers missing and
  unknown tokens. AC-8 is covered by the store test, the host test and Vitest; there is no separate API endpoint test.
- The MCP host tests found and fixed four defects before release: tool parameters were not bound from services, the
  JSON options had no type resolver, a Tehran-offset time was written to `timestamptz`, and tool refusals were not
  audited.

## Assumptions

- ISIN prefix rule for `shares`/`etfs` (FR-8) is a phase-1 approximation until F199 B11 classification; mismatches show in AC-9.
- Days before an instrument's listing count as zero-volume days in volume windows (same as halts); acceptable for v1.
- The read-only DB role is an ops step (script in the docs), verified on the server, not in CI.
- Daily call quota counts audit rows; if audit writing fails, the call still runs and the failure is logged (fail open
  for audit, bounded by the per-minute limiter).
