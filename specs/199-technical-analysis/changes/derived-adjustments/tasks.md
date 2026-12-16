# Tasks: BUG-158 — adjustment factors from the base-price chain

Status: **Gate B pending.** Gate A approved 2026-12-16 04:19 UTC (owner card «تأیید طرح»).

## Feature Folder

`199-technical-analysis/changes/derived-adjustments`

## Tasks

- [ ] 1. Domain `BaseGapAdjustmentRules` (next to `BackwardAdjustment`): derived events from the base-price chain, merge with
      AdjPrice (confirmed / unsupported / applied where no `PriceYesterday`), provisional only on the 2 newest days. Unit tests
      AC-1 with the golden values.
- [ ] 2. `TechnicalBarBuilder` uses it when the switch is on: factors, `BarFactFlags.DerivedAdjustment`, volume factor for
      factors ≤ 0.8 (OQ-557). DataVersion `v3` when on. Tests AC-2, AC-3.
- [ ] 3. Switch `TechnicalBars:DerivedAdjustments` (`TECHNICAL_BARS_DERIVED_ADJUSTMENTS`, default false) in options,
      `.env.example`, compose.
- [ ] 4. Read-only `GET technical-data/adjusted-bars/{insCode}/adjustments` (FR-8).
- [ ] 5. Coverage report section (FR-9) + a line in the admin «پوشش» tab.
- [ ] 6. Docs: `docs/technical-analysis.md` (adjustment source, switch, runbook: report → switch on → nightly → «اجرا با ۶۰ روز گذشته»),
      bugs.md status, CHANGELOG Fixed line (shipped with the release; the switch is turned on right after deploy).
- [ ] 7. Build and tests green outside `specs/test-baseline.md`; PR; merge into develop.

## After release (owner, with me reading results)

1. «ساخت گزارش پوشش» → I read the new section and list the changes for the owner.
2. Owner sets `TECHNICAL_BARS_DERIVED_ADJUSTMENTS=true`, `docker compose up -d api worker`.
3. «تازه‌سازی کامل» (or the nightly), then «اجرا با ۶۰ روز گذشته». I check AC-4.

## Definition Of Done

- [ ] Tasks 1–7 done; AC-1..AC-3 by tests; AC-4..AC-5 on prod.
