# Tasks: Typed «… را تفسیر کن» (BUG-135)

Status: Approved (Gates A+B, Kamran, 2026-12-08)

- [x] T1 `CanonicalizeV2` reads the whole word «تفسیر» as «تحلیل».
- [x] T2 `LooksLikeQuarterlyReportTableQuery` counts «تفسیر» as an analysis cue.
- [x] T3 Regression tests `InterpretWordingBug135Tests` (AC-1..AC-3).
- [x] T4 `specs/bugs.md` BUG-135 row; CHANGELOG `[Unreleased]` Fixed line.
- [x] T5 Unit test suite run (AC-4).

## Definition of done

- [x] Build green, tests green outside `specs/test-baseline.md`, acceptance criteria met.
