# Tasks: Symbol card and comparison card v2

Status: Gate A and Gate B approved by Kamran on 2026-12-16 21:38 UTC (card «تأیید طرح و برنامه») — implemented

## Feature Folder

`156-symbol-snapshot-default-card/changes/card-v2`

## Implementation Tasks

- [x] Contracts `SymbolSnapshotValuation` / `SymbolSnapshotRatio` / `SymbolSnapshotEquilibrium`; `SymbolSnapshotResult.Valuation` (optional).
- [x] `SymbolSnapshotUseCase` section `valuation` (one gauge read for Pe, Ps, Equilibrium; own timeout from the caller token).
- [x] Quarterly non-EPS rows → billion toman (`ToBillionToman`, «میلیارد تومان»).
- [x] `SymbolComparisonColumnReader` takes P/E from the snapshot valuation (`PeOf`).
- [x] Text composers: equilibrium line under price, «ارزش‌گذاری» block, P/S in comparison text.
- [x] `CreditsPerAnswer` 3 → 5 (comparison follows).
- [x] Picture: `IAnswerPictureSourceReader` + `EfCoreAnswerPictureSourceReader`, `AnswerPictureBillingPolicy` N-symbol statuses, API `MessageId` / `Credits`.
- [x] Web: equilibrium line + valuation section (`symbol-snapshot-card-view.tsx`), comparison rows, `symbolComparisonPicture`, `pictureMessageId` / `pictureCredits` on `AnswerActions`.
- [x] CHANGELOG [Unreleased] lines; OQ-595..597.

## Tests

- [x] Unit: `SymbolSnapshot156Tests` CardV2_* and `SymbolComparison212Tests` (295 green in the filter; full suite only baseline failures).
- [x] Vitest symbol cards + answer actions (65 green).
- [x] Browser checks `test:symbol-snapshot-browser`, `test:symbol-comparison-browser`; evidence in `evidence/` here and in `212-symbol-comparison-card/changes/card-v2/evidence/`.
