# Design Proposal: previous-year bars of the sales chart (BUG-060)

Status: Gate A and Gate B: Approved by the owner on 2026-11-30

The owner agreed on 2026-11-30 to fix BUG-060 as a separate small change and approved both gates together.

Layers: backend · Area: FinancialData · Complexity: S · Depends On: 076, 077

## Problem

`MonthlyActivityTrendQueryUseCase.BuildChartPoints` fills the previous-year bar of a month with
`previousSnap?.SameMonthPreviousYearSalesAmount ?? previousSnap?.MonthlySalesAmount`. `previousSnap` is already the
snapshot of the previous year, so its `SameMonthPreviousYearSalesAmount` belongs to the year before that. Not visible
today (no 1404 snapshot has that value). From the first 1406 report, the 1405 bars would show 1404 sales. Telegram
pictures and channel posts draw the same points.

## Design

Use `previousSnap?.MonthlySalesAmount` only. No contract, migration, snapshot or frontend change.

## Scope

In: this expression and a regression test on the real use case. Out: the replica of the method in
`MonthlyActivityTrend077Tests.cs` (it already uses the correct value), and the quantity chart change.

## Verification

Test on the real use case (pattern: `MonthlyActivityTrendStaleComparisonBug076Tests`): snapshots of 1404, 1405 and 1406
with different sales; the 1405 bar shows 1405 sales. It must fail before the fix. A second case with 1404 and 1405 only
gives the same output before and after the fix.

## Risks

Low. Output changes only where the previous-year snapshot stores its own previous-year value. Rollback: revert the commit.
