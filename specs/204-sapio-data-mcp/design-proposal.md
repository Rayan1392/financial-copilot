# Feature 204 — Sapio Data Tools and MCP Server (market screener + Codal/Noavaran)

Status: Gate A: Approved by Kamran on 2026-12-11

| | |
|---|---|
| **Status** | **Gate A: Approved by Kamran on 2026-12-11** (decision card 22:29 UTC, «تأیید Gate A با پیشنهادها»: all §14 proposals accepted). Gate B is per phase; phase 1 plan in `phase-1-market-tools/`. |
| Feature folder | `specs/204-sapio-data-mcp/` (next free number on `develop` and all open branches, 2026-12-11) |
| Layers / Area | backend, database, ops (new compose service), frontend (one admin tab) · FinancialData, Scanner, AI, Administration |
| Priority / Complexity | P1 · L (phased, §12) |
| Depends on | 199 (phase 0 data: backfill, `MarketCalendarDays`, adjusted bars B5; phase 1 scanner contract), 007/008/094 (scanner plan, executor, ready filters), 196 (Semantic Intent Layer, for the chat face), existing read use cases of 083/144/154/161 (statements), 121/124 monthly activity, major shareholders (F177/BUG-126), fund portfolio (100–110, 187) |
| Base | `develop` at `de05744e`, read 2026-12-11 |
| Open questions | OQ-508 … OQ-519 (`specs/open-questions.md`), answered at Gate A with the proposals (§14) |
| Requested by | Kamran, 2026-12-11, after the iran-bourse-mcp evaluation: "build our own MCP for TSETMC and Codal (on Noavaran data), for Sapio only, and as a demo for Noavaran Amin" |

## 1. Problem and goal

The owner's test question

> سهم‌هایی که حجمشان از دو برابر میانگین ۲۰ روزه بیشتر است، دیروز بیش از ۱٪ رشد کرده‌اند، امروز مثبت‌اند و ارزش معاملاتشان بالای ۵ میلیارد ریال است.

was answered correctly by a third-party Python MCP (`iran-bourse-mcp`, MIT) with the filter
`volume > 2*avg(volume,20) and close_pct[1] > 1 and close_pct > 0 and value > 5e9` (37 matches on 2026-12-09, exact
against TSETMC, ~0.4 s warm). Sapio cannot answer it today: the scanner (`ScannerCondition` = metric code + operator +
number) has no daily-bar arithmetic, no lookback windows and no lag.

Goal: one **Sapio Data Tools** core in .NET, over **Sapio's own database** (not live scraping), with two faces:

1. **Internal** — the scanner and chat (and the F196 Semantic Intent Layer) use the same tools, so a filter like the one
   above becomes answerable in Sapio chat.
2. **External** — a private remote **MCP server** (Streamable HTTP, token auth, rate limited) exposing the same tools.
   Only for a **pilot demo for Noavaran Amin** (the owner plans to pitch MCP to them; BourseView is reported to be
   building one). Not a public product.

Non-goals: live TSETMC scraping from the MCP, a public MCP, intraday tick data, trading/orders, investment advice.

## 2. Why our own and not iran-bourse-mcp (decided, recorded for context)

The owner approved the coordinator's recommendation (2026-12-11 22:21 UTC): do not depend on it; borrow ideas (MIT).

| Its weakness (seen in the evaluation) | Our design answer |
|---|---|
| Python 0.x, one maintainer, scrapes TSETMC live on every call | .NET in our solution, reads our stored daily bars (F199 backfill since 1395, live EOD feed) |
| "today" silently meant the last trading day before the open | Every response carries `asOfTradingDate`, `sessionState` and the reason that date was chosen (§5.4) |
| close vs last ambiguous (`close_pct` and `last_pct` gave different sets) | Two explicit field families; a bare `price` is rejected with a clarification (§5.2) |
| rial/toman threshold unclear | All money in **rials** in tool I/O; the response echoes the unit; chat shows both (§5.3) |
| static holiday calendar | Calendar from stored trading days (`MarketCalendarDays`, F199 B2) — learned, not hard-coded |
| unadjusted volume/price windows | Windows across an adjustment event are excluded or use F199 adjusted bars (§5.5) |

Borrowed: the filter-language shape (`avg(x,n)`, `[n]` lag, field names `close_pct`, `value`), and the list of useful
TSETMC endpoints (BestLimits, GetInstrmentsHistoryInDay, ClientTypeHistory, StaticThreshold) for later ingestion work in
F199 (B3/B8) — not called by the MCP.

## 3. Current state (read 2026-12-11)

| Need | In the repository | Gap |
|---|---|---|
| Daily bars | `DailyInstrumentTrades`: `ClosingPrice`, `LastTradedPrice`, `PriceYesterday`, `PriceFirst/Min/Max` (F169), `Volume`, `TotalCapital` (value), `TotalTransactions`, `MarketValue`; F199 backfill run from 2016-03-20 in progress | No window/lag evaluation anywhere; adjusted OHLC only after F199 B5 |
| Trading calendar | `MarketCalendarDays` (F199 B1a) | Not yet exposed through a read port |
| Adjustment | `PriceAdjustmentEvents`, `IAdjustedPriceService` (close only, 750 days) | Cross-day price comparisons need F199 B5 |
| Real/legal money (حقیقی/حقوقی) | Not stored | Needs a new ingestion (ClientType) — out of v1 (§12, OQ-516) |
| Scanner | `ScannerCondition` numeric only; F199 phase 1 (approved at Gate A) adds technical metric codes + a signal-condition kind | No expression condition |
| Statements, monthly activity, shareholders, fund portfolios, symbol catalog | Application read use cases behind chat answers (F083/144/154/161, 121/124, F177/BUG-126 holdings incl. reverse holder query, 100–110 fund portfolios, symbol catalog) | Not callable as typed tools; shapes are answer-card payloads |
| External machine auth | `ApiKeyAuthenticationHandler` + `ConfiguredApiClientDirectory` (config list), `AddRateLimiter` policies | No per-client scopes, quotas, audit, revocation in DB |
| MCP | None in the solution | Official C# SDK `ModelContextProtocol.AspNetCore` 2.4.1 (stable, MIT, maintained by the MCP org with Microsoft) |
| Schema-aware query engine | F141 (partial, catalog over tables) | Different purpose: free-form questions over the catalog. F204 tools are typed and few; no overlap in v1, noted in §13 |

## 4. Ubiquitous language (context: FinancialData / Scanner)

| Term | Meaning |
|---|---|
| **Data Tool** («ابزار داده») | A typed, read-only, deterministic operation over Sapio data with a request record, a response record, provenance and limits. Transport-free. |
| **Tool Catalog** | The registry of Data Tools with their descriptions, input schemas and data-source class (§9). |
| **Market Filter Expression** («عبارت فیلتر بازار») | A text condition over daily bars, e.g. `volume > 2*avg(volume,20)`. Parsed into an AST; never SQL. |
| **As-of trading date** | The trading session the evaluation treats as bar 0. Always stated. |
| **Tool Profile** | Which tools, limits and data classes a caller gets (`internal-chat`, `noavaran-demo`, …). |
| **MCP Client** | An external caller holding an MCP token bound to one Tool Profile. |

## 5. Market Filter Expression

### 5.1 Grammar (v1)

```
expr      := or
or        := and ("or" and)*
and       := not ("and" not)*
not       := "not" not | cmp
cmp       := sum (("<" | "<=" | ">" | ">=" | "==" | "!=") sum)?
sum       := term (("+" | "-") term)*
term      := unary (("*" | "/") unary)*
unary     := "-" unary | postfix
postfix   := primary ("[" INT "]")?          -- lag: x[1] = previous trading day
primary   := NUMBER | FIELD | FUNC "(" args ")" | "(" expr ")"
FUNC      := avg | sum | min | max | std | abs | median | count   -- window functions take (series, n)
```

- Persian digits and Arabic/Persian decimal separators are normalized; `and/or/not` also accept `&&`, `||`, `!`
  (borrowed habit) and «و / یا» are **not** accepted (the LLM writes the expression, not the user).
- Limits (config): length ≤ 1,000 chars, ≤ 64 AST nodes, window `n` 1…250, lag 0…250, total lookback ≤ 260 bars.
- `count(cond, n)` = number of the last n bars where `cond` holds (e.g. `count(close_pct > 0, 5) >= 4`).
- Evaluation per instrument returns `true/false/unknown`; `unknown` (missing data) never matches and is counted in the
  response's `excluded` block with the reason.

### 5.2 Fields (per bar, raw stored values)

| Field | Source column | Note |
|---|---|---|
| `close` | `ClosingPrice` | «قیمت پایانی» (official, volume-weighted) |
| `last` | `LastTradedPrice` | «آخرین قیمت» |
| `open`, `high`, `low` | `PriceFirst`, `PriceMax`, `PriceMin` | null before F169 unless backfilled |
| `yclose` | `PriceYesterday` | reference price of the day |
| `close_pct`, `last_pct` | derived vs `yclose` | day-local, adjustment-safe |
| `volume`, `value`, `trades` | `Volume`, `TotalCapital`, `TotalTransactions` | `value` in rials |
| ~~`mcap`~~ | `MarketValue` | dropped in phase 1: the TSETMC daily feed stores 0 there (Gate B note) |

A bare `price`, `change` or `pct` is rejected: "ambiguous: use close_pct or last_pct". F199 indicators (e.g. `rsi(14)`,
`sma(close,50)`) become fields **read from the F199 snapshot** once F199 phase 1 ships (§7); they are not recomputed here.

### 5.3 Units

All money is **rials** in tool input and output; every response has `"units": {"money": "IRR"}`. The chat face converts
and echoes both («۵ میلیارد ریال = ۵۰۰ میلیون تومان») in its interpretation line. No toman input in the MCP.

### 5.4 "Today" and the as-of date

- `asOf` input is optional. Default = **latest trading date whose end-of-day bars are stored**.
- Response always contains `asOfTradingDate` (Gregorian + Jalali), `sessionState` (`pre_open | open | closed_pending_eod
  | closed_final`) at call time, and `asOfReason` (e.g. "market not open yet; using Wednesday 1405-09-19").
- When the market is open, v1 still evaluates on the last stored EOD session and says so; an intraday mode (bar 0 =
  `LatestMarketQuotes`) is a later option (OQ-510).
- Trading days come from `MarketCalendarDays`; `[1]` means the previous **market** trading day, not the symbol's
  previous trade.

### 5.5 Missing days, halts and adjustments

- Window = the last n **market** days. On a day the symbol did not trade: `volume = value = trades = 0`, price fields
  null (proposal; OQ-509). A window with > 20% null price bars → `unknown` for price windows.
- **Cross-day price comparisons** (`close > max(high,20)[1]`, `avg(close,50)`) need adjusted bars:
  - before F199 B5: an instrument with a `PriceAdjustmentEvent` inside the window is `unknown` with reason
    "price adjustment in window" (never silently compared on raw prices);
  - after F199 B5: price fields in windows read the adjusted series; `asOfReason` names the data version.
- Volume windows across a capital increase carry the F199 `volume-unadjusted` flag in the response (fact, not
  exclusion), as F199 §4.5 states.

### 5.6 Universe

`universe` parameter with closed values: `shares` (TSE + IFB + base market shares, default), `etfs`, `equity_etfs`,
`gold_etfs`, `all_traded`; optional `markets`, `industries`, `watchlist` (internal face only). Excludes options, rights,
bonds unless asked (`all_traded`). Same classification as F199 B11 once it exists; until then a fixed mapping from
flow/YVal with a listed "unknown kinds" count.

### 5.7 Output

Deterministic order (`sort` parameter over any field/expression, tie-break by `value` desc then symbol), `limit` ≤ 100,
cursor paging, and per row the symbol, name, `insCode`, and the values of every sub-expression used (explain-why:
`volume=…, avg(volume,20)=…, close_pct[1]=1.8`). Plus `matchedCount`, `evaluatedCount`, `excluded` by reason,
`asOf…`, `units`, `dataSources`, `computedInMs`.

## 6. Tool catalog (v1)

All tools are read-only, idempotent, bounded, and return provenance (`source`, `asOf`, data-source class §9).

**Market (TSETMC-derived, public data)**

| Tool | Purpose |
|---|---|
| `search_symbols` | Symbol/company/fund lookup (Persian, Arabic-letter variants, InsCode); returns kind and market |
| `screen_market` | Market Filter Expression over the universe on an as-of date (§5) |
| `get_daily_bars` | One instrument, date range ≤ 500 bars, raw or adjusted (after B5) |
| `get_market_day` | Whole-market bars of one trading date (paged), with the session it represents |
| `describe_filter_language` | Fields, functions, limits, examples (also exposed as an MCP resource) |

**Codal / Noavaran (licensed data, §9)** — wrappers over existing use cases, not new queries:

| Tool | Wraps |
|---|---|
| `get_financial_statement` | income statement / balance sheet / cash flow, period, standalone vs cumulative (F144/154/161 read models) |
| `get_monthly_activity` | monthly sales/production by product and period (F121/124 read model) |
| `get_major_shareholders` | holders of a symbol on a date; reverse: symbols held by a holder (F177, OQ decisions in memory) |
| `get_fund_portfolio` | a fund's latest/period portfolio; reverse: funds holding a symbol (F100–110) |
| `get_fund_catalog` | funds by F187 category (only if F187 switches are on) |

Recent Codal disclosures as a tool: only if the stored data is adequate — verified at phase-2 Gate B (OQ-515).

## 7. Relationship with Feature 199 (no duplication)

| Concern | Owner | F204 does |
|---|---|---|
| History, calendar, adjusted OHLCV, flags, data versions | F199 phase 0 | Reads them through ports; never ingests |
| Indicators, signals, snapshot, technical metric codes | F199 phase 1+ | Exposes them as expression fields / tool outputs; no own indicator math |
| Scanner contract change (new condition kinds) | **One** change, planned together in F199 phase-1 Gate B | Adds `ExpressionCondition` next to F199's `SignalCondition` in the same contract change (OQ-512) |
| Bar arithmetic, windows, lag (`avg(volume,20)`, `[1]`) | **F204** | The expression engine; F199 phase 1 may reuse it for "threshold screeners" instead of building its own |

Ordering: F204 phase 1 needs only stored daily bars and the calendar (already on prod), so it can start now and runs in
parallel with F199 B3–B11. The scanner integration (F204 phase 3) is scheduled **with** F199 phase 1 so the contract
changes once.

## 8. Architecture

```
Domain (pure)                         Application                              Infrastructure              Hosts (adapters)
Financial/MarketFilters/              DataTools/                               DataTools/Readers/          API (internal face):
  FilterExpression (VO, parser)         IDataTool<TReq,TRes>, ToolCatalog        EfDailyBarWindowReader       chat, scanner executor
  FilterAst, FieldRef, WindowFn         ScreenMarket, GetDailyBars, ...          EfMarketCalendarReader       call Application directly
  FilterEvaluator over IBarWindow       Codal tool adapters -> existing          (read-only, AsNoTracking,
  EvaluationOutcome (true/false/        use cases (no new SQL)                   command timeout)           McpServer (new host):
    unknown + reason)                   ToolProfile, ToolLimits                 McpClients store            ModelContextProtocol.AspNetCore
                                        ports: IDailyBarWindowReader,            McpToolCallAudit writer     maps ToolCatalog -> MCP tools
                                          IMarketCalendarReader, IMcpClientStore                             token auth, rate limits, audit
```

- **Domain:** the expression is a Value Object validated at construction; evaluation is pure over an `IBarWindow`
  (columnar arrays per instrument). Unit-testable without a DB.
- **Application:** each Data Tool is a focused use case with plain request/response records; descriptions and JSON
  schemas come from the records (one owner). Codal tools call the existing use cases and map their results to stable
  tool records (the answer-card payloads are not exposed).
- **Data loading:** `screen_market` computes the expression's lookback L and reads only L+1 market days for the
  universe in one query (~2,000 instruments × L rows; for the owner's example L = 21 → ~40k rows). Small in-memory cache
  per (asOf, L, universe), bounded entries, invalidated when the EOD sync for that date completes.
- **McpServer host:** a separate ASP.NET Core project and compose service (`mcp`), referencing Application +
  Infrastructure only. Bulkhead: its own process, own DB connection pool (max 5), a **read-only DB role**, global
  concurrency cap, so demo traffic can never slow the API or chat. Off by default (compose profile), on only by the owner.
- **Architecture tests:** `Application.DataTools` and `Domain.Financial.MarketFilters` reference no MCP SDK, ASP.NET or EF;
  `McpServer` references no Infrastructure write repositories.
- **SDK dependency:** `ModelContextProtocol.AspNetCore` (official, MIT). This is the one new external package; it lives
  only in the McpServer host, so replacing it (or hand-writing JSON-RPC) touches only that host.

## 9. Security, licensing, limits (external face)

**Licensing.** Statements, monthly activity and fund portfolios come from Noavaran Amin under Sapio's licence. Each tool
declares a data-source class: `public-market` (TSETMC-derived), `licensed-noavaran`, `sapio-derived`. A Tool Profile
lists the classes it may see. The only external profile in v1 is `noavaran-demo` (all classes, because the data is
theirs). Any other external client would need an owner decision and a licence check first (OQ-514). The endpoint is
**private**: not listed, not in `llms.txt`/sitemap, `robots` disallow, no anonymous access.

**Auth.** Bearer tokens issued per MCP Client from an admin endpoint: 32-byte random, shown once, stored as SHA-256
hash; fields: name, profile, expiry (default 30 days), revoked, created by. Works with Claude Desktop/Claude Code
(`--header Authorization: Bearer …`) and other clients that accept headers. OAuth 2.1 (needed for claude.ai web custom
connectors) is a later option (OQ-511). Optional IP allowlist per client.

**Limits (config, per client).** 30 calls/min, 2,000/day, 2 concurrent; per-call timeout 5 s (screen 8 s); response
≤ 100 rows / 256 KB; global host concurrency 8. Over limit → MCP error with retry-after, never queued.

**Audit.** `McpToolCalls`: client, tool, argument summary (expression text, symbol, dates — no personal data),
duration, rows, outcome, error code; retention 90 days. Metrics on meter `FinancialCopilot.DataTools`
(calls, latency p50/p95, errors, throttled, by tool and face). Structured log line per call with correlation id.

**Kill switch.** `DataTools__Mcp__Enabled=false` (or stopping the compose service) ends all external access at once;
revoking one token ends one client.

**Admin.** One compact tab «ابزارهای داده (MCP)» with sub-tabs «کلاینت‌ها» (create/revoke/expiry) and «فراخوانی‌ها»
(filters: client, tool, outcome, date), per the owner's admin UI rule.

## 10. Internal face (chat)

- **Phase 3:** the scanner plan gains `ExpressionCondition {expression, universe, asOf}` (with F199 phase 1), executed by
  the same Domain evaluator; combinable with fundamental metric codes (P/E, sales growth) via the existing AND semantics
  and explain-why.
- **Phase 4:** a Semantic Intent **screener pack** (F196 `IIntentDomainPack`; this Gate A covers it): the LLM writes a
  Market Filter Expression + universe + as-of; the validator parses it; the backend executes; the answer starts with an
  interpretation line (the as-of date, close vs last, rial/toman) and an editable expression chip. Ready filters (094)
  for the common shapes («حجم مشکوک», «دو روز مثبت با ارزش بالا»).
- Credits for chat screens: OQ-513 (proposal: same as a scanner run).

## 11. Validation

1. **Golden parity:** the owner's question on as-of 2026-12-09 must return the same set as iran-bourse-mcp's 37 (results
   file on the owner's PC, `C:\Source\iran-bourse-mcp-eval\results*.json`); every difference explained by universe or
   data (e.g. a symbol missing from our feed) and listed.
2. Unit: parser (precedence, lag on functions, limits, Persian digits, ambiguous `price`), evaluator (windows, lag,
   missing days, adjustment-in-window → unknown), units, as-of selection for each session state.
3. Integration (PostgreSQL): `screen_market` reads only L+1 days; deterministic order twice; read-only role cannot write.
4. MCP contract: SDK in-memory transport test listing tools/schemas; auth (no token, revoked, expired), rate limit, timeout.
5. Load: 20 concurrent screens with L = 250 stay under the timeout without touching API latency (separate pool).

## 12. Phases (one Gate A; Gate B per phase)

| Phase | Content | Depends on | Switch |
|---|---|---|---|
| **1 — Market tools + MCP pilot** | Expression engine (Domain), `screen_market`, `get_daily_bars`, `get_market_day`, `search_symbols`, `describe_filter_language`; McpServer host + tokens + limits + audit + admin tab; golden parity test; demo runbook for Noavaran | stored bars + calendar (on prod) | `DataTools__Mcp__Enabled` (off) |
| **2 — Codal/Noavaran tools** | statements, monthly activity, shareholders (+reverse), fund portfolio (+reverse), fund catalog; disclosure tool if data allows | existing use cases | per tool in profile |
| **3 — Scanner integration** | `ExpressionCondition` in the scanner contract, together with F199 phase 1 `SignalCondition` and technical metric codes; F199 snapshot fields in expressions; adjusted windows after B5 | F199 phase 0 B5, phase 1 Gate B | — |
| **4 — Chat** | Semantic Intent screener pack, interpretation line, ready filters, credits | F196 layer on | `SemanticIntent` pack switch |
| **5 — Later (each needs owner OK)** | intraday as-of mode; real/legal money (ClientType ingestion) and order-book fields from F199 B8; OAuth for claude.ai connectors; more external clients | licences, F199 B8 | — |

Phase 1 alone is enough for the Noavaran demo of the market side; phase 2 adds their own data, which is the stronger pitch.

## 13. Risks

| Risk | Mitigation |
|---|---|
| Licensed data leaks through the external face | Data-source classes per tool, one private profile, token + audit + kill switch, no public listing (§9) |
| Demo load harms prod chat | Separate process, pool, read-only role, concurrency caps (§8) |
| Expression misuse (heavy windows) | AST limits, lookback cap, timeouts, row caps |
| Wrong "today" or unit misunderstood | As-of + session + reason in every response; rials only; chat echoes both units |
| Raw prices across corporate actions | Unknown before B5; adjusted after B5 (§5.5) |
| Two scanner contract changes (F199 + F204) | One combined change in phase 3 (§7) |
| SDK churn (MCP spec moves fast) | SDK confined to the host; contract tests on tool list/schemas |
| Overlap with F141 catalog engine | F204 = few typed tools; F141 = free-form catalog queries. Revisit if F141 resumes. |

## 14. Open questions (answered at Gate A, 2026-12-11: the proposals below)

| # | Question | Proposal |
|---|---|---|
| OQ-508 | Build the expression engine in F204 (and let F199 phase-1 threshold screeners reuse it)? | Yes (§7). |
| OQ-509 | Missing trading days in windows: volume = 0, price = null, > 20% null → unknown? | Yes. |
| OQ-510 | When the market is open, keep the last EOD session as as-of (stated), intraday later? | Yes. |
| OQ-511 | External auth: bearer tokens now; OAuth 2.1 only if the demo needs claude.ai web connectors? | Yes. |
| OQ-512 | Add `ExpressionCondition` in the same scanner contract change as F199 phase 1? | Yes. |
| OQ-513 | Credits for chat screens | Same as a scanner run (2); combined with fundamentals 3 (as F199 §16). |
| OQ-514 | External clients beyond Noavaran's pilot | None without a new owner decision and licence check. |
| OQ-515 | Codal disclosure tool in phase 2 | Only if stored data is adequate; checked at Gate B. |
| OQ-516 | Real/legal money (حقیقی/حقوقی) data | Not in v1; separate ingestion decision (phase 5). |
| OQ-517 | Public host name for the pilot (e.g. `mcp.sapioai.ir` on the Iran server behind the existing proxy) | Subdomain on the Iran prod host; owner sets DNS/proxy. |
| OQ-518 | Token lifetime and limits for the pilot | 30 days; 30/min, 2,000/day, 2 concurrent. |
| OQ-519 | Default universe | `shares` (TSE + IFB + base market shares). |

## 15. Draft acceptance criteria (finalised per phase after Gate A)

1. The owner's question returns, on as-of 2026-12-09, the iran-bourse-mcp set of 37, or a listed, explained difference.
2. Every market response states `asOfTradingDate` (Gregorian + Jalali), `sessionState`, `asOfReason` and `units.money = IRR`.
3. `price` without close/last is rejected with a clarification; `close_pct` and `last_pct` are separate fields.
4. No instrument is compared on raw prices across a stored adjustment event; it is reported as excluded with the reason.
5. The same call on the same data returns the same ordered rows twice.
6. Without a valid token the MCP endpoint answers 401; a revoked or expired token too; over-limit calls get a
   retry-after error; every call is audited.
7. With `DataTools__Mcp__Enabled=false` the endpoint serves nothing; the API and chat are unaffected.
8. The MCP host's DB role cannot write (integration test).
9. Codal tools return the same numbers as the corresponding Sapio chat answers for the same symbol and period.
