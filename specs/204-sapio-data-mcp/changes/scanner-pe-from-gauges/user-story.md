# Change: P/E and P/S in the general scanner come from the valuation gauges (BUG-162)

Status: Implemented 2026-12-16 — bug fix of a shipped feature (owner report via project chat); merge on owner card.

## Feature Folder   `204-sapio-data-mcp` (phase 4 chat screener) / 007 general scanner
## Layers / Area    backend · Scanner
## Priority         P1
## Complexity       S
## Depends On       184 (valuation gauge reader), 199 (technical screen reads P/E from gauges)
## References       `src/backend/FinancialCopilot.Infrastructure/Financial/Scanner/EfCoreScannerExecutionService.cs`, `src/backend/FinancialCopilot.Application/AI/Orchestration/TechnicalOverview/TechnicalScreenCapability.cs` (`GaugeRatios`)

## Story

As a user asking «P/E زیر ۸ و حجم دو برابر میانگین ۲۰ روز», I get the shares that pass both conditions, not an empty answer.

## Context

Prod turn 2026-12-16 10:19 UTC: route `semantic:stock_screening`, plan PE_TTM < 8 + expression `volume > 2 * avg(volume, 20)`;
result 0 of 4,852, expression evaluated on 0 symbols. `DerivedMetrics` holds no PE_TTM rows in production, so the P/E
condition removed every company before the expression ran. The technical screen (F199) already reads P/E/P/S from the
stored valuation gauges (`TechnicalScreenCapabilityExecutor.GaugeRatios`), but a question without a list word reaches the
general scanner instead.

## Scope

- When a plan needs PE_TTM or PS_TTM (condition or column) and `IGreenValuationSourceReader` is wired, the scanner
  replaces those derived rows by today's gauge value of the company's share, matched by ISIN (lowest InsCode when a
  company has several). Non-positive ratios are left out (no meaningful P/E for a loss-making share), as in F199.
- Same in the Feature 116 sales-growth path (P/E next to sales growth).
- One owner of the ratio mapping: `TechnicalScreenCapabilityExecutor.GaugeRatios`.

## Out of scope

- Answer text of empty expression screens (could state the expression and the not-judged counts; backlog idea).
- Other valuation ratios (P/B etc.) that the gauges do not hold.

## Acceptance criteria

- AC-1: P/E < 8 matches only the share whose gauge P/E is below 8 and positive; the PE column shows the gauge value.
- AC-2: a stored derived PE row is replaced by the gauge value; without a reader the old behaviour stays.
- AC-3: a plan with no ratio does not read the gauges.
- Tests: `ScannerGaugeRatiosTests`. After release: the owner's phrasing returns rows in chat.
