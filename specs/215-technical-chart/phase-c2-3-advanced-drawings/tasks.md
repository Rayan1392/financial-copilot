# Tasks: Advanced manual chart tools

Status: Gate A approved by Kamran on 2026-12-18 — implementation under verification, Gate B approved by Kamran on 2026-12-18

## Feature Folder

`215-technical-chart/phase-c2-3-advanced-drawings`

## Before Starting

- [x] Record Gate A against 7459340b. Inspect DrawingSession, KLine adapter, ChartDocument, ChartLayoutService and LayoutAnchors on develop 5eeb86d9.
- [x] Record explicit Gate B before implementation. Recheck upstream, open questions, dependency status and baseline. Keep outstanding C2.2 device checks visible. Do not assume its production flag is enabled.

## Implementation Tasks

### 1. Contracts and backward compatibility (AC09–12)

- [ ] Freeze representative v1 layouts and malformed, mixed v2 and future-version fixtures. Define matching TS/C# validators and version-aware serialization. Verify no EF model change.
- [x] Expose advanced capability through chart status independently of cloud layouts. Default TechnicalChart__AdvancedDrawingsEnabled off. Require a compatible server before v2 writes. Handle missing capability on either side.
- [ ] Guard ChartLayoutService reads, autosave, replacement and duplication against incompatible versions, including latest-revision legacy writes. Block editing an unreadable slot before an empty document can be saved. Protect notes from logging and retain C2.2 quotas.
- [x] Dispatch LayoutAnchors checks by tool. Reprice each relevant handle using current evidence, revalidate positions, preserve date-only meaning and return review on ambiguity.

### 2. Geometry and interaction (AC01–08)

- [x] Extend drawings.ts with per-tool point counts, typed payloads, validation and one-step editing. Isolate pure measurement, extension and reward/risk math from chart rendering.
- [x] Implement rectangle, safe plain-text notes, price and date measurements. Count actual loaded session intervals. Avoid keyboard or gesture interference while editing.
- [ ] Implement long/short bands and extension overlays. Test three-point handling separately from parallel channels. Recompute after dragging, zoom, pagination, resize and theme change.
- [x] Add magnet preference and a shared nearest-price function for mouse and touch. Resolve thresholds using CSS pixels at the current scale and preserve free positioning outside the threshold.
- [x] Keep renderer imports in kline-adapter.ts. Update shared drawing-tools.tsx, desktop rail, mobile tray and accessible editing controls. Restore interaction after finish, cancellation and context changes.

### 3. Persistence and rollout (AC08–12)

- [x] Connect layout-writer.ts and layout-panel.tsx to versioned hydration and read-only fallbacks. Commit once on completed edits. Keep drafts, transient labels and device settings out of autosave.
- [ ] Verify both chart routes with layouts off/on and Free/Plus/Pro/Max. Update docs/technical-analysis.md, specs index and Persian Unreleased notes. Document reader-first rollout and rollback with v2 protection.

## Tests

- [ ] Run shared fixture and boundary tests covering all 12 criteria. Include Persian text, half-spaces, literal HTML, precision, zero denominators, missing sessions, wrong tool payloads and blocked device storage.
- [ ] Run PostgreSQL/API tests for stale and legacy clients, duplicate requests, plan expiry, owner isolation, adjusted history, size limits and zero automatic structure billing.
- [ ] Compare Release solution tests, Vitest, ESLint, TypeScript, web and both messenger builds to the same base. Retain the chart bundle guard.
- [ ] Last, run Chrome mouse and touch tests, then authenticated PWA, Telegram and Bale separately. Verify safe areas, keyboard, pinch, both themes, reopening v2 and switching devices. Label unavailable checks explicitly.

## Definition Of Done

- [ ] Link AC01–12 to evidence and record outstanding risks. Verify C2.1 drawings, C2.2 layouts, C3 layers and feature-off behavior before proposing activation.

## Verification on 2026-12-18

- AC01–06 and AC08. The chart Vitest suite passed 91 tests across nine files. Chrome with fixture bars exercised all 13 tools on desktop and emulated touch at device scales 1 and 2. Rapid consecutive mouse placement at the identical note anchor failed without an interval between tools. The test passes with a 550 ms gap. Real toolbar timing, visual precision after zoom and keyboard handling on devices still need review.
- AC07. Unit tests cover thresholds, ties and visible price selection. Blocked storage and live magnet movement at both scales still need checks.
- AC09–12. Release build succeeded. The ChartLayout215 and ChartStructureAccess215 PostgreSQL integration filters passed 28 tests without skips. Check cross-device reopening, all plans and flag combinations with authenticated sessions before enabling.
- Isolated frontend verification. ESLint produced no diagnostics. TypeScript still reports the same 39 errors as the C2.2 baseline. Vite web, telegram-image and telegram-answer-picture built successfully.
- Pending full solution regression, authenticated PWA, Telegram and Bale checks. Keep advanced creation off pending verification.
