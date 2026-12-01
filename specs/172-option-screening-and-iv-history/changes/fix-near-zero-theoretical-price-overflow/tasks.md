# Tasks: Near-Zero Theoretical Price Overflow (BUG-070)

Status: Gate B: Approved by the owner on 2026-12-01 («Gate A و B تأیید، ۱ ریال درست است»; the commit, prod merge and tag were authorized by the owner in the same conversation)

## Feature Folder

`172-option-screening-and-iv-history/changes/fix-near-zero-theoretical-price-overflow`

## Tasks

- [x] 1. `ContractAnalyticsCalculator`: `MinimumModelPrice` (1 rial, OQ-240).
- [x] 2. Unit tests: snapshot with a near-zero theoretical contract; the 1 rial boundary; no leverage above the share price.
- [x] 3. E2E test: the three guide questions reach `option_screen`; after a snapshot the screen answers with contracts.
- [x] 4. Full unit, architecture and affected integration tests; no failure outside `specs/test-baseline.md`.
  Unit: the 28 known failures only (5,240 run). Architecture 33/33. Option integration tests green after correcting two
  stale expectations (BUG-072, also red on clean v1.44.0).
- [x] 5. CHANGELOG `Fixed` line and PATCH release.
- [x] 6. AC-05 (owner, production): snapshot rerun without overflow; the اخابر screen answers.
  Snapshot rerun by the owner on v1.44.1 (trading date 2026-11-30): 31 underlyings, 0 failed, 1 skipped, 1,938 contracts,
  686 inserted, 1,252 unchanged. Without implied volatility: 1,316 = 1,236 with no market price + 77 below the
  discounted intrinsic value + 3 above the volatility range; 622 of the 702 priced contracts are solved. The owner
  confirmed on 2026-12-01 that both اخابر questions reach the screen in production.
