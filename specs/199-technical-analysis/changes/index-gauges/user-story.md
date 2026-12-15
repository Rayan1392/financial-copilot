# User Story: Feature 199 change — technical gauges for market indices

## Feature Folder   `199-technical-analysis/changes/index-gauges`
## Layers / Area    backend · frontend · FinancialData · AI
## Priority         P2
## Complexity       M
## Depends On       199-technical-analysis phase 0 and phase 1 (engine, snapshots, overview card)
## References       `specs/199-technical-analysis/design-proposal.md` §4.7 (Gate A, 2026-12-11), OQ-493 (indices in a later slice), `docs/technical-analysis.md`

Status: **Proposed — awaiting Gate B.** The design (§4.7) was approved at Gate A; OQ-493 moved indices out of phase 1.

## Story

As an investor I want «تحلیل تکنیکال شاخص کل» (and the equal-weight, Farabourse and industry indices) to show the same
three gauges, pivots and crossings as a share, so that I can read the market's technical state, not only one symbol's.

## Context

- Indices are 122 instruments in the analysed universe. They have no adjusted bars, because the bar build reads
  `DailyInstrumentTrades`; index values live in `DailyIndexSnapshots` (value, high, low, change; **no open, no volume**).
  History since 1395 was stored by the phase-0 backfill; the June 2026 tenfold-lower rows were fixed (BUG-147).
- The engine already runs without volume (`hasVolume: false`): MFI, VWMA, OBV, RVOL are "not applicable" and the gauge
  coverage counts only applicable votes.
- No price band, queue or capital adjustment applies to an index.

## Scope

1. **Index bars.** A nightly build reads `DailyIndexSnapshots` (preferred provider first, as for trades) into the same
   bar store with close = value, high/low as stored, open unknown, no volume; flags: missing high/low, close outside the
   day's range (fact). No adjustment factors (factor 1).
2. **Index snapshots.** The snapshot run builds daily and weekly snapshots and crossings for indices with
   `hasVolume: false`; an index is eligible when it has enough bars (no trading-days or value rule).
3. **Overview card.** «تحلیل تکنیکال شاخص کل / هم‌وزن / فرابورس / شاخص صنعت X» resolves the index and shows the card,
   with a line that volume-based indicators do not apply to indices. Same price as a share overview (1 credit).
4. **Radar.** The market radar gets one line on the total index («شاخص کل: گیج خلاصه …، تقاطع …»).
5. **Not in share lists.** Technical screens and the scanner keep indices out of share and fund lists.
6. **Switch.** `TechnicalAnalysis__IndexOverviewEnabled` (default off); the CHANGELOG line waits until it is on.

## Out of scope

Index screens («شاخص‌های صنعتی با گیج مثبت»), intraday index values, index patterns.

## Acceptance Criteria

1. After one nightly run, the total index (TEDPIX) has daily bars back to 1395 with no tenfold jumps, and a daily and a
   weekly snapshot on the newest market day.
2. «تحلیل تکنیکال شاخص کل» shows three gauges, monthly pivots and the latest crossings; MFI/VWMA/OBV/RVOL show "not
   applicable", and the coverage text counts only applicable votes.
3. The card's values match an independent recompute from the stored index values (as done for فولاد).
4. No index appears in a technical screen, radar share list or scanner result.
5. With the switch off, index questions get today's answer (no card, no charge).

## Assumptions

- Stored index high/low are good enough for pivots and Ichimoku (checked on TEDPIX before the switch goes on).
- Industry indices are found by their TSETMC names (e.g. «شاخص خودرو»); a name that matches several asks which one.
