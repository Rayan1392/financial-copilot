# Tasks: previous-year bars of the sales chart (BUG-060)

Status: Gate A and Gate B: Approved by the owner on 2026-11-30

## Before Starting

- [x] Both gates are recorded here and in `design-proposal.md`.

## Implementation Tasks

- [x] 1. Regression test on the real `MonthlyActivityTrendQueryUseCase`; run it and see it fail.
- [x] 2. One-expression fix in `BuildChartPoints`; the test passes.
- [x] 3. Check in the diff and by tests that the 1404/1405 output is unchanged.

## Definition Of Done

- [x] Unit and architecture tests: no failure outside `specs/test-baseline.md`.
- [x] `specs/bugs.md` BUG-060 updated. Separate commit, when the owner asks for a commit.
- [ ] CHANGELOG: a Persian line under «رفع اشکال» when it is released.
