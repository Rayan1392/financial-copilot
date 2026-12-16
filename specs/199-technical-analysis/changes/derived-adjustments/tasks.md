# Tasks: BUG-158 — adjustment factors from the base-price chain

Status: **Gate B approved 2026-12-16 04:35 UTC (owner card «تأیید برنامه»; OQ-557 as proposed).** Gate A approved 2026-12-16 04:19 UTC (owner card «تأیید طرح»).

## Feature Folder

`199-technical-analysis/changes/derived-adjustments`

## Tasks

- [x] 1. Domain `BaseGapAdjustmentRules` (next to `BackwardAdjustment`): derived events from the base-price chain, merge with
      AdjPrice (confirmed / unsupported / applied where no `PriceYesterday`), provisional only on the 2 newest days. Unit tests
      AC-1 with the golden values.
- [x] 2. `TechnicalBarBuilder` uses it when the switch is on: factors, `BarFactFlags.DerivedAdjustment`, volume factor for
      factors ≤ 0.8 (OQ-557). DataVersion `v3` when on. Tests AC-2, AC-3.
- [x] 3. Switch `TechnicalBars:DerivedAdjustments` (default false) in `TechnicalBarsOptions`; set in `.env` as
      `TechnicalBars__DerivedAdjustments=true` like `TechnicalBars__Enabled` (no compose mapping needed, `env_file`).
- [x] 4. Read-only `GET technical-data/adjusted-bars/{insCode}/adjustments` (FR-8).
- [x] 5. Coverage report section (FR-9) + sub-tab «تعدیل از قیمت دیروز» in the admin «پوشش» tab.
- [x] 6. Docs: `docs/technical-analysis.md` (adjustment source, switch, runbook), bugs.md status. Deviation: the CHANGELOG
      Fixed line is held in the PR body until the owner turns the switch on (project rule: no line while off).
- [x] 7. Build and tests green outside `specs/test-baseline.md`; PR; merge into develop (PR 211, 218, 221).

- [x] 8. Dry-run fixes from the first prod report (2026-12-16, PR after 211): confirmed small dividends kept, placeholder
      base prices ignored, raised base prices applied (OQ-558, owner yes 2026-12-16 07:31 UTC). Tests in
      `DerivedAdjustments199Tests` (16).
- [x] 9. Second prod dry run (v1.118.0, 2026-12-16 08:19 UTC): sparse instruments (نبورس 41 days in nine years, کبورس)
      produced many small gaps and raises because the previous stored close was not the exchange's base. After missed
      market days only a drop ≤ 0.8 is read; published events there apply as published. Test in `DerivedAdjustments199Tests`.

## After release (owner, with me reading results)

1. «ساخت گزارش پوشش» → I read the new section and list the changes for the owner.
2. Owner sets `TECHNICAL_BARS_DERIVED_ADJUSTMENTS=true`, `docker compose up -d api worker`.
3. «تازه‌سازی کامل» (or the nightly), then «اجرا با ۶۰ روز گذشته». I check AC-4.

Done 2026-12-16: switch on in prod (v1.119.0), full refresh 13:20–13:50 UTC (2,163 bars flagged DerivedAdjustment),
60-day run started 14:05 UTC. Checked: تپسی factor 0.150 before 2026-11-09, daily RSI14 99.8 on 12-15 (every day since
the reopening closed higher); جوین factor 0.268 (dividend × capital increase); سها RSI 88.7, طلا 42.4, none under 30.
فولاد now carries the 2020, 2021 and 2022 capital increases from the base-price chain. CHANGELOG Fixed line added.

## Definition Of Done

- [ ] Tasks 1–7 done; AC-1, AC-3 by tests (`DerivedAdjustments199Tests`); AC-2 (فولاد 12 factors) checked on prod with the
      adjustments view (no فولاد fixture here); AC-4..AC-5 on prod.
