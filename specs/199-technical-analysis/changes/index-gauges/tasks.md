# Tasks: Feature 199 change — technical gauges for market indices

Status: **Gate B approved 2026-12-15 15:23 UTC (owner card, «Approve the plan»).** Design §4.7 approved at Gate A.

## Feature Folder

`199-technical-analysis/changes/index-gauges`

## Tasks

- [~] 1. Data check: TEDPIX, equal-weight and two industry indices — row count per year, missing high/low, jumps over 10%
      in one day (report in the PR). Code side done (index bars build from the stored values); the per-year report is
      read on prod after release from the bar view of TEDPIX (admin «اسنپ‌شات‌ها» / adjusted-bars), before the switch.
- [x] 2. Index bar build from `DailyIndexSnapshots` into the bar store (open unknown, no volume, factor 1), behind the
      existing nightly bar switch; DataVersion records the source.
- [x] 3. Snapshot run for indices with `hasVolume: false`; eligibility = enough bars only.
- [x] 4. Overview: index resolver (total, equal-weight, Farabourse, industry indices by name; ambiguous → ask), card note
      on volume indicators, switch `TechnicalAnalysis__IndexOverviewEnabled` (off).
- [x] 5. Radar line for the total index; screens and scanner keep indices out (test).
- [~] 6. Tests: bar build, no-volume rating coverage, resolver, AC-4; independent recompute of TEDPIX values.
      Done: `IndexGauges199Tests` (bars, rule, lookup, screens/radar exclusion, switch), gate test in
      `Feature150UnavailableTopicTests`, index card in `TechnicalSnapshot199Tests`, radar line in the web card test.
      Left: TEDPIX values against TradingView on prod (with task 1).
- [x] 7. Docs: `docs/technical-analysis.md`, `.env.example`, compose; the /technical-guide paragraph and the CHANGELOG line are held until the switch is on.

## Definition Of Done

- [ ] Build and tests green outside `specs/test-baseline.md`, architecture tests included.
- [ ] AC-1..AC-5 checked on prod after release (switch on by the owner).
