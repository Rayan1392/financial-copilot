# User Story: Feature 204 Phase 2 — Codal / Noavaran Data Tools on the private MCP

## Feature Folder

`204-sapio-data-mcp/phase-2-codal-tools`

## Layers / Area

Layers: backend | ops
Area: FinancialData | Administration

## Priority

P1

## Complexity

L

## Depends On

`204-sapio-data-mcp/phase-1-market-tools` (done, on prod since v1.99.0: McpServer host, tokens, limits, audit, admin tab).

## References

- `specs/204-sapio-data-mcp/design-proposal.md` (Gate A approved 2026-12-11; §6 Codal tools, §9 licensing, §12, §15 AC-9)
- `docs/sapio-data-tools-mcp.md` (runbook, read-only role)
- Existing read use cases (wrapped, never re-implemented):
  - `IGetMajorShareholdersCardUseCase`, `IGetShareholderHoldingsCardUseCase` (F182 / change 182 holder-holdings)
  - `IGetFundPortfolioCardUseCase` (F179), `IGetFundHoldersCardUseCase` (funds holding a share)
  - `IFinancialStatementTableQueryUseCase` (F144/154/161: income statement, balance sheet, cash flow)
  - `IMonthlyActivityTrendQueryUseCase` (F121/124 monthly sales / production)
  - `IGetFundCategoryListCardUseCase` (F187 fund catalog)
  - `IDisclosureListingUseCase` (Codal disclosure feed, with coverage/freshness)

## Story

As Sapio's owner, I want the private MCP to also answer from our Codal / Noavaran data (statements, monthly sales,
major shareholders, fund portfolios and their reverse lookups, disclosures), so that the Noavaran Amin demo shows
their own data answered by an LLM through Sapio, with the same numbers Sapio's chat shows.

## Scope

Eight read-only tools, all data-source class `licensed-noavaran`, visible only to MCP clients whose profile allows that
class (the only external profile is `noavaran-demo`):

| Tool | Input | Output (structured, no rendered text) | Wraps |
|---|---|---|---|
| `get_major_shareholders` | symbol, window (latest / change) | holders with share count and %, date of the list, changes vs previous list | `IGetMajorShareholdersCardUseCase` |
| `get_holder_holdings` | holder name (full or part) | shares the holder is a major shareholder of, %, value | `IGetShareholderHoldingsCardUseCase` |
| `get_fund_portfolio` | fund symbol/name, month (optional) | the fund's equity lines of that month (or latest), weights, values, months on file | `IGetFundPortfolioCardUseCase` |
| `get_fund_holders` | share symbol, measure (holding / buy / sell), months | funds holding or trading the share, ordered by weight/value | `IGetFundHoldersCardUseCase` |
| `get_financial_statement` | symbol, statement (income / balance / cashflow), periods (annual / quarterly, count) | line items per period, audited/consolidated flags, source report and date | `IFinancialStatementTableQueryUseCase` |
| `get_monthly_activity` | symbol, measure (sales amount / quantity / production), months (≤ 24) | monthly values per product and total, fiscal year/month, unit | `IMonthlyActivityTrendQueryUseCase` |
| `list_funds` | category (F187 code) | funds of the category with symbol and type | `IGetFundCategoryListCardUseCase` |
| `list_disclosures` | symbol (optional), types, date range (≤ 90 days), page | Codal letters: title, type, publish time, link, with coverage/freshness | `IDisclosureListingUseCase` (OQ-515: data is adequate — the chat's disclosure listing already uses it) |

Every response carries `source` (Noavaran / Codal), the period or as-of date of the data, `dataSourceClass`, money unit
(rials) and the same failure codes the chat card uses (e.g. `not_found`, `no_data`, `ambiguous`) mapped to MCP errors.

## Out of Scope

- New queries or new calculations: tools only map existing use-case results.
- Chat integration (phase 4), scanner integration (phase 3), credits/billing for MCP calls.
- Writing anything; Codal alert subscriptions; LLM analysis (TahlilApp) answers.
- Clients other than the Noavaran pilot (OQ-514).

## Acceptance Criteria

1. `tools/list` with a `noavaran-demo` token shows 13 tools (5 market + 8 Codal); a client whose profile lacks
   `licensed-noavaran` sees only the 5 market tools, and calling a Codal tool returns `forbidden_data_class` (audited).
2. For five golden cases on prod — major shareholders of فولاد, holdings of «صندوق بازنشستگی», portfolio of one equity
   fund for the latest month, funds holding شپنا, monthly sales of خودرو for 12 months — the tool's numbers equal the
   numbers in Sapio's chat answer for the same question and date (AC-9 of the design).
3. Income statement of فولاد (last 4 annual periods) and balance sheet (latest) equal the chat's statement tables.
4. `list_disclosures` for فولاد over 30 days returns the same letters as the chat listing, with coverage status.
5. Unknown symbol → `not_found` with up to 5 suggestions; ambiguous name → `ambiguous` with candidates; never a guess.
6. Every Codal tool call is audited like phase 1 (client, tool, argument summary, outcome, ms, rows) and counts toward
   the client's limits; responses ≤ 100 rows / 256 KB (paged where larger).
7. The MCP host's read-only role reads the Codal tables it needs and still cannot write (integration test runs every
   tool with that role); the API and chat are unaffected (separate process and pool).
8. With `DataTools__Mcp__Enabled=false` nothing is served (unchanged from phase 1).

## Assumptions

- The wrapped use cases are read-only. Any use case that writes on read (cache, telemetry rows) is either given a
  no-op port in the MCP host or replaced by its underlying reader; verified by AC-7's read-only-role test.
- Use cases that take a `UserMessage` (statements, monthly activity) are called with explicit structured arguments and
  an empty message; the adapter never relies on message parsing.
- The prod read-only role gets `GRANT SELECT` on the extra tables; the runbook lists them and the integration test
  fails if one is missing.
