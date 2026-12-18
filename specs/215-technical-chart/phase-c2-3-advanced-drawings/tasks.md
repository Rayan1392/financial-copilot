# Tasks: Advanced manual chart tools

Status: Gate A approved by Kamran on 2026-12-18 — plan proposed, Gate B pending

## Feature Folder

`215-technical-chart/phase-c2-3-advanced-drawings`

## Before Starting

- [x] Record Gate A against 7459340b. Inspect DrawingSession, KLine adapter, ChartDocument, ChartLayoutService and LayoutAnchors on develop 5eeb86d9.
- [ ] Record explicit Gate B before implementation. Recheck upstream, open questions, dependency status and baseline. Keep outstanding C2.2 device checks visible. Do not assume its production flag is enabled.

## Implementation Tasks

### 1. Contracts and backward compatibility (AC09–12)

- [ ] Freeze representative v1 layouts and malformed, mixed v2 and future-version fixtures. Define matching TS/C# validators and version-aware serialization. Verify no EF model change.
- [ ] Expose advanced capability through chart status independently of cloud layouts. Default TechnicalChart__AdvancedDrawingsEnabled off. Require a compatible server before v2 writes. Handle missing capability on either side.
- [ ] Guard ChartLayoutService reads, autosave, replacement and duplication against incompatible versions, including latest-revision legacy writes. Block editing an unreadable slot before an empty document can be saved. Protect notes from logging and retain C2.2 quotas.
- [ ] Dispatch LayoutAnchors checks by tool. Reprice each relevant handle using current evidence, revalidate positions, preserve date-only meaning and return review on ambiguity.

### 2. Geometry and interaction (AC01–08)

- [ ] Extend drawings.ts with per-tool point counts, typed payloads, validation and one-step editing. Isolate pure measurement, extension and reward/risk math from chart rendering.
- [ ] Implement rectangle, safe plain-text notes, price and date measurements. Count actual loaded session intervals. Avoid keyboard or gesture interference while editing.
- [ ] Implement long/short bands and extension overlays. Test three-point handling separately from parallel channels. Recompute after dragging, zoom, pagination, resize and theme change.
- [ ] Add magnet preference and a shared nearest-price function for mouse and touch. Resolve thresholds using CSS pixels at the current scale and preserve free positioning outside the threshold.
- [ ] Keep renderer imports in kline-adapter.ts. Update shared drawing-tools.tsx, desktop rail, mobile tray and accessible editing controls. Restore interaction after finish, cancellation and context changes.

### 3. Persistence and rollout (AC08–12)

- [ ] Connect layout-writer.ts and layout-panel.tsx to versioned hydration and read-only fallbacks. Commit once on completed edits. Keep drafts, transient labels and device settings out of autosave.
- [ ] Verify both chart routes with layouts off/on and Free/Plus/Pro/Max. Update docs/technical-analysis.md, specs index and Persian Unreleased notes. Document reader-first rollout and rollback with v2 protection.

## Tests

- [ ] Run shared fixture and boundary tests covering all 12 criteria. Include Persian text, half-spaces, literal HTML, precision, zero denominators, missing sessions, wrong tool payloads and blocked device storage.
- [ ] Run PostgreSQL/API tests for stale and legacy clients, duplicate requests, plan expiry, owner isolation, adjusted history, size limits and zero automatic structure billing.
- [ ] Compare Release solution tests, Vitest, ESLint, TypeScript, web and both messenger builds to the same base. Retain the chart bundle guard.
- [ ] Last, run Chrome mouse and touch tests, then authenticated PWA, Telegram and Bale separately. Verify safe areas, keyboard, pinch, both themes, reopening v2 and switching devices. Label unavailable checks explicitly.

## Definition Of Done

- [ ] Link AC01–12 to evidence and record outstanding risks. Verify C2.1 drawings, C2.2 layouts, C3 layers and feature-off behavior before proposing activation.
