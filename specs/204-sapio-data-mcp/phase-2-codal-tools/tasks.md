# Tasks: Feature 204 Phase 2 — Codal / Noavaran Data Tools on the private MCP

Status: Gate B: Approved by Kamran on 2026-12-12

Gate B recorded from the owner's decision card of 2026-12-12 11:11 UTC ("Approve as proposed"). Covers phase 2 only.

## Feature Folder

`204-sapio-data-mcp/phase-2-codal-tools`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Phase 1 is done and on prod (v1.99.0, AC-9 accepted 2026-12-12).
- [x] Read `user-story.md`, the design §6/§9, and each wrapped use case's contracts and tests.

## Implementation Tasks

### PR 1 — plumbing + shareholders + funds

- [x] T1 Data-source class enforcement: `DataToolDescriptor.DataSource` checked against the client's profile when listing
      and calling; error `forbidden_data_class`; audit row. Admin «کلاینت‌ها» shows the profile's classes.
- [x] T2 McpServer composition: register the FinancialData read use cases and their readers on a read-only
      `DbContext` set using `DataTools__Mcp__ReadConnectionString`; no-op ports for any write-on-read side effect.
- [x] T3 Symbol / fund / holder resolution adapter over the existing catalog (exact → candidates → not_found with
      suggestions), Persian letters normalized (phase-1 `DataToolText`).
- [x] T4 Tools `get_major_shareholders`, `get_holder_holdings`, `get_fund_portfolio`, `get_fund_holders`: request
      records, mapping from cards to stable response records (one owner: records in `Application/DataTools/Codal`),
      catalog descriptions in `DataToolCatalog`.
- [x] T5 Tests: unit (mapping, failures, paging, class check), MCP contract (tools/list per profile), PostgreSQL
      integration with the read-only role (every tool runs, writes refused).

Notes (PR 1, 2026-12-12):
- Deviation from T4: responses use the envelope `CodalToolResponse<T>` whose `data` is the chat card payload itself
  (versioned, e.g. `MajorShareholdersCard.SchemaVersion`) instead of separate MCP records. One owner of each schema,
  and the numbers equal the chat's by construction (AC-2). `moneyUnit` states IRT (shareholder cards) or IRR (funds).
- Both v1 profiles allow every data class (`McpProfiles.Allows`); unknown profiles see public market tools only.
- Grants: `McpReadGrants` owns the table list; the integration test creates a role with exactly those grants and runs
  every Codal tool through the MCP host (typed refusals on empty data; a missing grant would be `internal_error`).

### PR 2 — statements, monthly activity, catalog, disclosures

- [x] T6 Tools `get_financial_statement`, `get_monthly_activity`, `list_funds`, `list_disclosures` with the same pattern.
- [x] T7 Tests as T5 for these tools.
- [x] T8 Runbook `docs/sapio-data-tools-mcp.md`: extra `GRANT SELECT` list, demo questions for Noavaran (Persian), tool
      table; `docs/handoff.md` line.

Deviations (PR 2):
- `get_financial_statement` calls the three report use cases the chat routes to (quarterly income table, Feature 154
  balance sheet, Feature 161 cash flow) directly, not `IFinancialStatementTableQueryUseCase`: that wrapper only adds
  the rendered chat text and the `CashFlowReport:Enabled` gate (on in production). Periods: income = 1–8 quarters;
  balance = latest; cash flow = the report's default view. Annual-only income and older balance dates are not offered.
- `get_monthly_activity` gives the monthly **sales amount** trend only: `IMonthlyActivityTrendQueryUseCase` ignores
  `Measure`, and per-product quantities live in other use cases (backlog). Unit billion tomans, as the chat.
- `moneyUnit` gained `IRR_MILLION`, `IRT_BILLION` and `none` (disclosure listing).

### Verification

- [x] T9 Build, unit, architecture and integration tests green against `specs/test-baseline.md`.
- [x] T9b Prod test 2026-12-13 (owner's Claude Desktop tools): all 8 tools answer. Fixes (owner card 2026-12-13): Codal
      tools get a 15 s limit (`CodalTimeoutSeconds`; cold calls hit the 5 s one), compact MCP shapes (`CodalCompact`:
      fund_holders 345K → measure list ≤ 20 funds; balance anchor + selected baseline; no source ids / KPI components /
      detail coverage), `list_disclosures` exact symbol (`ExactSymbol`, «فولاد» matched خفولا and فرود), Persian «ی/ک»
      in every answer (`PersianLettersStringConverter`).
- [ ] T10 After release: owner re-runs the GRANT script; golden checks AC-2..AC-4 on prod via Claude Desktop or RC,
      comparing with the chat answers; report differences.

## Definition of Done

- [ ] Acceptance criteria 1–8 met; golden comparison reported.
- [ ] No new warnings; architecture tests: Application.DataTools references no MCP SDK / EF.
- [ ] No CHANGELOG line (private pilot), unless the owner asks.
