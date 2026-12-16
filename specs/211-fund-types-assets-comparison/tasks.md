# Tasks: Fund types list and total-assets comparison

Status: Gate B: Approved by Kamran on 2026-12-16 11:26 UTC (card «تأیید هر دو گام (A و B)»; OQ-562–566 as proposed)

## Feature Folder

`211-fund-types-assets-comparison`

## Before Starting

- [x] Gate B recorded above.
- [x] Depends On done: 187 (released), 209 (released v1.115.0).
- [x] Read user-story, design proposal, 187/209 specs.
- [x] No open question blocks (OQ-562–566 answered).

## Implementation Tasks

- [x] T1 `FundCategoryIntentRules.ParseQuestion`: types / comparison / subset rules before the one-type rule; shared
  fund-name guard; matcher returns whether the message matched.
- [x] T2 `FundCategoryListCard`: views `types` and `comparison`, `Types` groups and `Comparison` summary (schema 3);
  builder methods reuse the 209 assets rule per type.
- [x] T3 Use case + executor: run the right view; observer logs it; billing: types free, comparison 1 credit.
- [x] T4 Text composer (stored text and Telegram) and Telegram picture/caption for the comparison.
- [x] T5 Frontend: parse schema 3; types card and comparison card in `fund-category-list-card.tsx`; tests.
- [x] T6 «چه بپرسم؟» questions; unit tests for rules, builder, executor, billing.
- [x] T7 Docs: specs/README.md index, glossary line, OQ-562–566 in open-questions, CHANGELOG Added line.

## Notes

- `IFundCategoryMatcher.MatchAsync` now returns the `FundCategoryQuestion` (the orchestrator only checks it for null).
- Card schema 3 for every fund category card; schema 1/2 stored cards still parse.
- Known failures outside this change: `Feature141DeveloperUatAuthorizationTests` (2, baseline), `TelegramAssistantResponseRenderer089Tests` (2) and frontend `markdown-message` / `monthly-product-trend-chart` (1 each) fail on develop too.

## Definition of Done

- [x] Build green, unit tests green (no failure outside `specs/test-baseline.md`), frontend tests and type check green.
- [x] Acceptance criteria met.
