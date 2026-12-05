# Change: holdings without trading-board variant symbols (BUG-106)

Status: Gate A and Gate B approved by the owner together on 2026-12-05 (decision card «تأیید Gate A و B با هم»); implemented 2026-12-05

## Feature Folder   `182-major-shareholders-answers/changes/holdings-trading-board-variants`
## Layers / Area    backend · FinancialData
## Priority         P1
## Complexity       S
## Depends On       182 `holder-holdings` (released v1.56.0)
## References       `specs/182-major-shareholders-answers/changes/holder-holdings/user-story.md`, `src/backend/FinancialCopilot.Infrastructure/Financial/Ingestion/Shareholders/EfCoreShareholderHoldingsReader.cs`, `src/backend/FinancialCopilot.Domain/Financial/Shareholders/MajorShareholding.cs` (`OrdinaryShareIsin`)

## Defect

Owner, 2026-12-05, v1.56.0: «تامین اجتماعی در کدام شرکتها سهامدار عمده است؟» lists شستا, شستا۲, شستا۴, ذوب۲, ذوب۴,
زپارس, زپارس۲, زپارس۳, فسبزوار۳ … Only the main symbol (شستا, ذوب, زپارس) should appear.

## Cause

TSETMC lists one company share on several trading boards (block, wholesale, negotiated) as separate instruments
whose symbol is the main symbol plus a digit (شستا۲, ذوب۴). They pass `OrdinaryShareIsin` (IRO1/3/5/7), are active,
and feature 181 stores a major-shareholder list for each. `EfCoreShareholderHoldingsReader` keeps one row per
instrument code, so the same company holding appears once per board. The holder's total value also counts each
board, so the ranking of holders is inflated.

## Proposed correction (no material design change)

1. Domain rule `TradingBoardVariant` next to `OrdinaryShareIsin`: an instrument is a trading-board variant of another
   when its symbol is the other's symbol followed only by digits (Persian or Latin, after the existing symbol
   normalisation) and both are the same issuer (ISIN characters 5–8 equal, or the same catalog company).
2. The holdings reader drops every active ordinary instrument that is a variant of another active ordinary instrument
   before reading lists, so rows, values and the holder's total come from the main symbol only.
3. When only a variant exists in the catalog (no active main symbol), it is kept as today, so no holding disappears.

Out of scope (backlog): feature 181 still fetches and stores lists for the variants (extra TSETMC calls); the forward
question «سهامداران عمده شستا۲» is unchanged.

## Acceptance criteria

- AC-1: For a holder of شستا, شستا۲ and شستا۴, the card shows one row, شستا, with شستا's list, percent, shares and value.
- AC-2: The holder's total value counts that company once.
- AC-3: A variant whose main symbol is not active in the catalog still shows.
- AC-4: A symbol that ends in a digit but whose prefix symbol belongs to another issuer is not dropped.
- AC-5 (owner, after release): the question in the report shows no numbered symbols.

## Plan (Gate B)

Done items are ticked; verification: Release build 0 warnings; unit tests 6575 passed (4 known in `specs/test-baseline.md`), `TradingBoardVariant106Tests` 12/12; `ShareholderHoldings182PostgreSqlTests` 3/3 on PostgreSQL 16; architecture 45/45.

- [x] 1. `TradingBoardVariant` in `Domain/Financial/Shareholders` with unit tests (AC-3, AC-4 cases).
- [x] 2. `EfCoreShareholderHoldingsReader.LoadCurrentAsync`: select `InstrumentIsin`, filter variants via the rule.
- [x] 3. Tests: unit tests of the rule and the reader's selection; PostgreSQL integration test with شستا/شستا۲/شستا۴ (AC-1–AC-3).
- [x] 4. `specs/bugs.md` BUG-106 row, CHANGELOG `Fixed` line in Persian, Release build and tests, PR to develop, release
   as a PATCH under the standing permission, tag commands to the owner.
