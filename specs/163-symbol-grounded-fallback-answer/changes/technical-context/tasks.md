# Tasks: 163 change «technical-context» + BUG-166

Status: **Gate B approved** by Kamran 2026-12-16 18:50 UTC (card «تأیید، شروع کن»); implemented in PR 241

## Backend — technical section
- [x] T1 `ReportFamily.TechnicalOverview` (supporting only; `ActiveReportResolver` never returns it), `CompanyDataSectionKind.Technical`, `FamilyLabel` «نمای تکنیکال», units («عدد», «درصد», «ریال», «روز»).
- [x] T2 Port `ITechnicalOverviewReader` in Application (no live quote) + adapter over `TechnicalOverviewQuery`; DI.
- [x] T3 `TechnicalDataSetBuilder`: `TechnicalOverviewCard` → `ReportDataSet` per FR-3 (labels Persian via `TechnicalFa`, skip non-Ok votes, notes into scope); unit tests on a fixture card (fact list golden, ≤ 1,500 tokens).
- [x] T4 Loader: read Technical last behind `DataPack:TechnicalEnabled`; gaps per FR-2; tests (disabled, no snapshot, index, other company, timeout).
- [x] T5 `CompanyDataPrompt`: Technical first in drop order; step 2 keeps daily (P0) facts; tests.
- [x] T6 Prompt rule block (`GroundedAnalysis.TechnicalRules`) appended to analysis and legacy prompts only when a Technical section is present; score rules untouched; golden test switch-off prompt unchanged (AC-3).
- [x] T7 Offer text with «و نمای تکنیکال روزانه (تا …)» when a daily snapshot exists; tests.
- [x] T8 Options `TechnicalEnabled` + validation, appsettings false, `GROUNDED_ANALYSIS_TECHNICAL_ENABLED` in docker-compose and `.env.example`; runbook line in `docs/technical-analysis.md`.
- [x] T9 Telemetry: `SectionsUsed`/section-read log include Technical; architecture test still green.

## BUG-166
- [x] T10 Frontend `genericValue` null fix + vitest (AC-8 «null»).
- [x] T11 Persian missing-data / unresolved warnings in `EfCoreSymbolMetricLookupService`, `SnapshotMonthlyActivitySymbolMetricLookupService`, `AiFacadeHttpMapper`; one line per symbol; update tests that assert the English text.
- [~] T12 Gauge fallback for PE_TTM / PS_TTM (done; EPS has no gauge value, stays missing and is named in the Persian line) in `EfCoreSymbolMetricLookupService` via `IGreenValuationSourceReader`; tests.
- [x] T13 Copy separators (symbol — company, confidence · credits) with no visual change; vitest.
- [x] T14 `specs/bugs.md` BUG-166 row; OQ-582..585 rows answered.

## Close
- [x] T15 Build, unit + architecture tests, frontend vitest/typecheck/lint; no failure outside `specs/test-baseline.md`.
- [x] T16 CHANGELOG [Unreleased]: Fixed line for BUG-166 now; Added line for the technical view held until the owner turns the switch on.
- [ ] T17 PR to develop (no tag). After release: owner sets `GROUNDED_ANALYSIS_TECHNICAL_ENABLED=true`, I check one شاراک analysis end to end.

## Definition of done
- [ ] All AC in user-story.md met; switch off = no behaviour change; no migration.
