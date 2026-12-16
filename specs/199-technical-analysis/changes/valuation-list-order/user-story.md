# Change: valuation list ordered by its ratio

Status: Gate A and Gate B approved by Kamran on 2026-12-16 09:14 UTC (decision card «فهرست P/E و P/S بر اساس خود نسبت مرتب شود؟» → «بله، P/E از کم به زیاد»).

## Feature Folder   `199-technical-analysis`
## Layers / Area    backend · Scanner
## Priority         P2
## Complexity       S
## Depends On       None
## References       `Application/AI/Orchestration/TechnicalOverview/TechnicalScreenCapability.cs` (`ValuationListAsync`), `Application/FinancialData/Technical/Screen/TechnicalScreenQuery.cs`

## User Story

As a user who asks «سهم‌های با P/E زیر ۸», I want the cheapest shares first, so that the first page answers the question.

## Scope

- A P/E-only or P/S-only list («سهم‌های با P/E زیر X» / «بالای X») is ordered by its first ratio: smallest first for
  «زیر», largest first for «بالای». Ties keep the declared order (event age, technical summary, symbol).
- `TechnicalScreenRequest.SymbolOrder` carries the key; technical and combined screens are unchanged.

## Acceptance Criteria

- [x] AC-1: «P/E زیر ۸» lists the lowest P/E first; «P/E بالای ۳» the highest first (`TechnicalScreen199Tests.Valuation_list_is_ordered_by_its_ratio_not_by_the_technical_summary`).
- [x] AC-2: Technical and combined screens keep their order (existing tests).
