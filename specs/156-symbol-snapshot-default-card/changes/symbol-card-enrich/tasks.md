# Tasks: Richer symbol-only answer card

Status: Gate A: Approved by Kamran on 2026-12-16 — plan proposed, Gate B not approved

## Feature Folder

`156-symbol-snapshot-default-card/changes/symbol-card-enrich`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done (F156 released; F199 phase 1 overview released and on in prod).
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-567–569 answered).

## Implementation Tasks

### 1. Backend: technical section

- [ ] 1.1 `SymbolSnapshotTechnical` record (Status, NoticeFa, TradingDate, Summary/Oscillators/MovingAverages gauges
  with Value, Label, ShowNeedle) in `SymbolSnapshotContracts`; `SymbolSnapshotResult.Technical` (optional, so stored
  messages still parse). Not part of `HasData`/`IsComplete` (an added extra must not mark old answers partial).
- [ ] 1.2 `TechnicalOverviewQuery.GetDailyGaugesAsync(symbol)`: instrument lookup + newest daily Close snapshot only
  (same `Newest`/payload parser as the full card; no bars, signals or live quote).
- [ ] 1.3 `SymbolSnapshotUseCase`: fourth isolated section "technical" behind availability of the technical overview
  route; observer/Activity tags as for the other sections.

### 2. Backend: chips

- [ ] 2.1 `SymbolSnapshotFollowUpSuggestionService`: the full ordered list (R4/R5) with labels from the design; symbol
  facts from `IGetSymbolAnswerScopeUseCase` (industry comparable) and `IOptionUnderlyingFactsReader` (calls, puts),
  each read guarded (failure → that chip hidden); technical chip only when the technical section is Available.
  Interface becomes async (`BuildAsync`) and its provider is updated.
- [ ] 2.2 `FollowUpSuggestionPipeline`: snapshot answers use cap `MaximumSymbolSnapshotActions = 12`; others unchanged.
  Telegram renderer takes the same cap for snapshot answers.

### 3. Telegram / Bale

- [ ] 3.1 Snapshot text renderer adds the gauge line (labels in Persian, «پوشش ناکافی» without needle).

### 4. Frontend

- [ ] 4.1 `SymbolSnapshotResult` type: optional `technical`.
- [ ] 4.2 Extract the gauge dial from `technical-overview-card.tsx` into a shared component (one owner); card section
  «تحلیل تکنیکال» under the price as one button sending «تحلیل تکنیکال {نماد}» (disabled in read-only admin view).
- [ ] 4.3 Availability API field `technicalOverview` (backend `ChatCapabilityAvailabilityHttpResponse` + hook);
  `symbolAnalysisPrompts` gets `technical-overview` after the valuation gauges; menu and phone sheet pass it; remove
  the stale "technical analysis is not answered yet" comment.

## Tests

- [ ] Unit: use case (section present / switch off / no snapshot / throws / timeout), chips (AC-3, AC-4, AC-5 routing
  of every sentence, caps AC-8), Telegram line, JSON round-trip of an old stored snapshot without `technical`.
- [ ] Frontend (Vitest): card section render + click + read-only, prompts list with/without technical, menu item.
- [ ] Screenshots 360/1000 px light/dark checked for horizontal scroll (AC-9).

## Definition Of Done

- [ ] `dotnet test` green: no failure outside `specs/test-baseline.md` (known: 2 TelegramAssistantResponseRenderer089).
- [ ] In `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green, `npm run typecheck` adds no error.
- [ ] Acceptance criteria in `user-story.md` all checked.
- [ ] Reference docs updated: `specs/README.md` change entry.
- [ ] CHANGELOG `[Unreleased]` Changed line (Persian).
