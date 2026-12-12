# Tasks: Feature 204 Phase 2 — Codal / Noavaran Data Tools on the private MCP

Status: Gate B: Proposed — awaiting owner approval

## Feature Folder

`204-sapio-data-mcp/phase-2-codal-tools`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [x] Phase 1 is done and on prod (v1.99.0, AC-9 accepted 2026-12-12).
- [ ] Read `user-story.md`, the design §6/§9, and each wrapped use case's contracts and tests.

## Implementation Tasks

### PR 1 — plumbing + shareholders + funds

- [ ] T1 Data-source class enforcement: `DataToolDescriptor.DataSource` checked against the client's profile when listing
      and calling; error `forbidden_data_class`; audit row. Admin «کلاینت‌ها» shows the profile's classes.
- [ ] T2 McpServer composition: register the FinancialData read use cases and their readers on a read-only
      `DbContext` set using `DataTools__Mcp__ReadConnectionString`; no-op ports for any write-on-read side effect.
- [ ] T3 Symbol / fund / holder resolution adapter over the existing catalog (exact → candidates → not_found with
      suggestions), Persian letters normalized (phase-1 `DataToolText`).
- [ ] T4 Tools `get_major_shareholders`, `get_holder_holdings`, `get_fund_portfolio`, `get_fund_holders`: request
      records, mapping from cards to stable response records (one owner: records in `Application/DataTools/Codal`),
      catalog descriptions in `DataToolCatalog`.
- [ ] T5 Tests: unit (mapping, failures, paging, class check), MCP contract (tools/list per profile), PostgreSQL
      integration with the read-only role (every tool runs, writes refused).

### PR 2 — statements, monthly activity, catalog, disclosures

- [ ] T6 Tools `get_financial_statement`, `get_monthly_activity`, `list_funds`, `list_disclosures` with the same pattern.
- [ ] T7 Tests as T5 for these tools.
- [ ] T8 Runbook `docs/sapio-data-tools-mcp.md`: extra `GRANT SELECT` list, demo questions for Noavaran (Persian), tool
      table; `docs/handoff.md` line.

### Verification

- [ ] T9 Build, unit, architecture and integration tests green against `specs/test-baseline.md`.
- [ ] T10 After release: owner re-runs the GRANT script; golden checks AC-2..AC-4 on prod via Claude Desktop or RC,
      comparing with the chat answers; report differences.

## Definition of Done

- [ ] Acceptance criteria 1–8 met; golden comparison reported.
- [ ] No new warnings; architecture tests: Application.DataTools references no MCP SDK / EF.
- [ ] No CHANGELOG line (private pilot), unless the owner asks.
