# Tasks: Green/red equilibrium price band

Status: Gate A and Gate B: Approved by the owner on 2026-12-05 (one combined design-and-plan card in the project thread)

## Feature Folder

`159-capability-source-map-comprehensive-analysis/changes/equilibrium-band-green-red`

## Layers / Area

Layers: frontend · Area: FinancialData

## Change

The owner asked that the «بازهٔ قیمت تعادلی» band use the valuation dials' green/red scale instead of its blue
gradient: green below the midpoint (greener toward the lower bound), red above it (redder toward the upper bound).

- The band's fill is a gradient over the dials' own tokens `--gauge-band-1` … `--gauge-band-6`: bands 1→3 from the lower
  bound to the midpoint, bands 4→6 from the midpoint to the upper bound. The hue switches exactly under the midpoint tick.
- Because the tokens are shared, the band matches the dials in both the dark and the light theme.
- The blue `--gauge-eq-low` / `--gauge-eq-high` tokens had no other user and are removed from `styles.css`.
- Needle, labels, tiles, payload, text answer and billing are unchanged.

## Tasks

- [x] 1. `EQUILIBRIUM_TRACK_BACKGROUND` in `src/frontend/src/components/app/valuation-gauge-cards.tsx`, built from the
  existing `band()` helper; the track uses it.
- [x] 2. Remove `--gauge-eq-*` from both themes in `src/frontend/src/styles.css`.
- [x] 3. Test: `valuation-gauge-cards.test.tsx` asserts the six band tokens and stops, and no `--gauge-eq-` token.
- [x] 4. Browser evidence: `npm run test:valuation-gauges-browser -- --evidence <this folder>/evidence/browser`
  (layouts 430 and desktop-sidebar-1280, both themes, all checks pass); equilibrium-tab screenshots kept in
  `evidence/browser/`.
- [x] 5. CHANGELOG `[Unreleased]` → `Changed`; `specs/README.md` index entry.
