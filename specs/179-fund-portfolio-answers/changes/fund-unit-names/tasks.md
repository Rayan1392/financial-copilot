# Tasks: Fund-unit holding lines get their symbol (BUG-114)

Status: Gate A: Approved by Kamran on 2026-12-06 (OQ-396 a) . Gate B: Approved by Kamran on 2026-12-06

## Feature Folder

`179-fund-portfolio-answers/changes/fund-unit-names`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On: none.
- [x] Read `user-story.md`, the design proposal and the referenced code.
- [x] No open question blocks this spec (OQ-396 answered a at Gate A).

## Implementation Tasks

### 1. Domain (pure)

- [x] T1 `FundUnitName.Core(string? name)` → `IReadOnlySet<string>`: normalize; split on space - – _ . ( ) / ،; drop the
      unit-class tail (عادی، واحد/واحدهای عادی (صندوق)); drop framing words; drop a last one-letter type word. Plus
      `FundUnitName.IsPreferredUnit(name)` for a «ممتاز» tail.
- [x] T2 Unit tests for `Core` (reported names, word order, empty core) and `IsPreferredUnit`.

### 2. Application

- [x] T3 `FundSecurityMatchIndex`: index catalog `IRT…` rows by core key (sorted words joined); `FundUnitByCore(core)`
      decides one security with `WithoutBoardVariantsAndRights`.
- [x] T4 `ResolveFundUnit`: a «ممتاز» line → review (deviation: its own reason `preferred-unit`, labelled «واحد ممتاز صندوق؛
      واحد معاملاتی نیست» in the backfill table, instead of NoCandidate, so the admin sees why); registered fund whose NameInReports / OfficialName /
      alias core equals the line's core; then `FundUnitByCore`; then today's rules. Several → SeveralCandidates.
- [x] T5 Resolver tests for acceptance criteria 1–7 (live preview and backfill share the resolver).

### 3. Docs

- [x] T6 `specs/bugs.md` BUG-114 status; CHANGELOG [Unreleased] Persian line; resolver summary comment updated.

## Definition Of Done

- [ ] Build green, unit tests green with no failure outside `specs/test-baseline.md` (known environment-only failures:
      Feature141DeveloperUat ×2, Telegram089 ×2).
- [ ] Acceptance criteria 1–7 covered by tests.
- [ ] PR to develop; after release the owner runs the «تطبیق اقلام بی‌نماد» dry run and checks the «واحد صندوق» rows.
