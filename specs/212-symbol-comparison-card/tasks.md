# Tasks: Symbol comparison card

Status: Gate A and Gate B approved by Kamran on 2026-12-16 14:20 UTC (card «تأیید طرح و برنامه», OQ-572..575 as recommended) — implemented

## Feature Folder

`212-symbol-comparison-card`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done (PR 229 merged into develop).
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] No open question in `specs/open-questions.md` blocks this spec.

## Implementation Tasks

### 1. Backend

- [x] Contracts, billing policy and column reader port (`SymbolComparison/SymbolComparisonContracts.cs`).
- [x] Gate rule `SymbolComparisonIntentRules` + chain entry in the dialogue gate after the single-symbol rule.
- [x] Executor (2–3 columns in parallel, overflow reply for 4–6) and column reader (snapshot + P/E vs average).
- [x] Registry entry (`GateRoutedOnly`), route, availability (same as symbol card), `DetectedIntent.SymbolComparison` last.
- [x] Billing hold 3 × columns before reading; settlement `SymbolComparisonAnswered.N`; free overflow / no data.
- [x] Payload plumbing (workflow messages, persistence, runner, API facade, admin chat history).
- [x] Text composer (Telegram/Bale and stored text) and follow-up provider (symbol chips, «تحلیل تکنیکال X», overflow chip).
- [x] Switch `SymbolSnapshot:ComparisonEnabled` in `appsettings.json`.

### 2. Frontend

- [x] Payload types/parser `src/lib/chat/symbol-comparison.ts`, block mapper, message list render.
- [x] `SymbolComparisonCard` component (no horizontal scroll, light/dark).
- [x] Browser check script `npm run test:symbol-comparison-browser` (evidence in `evidence/`).

## Tests

- [x] `SymbolComparison212Tests` (42 tests: words, gate routing with zero model calls, non-routes, billing, executor, column reader, text, follow-ups).
- [x] Vitest `symbol-comparison-card.test.tsx`; browser check 16/16.

## Definition Of Done

- [x] Unit tests green: no failure outside `specs/test-baseline.md` (only the 2 baseline Feature141 failures).
- [x] Frontend: new tests green; `npm run typecheck` adds no type error beyond the baseline.
- [x] Acceptance criteria in `user-story.md` all checked.
- [x] Reference docs updated: `specs/README.md` index entry.
- [x] Persian line under `## [Unreleased]` in `CHANGELOG.md`.
- [x] Open questions OQ-572..575 recorded and answered.
