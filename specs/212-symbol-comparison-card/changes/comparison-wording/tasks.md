# Tasks: Comparison wording, clickable symbols, honest unavailable cells

Status: Gate A and Gate B approved by Kamran on 2026-12-16 17:57 UTC (card «بله، کارت مقایسه با همان هزینه»; clickable names asked by the owner 17:57 UTC) — implemented

## Feature Folder

`212-symbol-comparison-card/changes/comparison-wording`

## Implementation Tasks

- [x] `SymbolComparisonIntentRules.Words` strips one leading or trailing comparison wording.
- [x] `SymbolActionsMenu` takes `onAsk` (same chat, starts with the symbol card) and `side`.
- [x] `SymbolComparisonCard` takes `symbolMenu` (render prop, so the picture and fixture stay hook-free); message list wires it.
- [x] Unavailable cells say «فعلاً در دسترس نیست».
- [x] OQ-573 revised; BUG-165 recorded; CHANGELOG [Unreleased] lines.

## Tests

- [x] `SymbolComparison212Tests` (53).
- [x] Vitest `symbol-comparison-card.test.tsx` (unavailable label, menu from name); browser check.
