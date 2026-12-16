# Sapio Data Tools and the private MCP server (Feature 204, phase 1)

Spec: `specs/204-sapio-data-mcp/` (design-proposal.md, phase-1-market-tools/). Status: phase 1 built, switch off.

## What it is

One set of read-only **Data Tools** over Sapio's own stored data, with two faces:

- **External face (phase 1):** a separate process, `FinancialCopilot.McpServer`, that speaks MCP (Streamable HTTP,
  stateless) at `/mcp` to named, token-holding clients. It is a **private pilot** for Noavaran Amin: Noavaran data is
  licensed, so nothing here is public and no client outside the pilot gets a token.
- **Internal face (phase 4):** the chat uses the same use cases. Not wired yet.

The MCP SDK (`ModelContextProtocol.AspNetCore` 2.4.1) is referenced by the host project only (architecture test
`DataTools204ArchitectureTests`).

```
Domain/Financial/MarketFilters      Market Filter Expression: lexer, parser, type check, limits, evaluator
Application/DataTools               ports, as-of resolver, universe policy, the five tools, MCP client use cases
Infrastructure/DataTools            EF market reader (FinancialIngestionDbContext, no tracking, 5 s commands),
                                    DataToolsDbContext (McpClients, McpToolCalls), stores, DI
API  Controllers/AdminDataToolsController   api/v1/admin/data-tools (DataAdmin)
McpServer                           host: bearer auth, limits, quota, audit, kill switch, tools, resource
```

## Tools (phase 1, all read-only)

| Tool | Does |
|---|---|
| `screen_market` | Market Filter Expression over the universe on one trading day; rows with explain values |
| `get_daily_bars` | One symbol's daily bars (≤ 500) and adjustment events in the range |
| `get_market_day` | The whole universe on one day (paged) |
| `search_symbols` | Symbol / name / InsCode lookup |
| `describe_filter_language` | Fields, functions, limits, units and examples (also resource `sapio://filter-language`) |

Every market answer carries `asOf` (trading date, Jalali, session state, reason in English and Persian) and
`units.money = IRR`. Money is in **rials**.

## Tools (phase 2, Codal / Noavaran, data class `licensed-noavaran`)

Each wraps the chat card of the same question, so the numbers equal Sapio's chat answer. The answer envelope is
`{ error, source, dataSourceClass, moneyUnit, data, suggestions }`; `data` is the chat card payload. Mind `moneyUnit`:
shareholder cards are in **tomans (IRT)**, fund cards and fund lists in **rials (IRR)**, statements in **million rials
(IRR_MILLION)**, monthly sales in **billion tomans (IRT_BILLION)**; the disclosure listing carries no amounts (`none`). MCP answers are the chat card without its audit apparatus (source
ids, unselected balance-sheet baselines, KPI components, detail coverage); `get_fund_holders` returns only the measure's
list, up to `limit` funds (default 20). Every string leaves with Persian «ی/ک». `list_disclosures` with a symbol matches
that symbol exactly. A client sees these tools only when its profile
allows `licensed-noavaran` (`noavaran-demo` and `internal-test` do); otherwise a call answers `forbidden_data_class`.

| Tool | Does |
|---|---|
| `get_major_shareholders` | Holders ≥ 1% of a share and changes over latest / d7 / d30 / d90 (F182) |
| `get_holder_holdings` | Reverse: shares a holder (name or part of it) holds ≥ 1% of (change 182 holder-holdings) |
| `get_fund_portfolio` | A fund's monthly portfolio (latest or `1405/08` / `آبان`), holdings paged (F179) |
| `get_fund_holders` | Reverse: funds holding / entering / leaving / buying / selling a share over 1–6 months (F180) |
| `get_financial_statement` | `income` by quarter (1–8, F144), latest `balance` sheet (F154) or `cashflow` report (F161) |
| `get_monthly_activity` | Monthly sales amount: latest month, last year's month, 12-month average, YTD, chart points (F076) |
| `list_funds` | Funds of one F187 category (`equity-active`, `fixed-income`, `gold`, …) by market value, paged |
| `list_disclosures` | Stored Codal letters (`monthly`, `income`, `balance`, `cashflow`), ≤ 90 days, paged (Spec 112) |

Demo questions for the Noavaran pilot (Claude Desktop): «سهامداران عمده فولاد و تغییرات ۳۰ روز اخیر»، «پرتفوی
صندوق اطلس در آبان»، «کدام صندوق‌ها شپنا را در سه ماه اخیر خریده‌اند؟»، «صورت سود و زیان فصلی فولاد در ۴ فصل
اخیر»، «فروش ماهانه فولاد در ۱۲ ماه اخیر»، «صندوق‌های طلا را به ترتیب ارزش بازار بیاور»، «اطلاعیه‌های فولاد در ماه
گذشته». Combine with `screen_market`, e.g. screen first, then statements of the matches.

### Market Filter Expression

Fields: `close last open high low yclose close_pct last_pct volume value trades`. Lag: `close_pct[1]` (yesterday).
Windows: `avg sum min max std median (x, n)`, `count(condition, n)`, `abs(x)`. Operators: `+ - * /`, comparisons,
`and or not` (also `&& || !`). Numbers: `5e9`, `5_000_000_000`, Persian digits. Ambiguous names (`price`, `change`,
`vol`, …) are refused with a hint. Limits: 1,000 characters, 64 nodes, window ≤ 250, lag ≤ 250, look-back ≤ 260 bars.

Owner's golden question: `volume > 2*avg(volume,20) and close_pct[1] > 1 and close_pct > 0 and value > 5e9`.

Fixed readings in chat (BUG-167, OQ-592; one owner: `MarketExpressionReadings`): the parser prompt allows these as the
only thresholds the user did not write, and the answer states each one it uses in plain Persian.

| Words | Expression |
|---|---|
| «رشد شارپ/تند/شدید/قوی» | `max(close,20) > 1.3*min(close,40)[20]` (20-day high ≥ 30% above the low of days 21–60 back) |
| «اصلاح/پولبک/ریزش بعد از رشد» | `close < 0.85*max(close,20)` (close ≥ 15% below the 20-day high) |
| «اشباع فروش» / «اشباع خرید» | `ta.rsi14 < 30` / `ta.rsi14 > 70` |

Unknown results are counted, never matched: `missing_data`, `insufficient_history`, `division_by_zero`, and
`price_adjustment_in_window` (a price compared across days with an adjustment event in that span; same-day
expressions are not affected and only carry the `adjustmentInWindow` flag).

Price basis (phase 3, OQ-535): `screen_market` reads published prices by default (`priceBasis=raw`).
`priceBasis=adjusted` reads the stored backward factors of the current adjusted-bar generation (Feature 199,
`AdjustedDailyBars`) and multiplies every price level by `factor(day) / factor(as-of)`, so the as-of day keeps its
published prices and a later event never changes a past answer. Day percents, volume and value are not changed (volume is
as published until a share-count history exists). With `adjusted`, `price_adjustment_in_window` no longer applies; an
instrument without an adjusted bar on the as-of day is counted as `no_adjusted_bars`. The scanner's expression
conditions use `adjusted` by default.

Universe (phase-1 approximation until F199 B11): `shares` = active `IRO…0001` ISINs that are not option contracts,
`etfs` = `IRT…`, `all_traded` = anything with a bar on the day.

As-of: the newest trading day on or before the requested/current Tehran date. A trading day is a `MarketCalendarDays`
row with trades (F199 backfill and, from this feature on, the live EOD sync), or a date in the last 420 days with at
least `DataTools:MinimumRowsForTradingDay` (300) stored trades. When two providers stored the same instrument-day,
the TSETMC direct feed row wins.

## Switches and settings

| Setting (.env → config) | Default | Meaning |
|---|---|---|
| `DATA_TOOLS_MCP_ENABLED` → `DataTools__Mcp__Enabled` | `false` | Kill switch. Off: `/mcp` answers 503; health still answers. `prod-deploy.sh` builds/starts the `mcp` service only when `true`. |
| `DATA_TOOLS_MCP_READ_CONNECTION_STRING` → `DataTools__Mcp__ReadConnectionString` | empty (= main) | Market reads through the read-only role below. |
| `DATA_TOOLS_MCP_GLOBAL_MAX_CONCURRENT` | 8 | All clients together. |
| `DATA_TOOLS_MCP_AUDIT_RETENTION_DAYS` | 90 | Audit rows older than this are purged daily. |
| `MCP_PORT` | 5075 | Published on `127.0.0.1` only; the reverse proxy adds TLS. |
| `DataTools__Mcp__ToolTimeoutSeconds` / `__ScreenTimeoutSeconds` / `__CodalTimeoutSeconds` | 5 / 8 / 15 | Per call; Codal / Noavaran tools get the longer limit (cold chat use cases). |
| `DataTools__MaxRows` / `__MaxBars` | 100 / 500 | Result caps. |

Per client (set at creation, OQ-518 defaults): 30 days validity, 30 requests/minute, 2,000 calls/day (resets at
midnight Tehran), 2 concurrent. Over a limit: HTTP 429 with `Retry-After`, or a `daily_quota_exceeded` tool error.

Tokens: `sapio_mcp_` + 32 random bytes (base64url). Only the SHA-256 hash and a 6-character display prefix are stored;
the token is shown once in the admin page. Tokens are never logged.

## Read-only database role (ops step, once)

```sql
CREATE ROLE sapio_mcp_reader LOGIN PASSWORD '<generate>' CONNECTION LIMIT 10;
GRANT CONNECT ON DATABASE financial_copilot TO sapio_mcp_reader;
GRANT USAGE ON SCHEMA public TO sapio_mcp_reader;
GRANT SELECT ON "TradingInstruments", "DailyInstrumentTrades", "OptionContracts", "PriceAdjustmentEvents",
  "MarketCalendarDays" TO sapio_mcp_reader;
ALTER ROLE sapio_mcp_reader SET default_transaction_read_only = on;
ALTER ROLE sapio_mcp_reader SET statement_timeout = '10s';
```

Phase 2 (Codal / Noavaran tools) adds these grants; run once after the phase-2 release (the list is owned by
`McpReadGrants` and the integration test grants exactly it):

```sql
GRANT SELECT ON "Companies", "MajorShareholderSnapshots", "MajorShareholderHoldings", "MajorShareholderSyncRuns",
  "InvestmentFunds", "FundPortfolioReports", "FundEquityPositionSnapshots", "FundEquityPeriodActivities",
  "FundBankDepositPositions", "FundPortfolioExtractionIssues", "FundPortfolioGovernedMappings",
  "NoavaranEligibleCompanies", "FinancialStatements", "FinancialStatementLineItems", "FinancialStatementSourceItems",
  "CompanyMonthlyActivityTrendSnapshots", "MonthlyReports", "FundClassifications", "LatestMarketQuotes" TO sapio_mcp_reader;
```

The statement tools read `QuarterlyFinancialReports__BankingIndustryGroupId` and
`QuarterlyFinancialReports__MarketShareBasis__Enabled` from the same `.env` keys as the API (compose passes them to
`mcp`), so both answer alike.

Phase 3 (adjusted prices, `priceBasis=adjusted`) adds two grants; run once after its release:

```sql
GRANT SELECT ON "AdjustedDailyBars", "AdjustedBarGenerations" TO sapio_mcp_reader;
```

`ta.*` expression fields (F199 F1, for example `ta.rsi14[1] < 30 and ta.rsi14 >= 30`) read the technical snapshots;
run once after the release that adds them:

```sql
GRANT SELECT ON "TechnicalDailySnapshots" TO sapio_mcp_reader;
```

A missing grant shows as `internal_error` on a tool and `permission denied for table …` in `docker compose logs mcp`.

Then in `.env` (use a hex-only password: `$`, `%`, `;` or quotes break the connection string):
`DATA_TOOLS_MCP_READ_CONNECTION_STRING=Host=postgres;Port=5432;Database=financial_copilot;Username=sapio_mcp_reader;Password=…;Maximum Pool Size=10`.
The client store and audit use the main connection (they write). The API applies the `Feature204McpClients` migration;
start `mcp` after the API is healthy.

## Demo runbook

1. Release, then set `DATA_TOOLS_MCP_ENABLED=true` (and the read-only connection) in `.env`;
   `docker compose up -d mcp`. Check `curl -s http://127.0.0.1:5075/health/ready`.
2. Expose `https://<mcp host>/mcp` through the reverse proxy (TLS) to the pilot only.
3. Admin → عملیات داده → «ابزارهای داده (MCP)» → «کلاینت تازه», profile «دموی نوآوران امین». Copy the token once.
4. Connect a client, for example Claude Code:
   `claude mcp add --transport http sapio https://<mcp host>/mcp --header "Authorization: Bearer <token>"`,
   or Claude Desktop/claude.ai custom connector with the same URL and header.
5. Ask the golden question («حجم امروز بیش از دو برابر میانگین ۲۰ روزه، دیروز بیش از ۱٪ مثبت، امروز مثبت و ارزش
   معاملات بیش از ۵ میلیارد ریال») with as-of 2026-12-09 and compare with iran-bourse-mcp's 37 symbols (AC-9).
6. Watch «فراخوانی‌ها» for outcomes; revoke the client when the demo ends.

## Tests

- Unit: `tests/FinancialCopilot.UnitTests/DataTools204Tests.cs` (parser, evaluator, as-of, universe, screen).
- PostgreSQL: `tests/FinancialCopilot.IntegrationTests/DataTools204PostgreSqlTests.cs` (reader, store, audit, the host
  end to end: 401, tools/list, screen call, tool error audited, 429, 503). Needs
  `FINANCIAL_COPILOT_TEST_POSTGRES_CONNECTION_STRING`.
- Architecture: `DataTools204ArchitectureTests`. Frontend: `data-tools-mcp-page.test.tsx`.
