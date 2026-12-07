# Tasks: Ranking Of All-Green Shares

Status: Gate A: Approved by Kamran on 2026-12-07 (decision card «تأیید با پیشنهادها»: OQ-401–OQ-405 as proposed) — plan proposed, Gate B not approved

## Feature Folder

`190-green-valuation-ranking`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [ ] The features in `Depends On` are done (184 and 189 merged to `develop`).
- [ ] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [ ] No open question in `specs/open-questions.md` blocks this spec.

## Implementation Tasks

One PR into `develop`.

### 1. Domain and application

- [ ] Domain `ValuationDiscount` (requirement 1) next to `ValuationVerdict`.
- [ ] `GreenRankingOrder`, `GreenRankingRequest`, `GreenValuationRankingCard` (+ row, tiles) records; `GreenValuationRankingOptions`
      (`GreenValuationRanking:Enabled`, default false).
- [ ] `GreenValuationRankingCardBuilder` (orders, limit 100, `MoreRows`, first-`count` marks) and
      `GreenValuationRankingTextComposer` (requirement 9) with a shared neutral-word list (requirement 10).
- [ ] `GetGreenValuationRankingUseCase` over `IGreenValuationScreen`; empty state.

### 2. Chat routing and execution

- [ ] `GreenValuationRankingIntentRules` (green phrase shared with F184, no buyer/fund/holder word, order words, count
      parser 1–20 with Persian number words); run after the F184 rules in the gate.
- [ ] Capability `green_valuation_ranking`: registry definition (gate-routed, aliases, example, `RewriteHints`),
      executor, availability switch, billing selector (1 credit / free), completion status, log line.
- [ ] F189 rewrite prompt «ارزان» note: no share and no buyer word → this answer.
- [ ] Follow-ups to the two F184 questions (each behind its own switch).
- [ ] Wire the card like `GreenValueBuyersCard`: orchestration contracts, workflow messages/runner, message persistence,
      API contracts and mapper, conversation history, admin chat history; Telegram uses the text answer.

### 3. Frontend

- [ ] `lib/chat/green-valuation-ranking.ts` mapper and assistant-block mapping.
- [ ] `components/app/green-valuation-ranking-card.tsx` (tiles, sort selector, table/stacked rows, coverage,
      valuation-time and no-advice lines, symbol tap), message-list hookup.

### 4. Catalog and guide

- [ ] Askable-question catalog entry in the valuation topic, behind the switch.
- [ ] Product guide content line (Feature 186).

## Tests

- [ ] Unit: AC-01, AC-02, AC-03, AC-04, AC-05, AC-06, AC-07, AC-09 (`tests/FinancialCopilot.UnitTests/GreenValuationRanking190Tests.cs`,
      F189 round-trip and catalog tests updated).
- [ ] Architecture tests unchanged and green (Domain has no outward reference).
- [ ] Frontend (Vitest): AC-08.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] No migration (none expected).
- [ ] In `src/frontend`: `npm run lint` (touched files), `npm run test`, `npm run build` green; `npm run typecheck` adds no error.
- [ ] Acceptance criteria AC-01–AC-09 checked; AC-10 left for the owner's production check.
- [ ] `specs/README.md` index entry; `specs/backlog.md` item 14 closed by this feature; new backlog lines (OQ-402 column,
      OQ-404 filters, band-relative distance).
- [ ] `CHANGELOG.md` `[Unreleased]`: a Persian user-facing line (held until the switch is turned on, as F184).
