# Tasks: Market value on the symbol card and the comparison card

Status: Gate A and Gate B approved by Kamran on 2026-12-16 18:27 UTC (card «بله، به میلیارد تومان») — implemented

## Feature Folder

`156-symbol-snapshot-default-card/changes/market-value`

## Implementation Tasks

- [x] `EligibleSymbol.CompanyId`; `ISymbolShareCountReader` + `IssuedShareCountSymbolReader` (reuses `EfCoreIssuedShareCountReader`).
- [x] `SymbolSnapshotPrice.MarketValueRials` (+ `MarketValueBillionToman`), section `market_value` after the price.
- [x] Text line in the symbol card and comparison texts.
- [x] Web: line in `SymbolSnapshotCardView`, row in `SymbolComparisonCard`, `marketValueBillionToman` helper.
- [x] CHANGELOG [Unreleased] line; OQ-580/581.

## Tests

- [x] `SymbolSnapshot156Tests` market value cases (65 green).
- [x] Vitest snapshot + comparison card (23 green); both browser checks.
