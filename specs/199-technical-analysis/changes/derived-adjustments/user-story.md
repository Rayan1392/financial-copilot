# User Story: BUG-158 — adjustment factors from the base-price chain

## Feature Folder

`199-technical-analysis/changes/derived-adjustments`

## Layers / Area

Layers: backend
Area: FinancialData | Scanner

## Priority

P0

## Complexity

M

## Depends On

199 phase 0 B3–B7 (adjusted bars), 169 (price adjustment events)

## References

- `specs/199-technical-analysis/changes/derived-adjustments/design-proposal.md` (approved at Gate A 2026-12-16)
- `docs/technical-analysis.md` (bars, flags, switches)
- Code: `Domain/Financial/MarketPrices/Adjustments/BackwardAdjustment.cs`, `Domain/Financial/MarketPrices/Technical/TechnicalBarBuilder.cs`,
  `Domain/Financial/MarketPrices/Technical/DailyBar.cs` (`BarFactFlags`), `Application/FinancialData/Technical/Bars/AdjustedBarRefresher.cs`,
  `Infrastructure/Financial/Technical/EfCoreAdjustedBars.cs`, `API/Controllers/AdminTechnicalDataController.cs`
- Data model: `DailyInstrumentTrades` (`ClosingPrice`, `PriceYesterday`), `PriceAdjustmentEvents`, `AdjustedDailyBars` (generations)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user asking for technical screens (RSI, crossings, distance from averages),
I want adjusted prices that follow capital increases and fund unit splits,
so that a share is not reported oversold or crossing because of a corporate action.

## Business Context

On 2026-12-15 all 6 «RSI زیر ۳۰» answers and 4 of 8 golden crosses were false because adjusted bars kept factor 1
across capital increases and unit splits. The same bars feed the card, the radar, the ready filters, the scanner's
adjusted basis and MCP `priceBasis: adjusted`.

## Scope

- One domain rule that derives adjustment events from the base-price chain over the whole stored history, zero-trade
  days included, and merges them with TSETMC AdjPrice events (OQ-554).
- Technical bars use it behind a switch; a new fact flag marks derived events.
- A read-only per-instrument view and a whole-market dry-run section in the coverage report, so the owner sees
  the effect before turning the switch on.

## Out Of Scope

- Feature 169 `AdjustedPriceService` (option volatility, admin adjusted-price view) — later change (OQ-555).
- Codal capital-increase notices as a cross-check (backlog).
- The routing issues found in the same test (separate bugs).

## Functional Requirements

1. For each stored day t after the first (zero-trade days included), when `PriceYesterday(t)` < `Close(t−1)` × (1 − 0.5%)
   and ≥ 1% of it, a **derived event** with ex-date t and factor `PriceYesterday(t) ÷ Close(t−1)` (6 significant digits).
2. An applied AdjPrice event whose ex-date has a derived event within tolerance (0.1%, at least 1 rial) is one event:
   the AdjPrice factor is used, marked confirmed.
3. An applied AdjPrice event with no supporting gap: if the instrument has `PriceYesterday` on the days around its
   ex-date, it is **not** applied to bars and is listed as unsupported; if those days have no `PriceYesterday`, it is applied.
4. A gap on one of the 2 newest stored days stays provisional (defect `ProvisionalAdjustment`, as today); older ones
   are facts (`BarFactFlags.DerivedAdjustment`) and do not make indicators unreliable.
5. ~~Ratios above 1 are never applied from the chain (OQ-204).~~ Changed after the prod dry run (2026-12-16, OQ-558,
   answered by the owner 07:31 UTC: yes): a raised base price (ratio above 1.005, at most 20) is applied too — it is the
   exchange correcting an earlier base price (غپینو 2026-05-20 970 → 2026-05-21 3,066).
5a. Dry-run fixes (2026-12-16): a published event that the base price of its ex-date confirms is kept even below the
   0.5% threshold (small dividends); a base price counts only when the day's close and the next stored close are within
   10× of it (TSETMC placeholders such as 1 rial, ومشان 2019-04-08); duplicate published rows apply once.
6. Volume (OQ-557): a derived factor ≤ 0.8 (capital increase or unit split) also adjusts volume (volume ÷ factor);
   above 0.8 (dividend size) volume stays raw and is flagged `VolumeUnadjusted` for 20 days, as today.
7. Switch `TechnicalBars__DerivedAdjustments` (set directly in `.env`, like `TechnicalBars__Enabled`; default **false**). Off = today's
   behaviour exactly. On → the next nightly writes a new generation for every instrument whose factors change.
8. Read-only `GET api/v1/admin/technical-data/adjusted-bars/{insCode}/adjustments`: derived events, AdjPrice events
   (used / confirmed / unsupported), and per event the factor before and after, computed whatever the switch.
9. The coverage report (existing admin POST/GET `technical-data/coverage`) gains a section per class: instruments whose
   factors would change, derived events, unsupported AdjPrice events, days with no `PriceYesterday`.

## Data / Schema

No migration. `BarFactFlags.DerivedAdjustment` is a new bit in the existing int column. Bar `DataVersion` prefix
`v2` → `v3` when the switch is on (flags change), so the first nightly after turning it on re-writes every instrument once.

## Acceptance Criteria

- AC-1 Golden cases (unit tests from TSETMC values read 2026-12-15): تپسی factor 0.149817 at 2026-11-09; طلا 0.0999998 at
  2026-11-02; سها 0.00999972 at 2026-11-15; جوین 0.921630 at 2026-11-23 and 0.290249 at 2026-11-24, and the AdjPrice
  event dated 2026-12-08 not applied.
- AC-2 فولاد: the 12 known factor changes stay the same (± 0.1%) with the switch on.
- AC-3 Switch off: bars and DataVersion are byte-identical to today's for the existing tests.
- AC-4 On prod after the owner turns the switch on and the nightly + 60-day snapshot run: تپسی RSI14 matches an
  independent recompute from TSETMC prices; the «RSI زیر ۳۰» list no longer contains تپسی, طلا, سها, جوین.
- AC-5 The adjustments view and the coverage section return without error on prod; numbers reviewed by the owner
  before the switch.

## Assumptions

- TSETMC sets the base price to the previous close except on a corporate action (seen on every case checked).
- Stored `PriceYesterday` is filled for most of the history; checked per period in the coverage section (FR-9).
