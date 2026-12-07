# Tasks: Ranking Of All-Green Shares

Status: Gate A: Approved by Kamran on 2026-12-07 (decision card «تأیید با پیشنهادها»: OQ-413–OQ-417 as proposed). Gate B: Approved by Kamran on 2026-12-07 (decision card «تأیید Gate B»)

## Feature Folder

`190-green-valuation-ranking`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done (184 and 189 merged to `develop`).
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] No open question in `specs/open-questions.md` blocks this spec.

## Implementation Tasks

One PR into `develop`.

### 1. Domain and application

- [x] Domain `ValuationDiscount` (requirement 1) next to `ValuationVerdict`.
- [x] `GreenRankingOrder`, `GreenRankingRequest`, `GreenValuationRankingCard` (+ row, tiles) records; `GreenValuationRankingOptions`
      (`GreenValuationRanking:Enabled`, default false).
- [x] `GreenValuationRankingCardBuilder` (orders, limit 100, `MoreRows`, first-`count` marks) and
      `GreenValuationRankingTextComposer` (requirement 9) with a shared neutral-word list (requirement 10).
- [x] `GetGreenValuationRankingUseCase` over `IGreenValuationScreen`; empty state.

### 2. Chat routing and execution

- [x] `GreenValuationRankingIntentRules` (green phrase shared with F184, no buyer/fund/holder word, order words, count
      parser 1–20 with Persian number words); run after the F184 rules in the gate.
- [x] Capability `green_valuation_ranking`: registry definition (gate-routed, aliases, example, `RewriteHints`),
      executor, availability switch, billing selector (1 credit / free), completion status, log line.
- [x] F189 rewrite prompt «ارزان» note: no share and no buyer word → this answer.
- [x] Follow-ups to the two F184 questions (each behind its own switch).
- [x] Wire the card like `GreenValueBuyersCard`: orchestration contracts, workflow messages/runner, message persistence,
      API contracts and mapper, conversation history, admin chat history; Telegram uses the text answer.

### 3. Frontend

- [x] `lib/chat/green-valuation-ranking.ts` mapper and assistant-block mapping.
- [x] `components/app/green-valuation-ranking-card.tsx` (tiles, sort selector, table/stacked rows, coverage,
      valuation-time and no-advice lines, symbol tap), message-list hookup.

### 4. Catalog and guide

- [x] Askable-question catalog entry in the valuation topic, behind the switch.
- [x] Product guide content line (Feature 186).

## Tests

- [x] Unit: AC-01, AC-02, AC-03, AC-04, AC-05, AC-06, AC-07, AC-09 (`tests/FinancialCopilot.UnitTests/GreenValuationRanking190Tests.cs`,
      F189 round-trip and catalog tests updated).
- [x] Architecture tests unchanged and green (Domain has no outward reference).
- [x] Frontend (Vitest): AC-08.

## Definition Of Done

- [x] `dotnet test` Release: unit tests fail only in the 4 cloud-environment tests that also fail on a clean
      `origin/develop` worktree (2 × `TelegramAssistantResponseRenderer089Tests`, 2 × `Feature141DeveloperUatAuthorizationTests`);
      architecture tests 45/45; integration suite 42 failures, the same environment failures as the clean worktree (41,
      plus `FundPortfolioAdminEndpointTests` paths that fail on both and change from run to run).
- [x] No migration (none expected).
- [x] In `src/frontend`: eslint/prettier clean on touched files, `npm run build` green, `npm run typecheck` 37 errors (the
      baseline; none in touched files); `npm run test` 3 failures + 3 browser-script suites, all in files this feature
      does not touch (markdown-message, monthly-product-trend-chart, fa-terminology; esbuild browser scripts).
- [x] Acceptance criteria AC-01–AC-09 checked; AC-10 left for the owner's production check.
- [x] `specs/README.md` index entry; `specs/backlog.md` item 14 closed by this feature; new backlog lines (OQ-414 column,
      OQ-416 filters, band-relative distance).
- [~] `CHANGELOG.md` `[Unreleased]`: a Persian user-facing line, held until the switch is turned on (the answer is not
      visible while `GreenValuationRanking:Enabled` is off).
