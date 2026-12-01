# Hotfix: Near-Zero Theoretical Price Overflow (BUG-070)

Status: Gate A: Approved by the owner on 2026-12-01 («Gate A و B تأیید، ۱ ریال درست است»)

## Feature Folder   `172-option-screening-and-iv-history/changes/fix-near-zero-theoretical-price-overflow`
## Layers / Area    backend (Domain) · FinancialData
## Priority         P0
## Complexity       S
## Depends On       170, 172 (released)
## References       `specs/bugs.md` BUG-070, BUG-068, BUG-071; `specs/170-option-contract-analytics/user-story.md` requirement 2

## Discovery

- Owner's production run of `POST /api/v1/admin/options/analytics/snapshot` (trading date 2026-11-30): 9 underlyings
  failed with `OverflowException: Value was either too large or too small for a Decimal.` (اخابر, شستا,
  وبصادر, ...). They have no snapshot row, so a screen of اخابر can find nothing even with the switch on.
- Cause: without a market price, `ContractAnalyticsCalculator` uses the theoretical value as the price when it is `> 0`.
  A far out-of-the-money contract near expiry has a theoretical value such as 1e-67 rial, so `spot ÷ price` is about
  1e70, which the payload mapper cannot convert to `decimal`. One such contract fails its whole underlying.
- Reproduced at the Domain, calculator and snapshot use case levels with the production message.
- The same code serves the contract-analysis answer and the chain API (live since v1.43.0): they fail the same way. A
  value that still fits is meaningless: 11,000 strike, 1 day, spot 10,000 gives a leverage of 13,476,744,092.89.
- Not affected by this path: the backfill and the market leverage (they use a real positive price).

## Design

D1. The theoretical value stands in for a missing market price only when it is at least 1 rial
(`ContractAnalyticsCalculator.MinimumModelPrice`). Below that, break-even, distance, leverages and position value are
"no price", the existing reason code and text. The theoretical value itself, Greeks and intrinsic value are unchanged.
OQ-240 asks the owner to confirm 1 rial. No material design change: no payload, route, database or text change.

## Plan

1. `ContractAnalyticsCalculator.cs`: the constant and one comparison.
2. Unit tests: the snapshot of an underlying with such a contract (calls and puts; fails before, passes after) and the
   calculator boundary (below and at 1 rial).
3. E2E test: the three guide questions reach `option_screen` with the switch on (no test covered this route).
4. Full unit, architecture and affected integration tests; CHANGELOG `Fixed` line; release as a PATCH.

## Acceptance criteria

- AC-01: an underlying with a near-zero theoretical contract stores a row for every live contract and has no failure.
- AC-02: contract analysis of such a contract answers, with "no price" for the figures that need one.
- AC-03: figures of contracts with a market price, or a theoretical value of at least 1 rial, do not change.
- AC-04: the three guide questions are answered by `option_screen` when its switch is on.
- AC-05 (owner, production): the snapshot rerun reports no overflow and «اختیار خریدهای اخابر با اسپرد کمتر از ۵٪» answers.

## Risks and rollback

No migration and no configuration. Rollback is the previous image. Until the next end-of-day run or a manual rerun,
the nine underlyings stay without rows.

## Out of scope

BUG-068 (message when the screen is off), BUG-069 (English clarification), BUG-071 (misleading empty answer) and the
isolation of a failing contract inside its underlying. Each needs its own approval.

## Verified in an isolated worktree on v1.44.0 (nothing changed in the main tree)

New snapshot tests: 3 of 7 fail before and all 7 pass after. Option unit tests 777/777. Route test 3/3.
