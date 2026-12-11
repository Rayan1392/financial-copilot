# Tasks: Leftover Words Glued to the Share Name, the «تحلیل جامع» Chip, and a Symbol Menu That Fits the Symbol

Status: Gate A: Approved by Kamran on 2026-12-11 — Gate B: Approved by Kamran on 2026-12-11 (card «تأیید و شروع از PR ۱»)

## Feature Folder

`178-chat-question-understanding/changes/leftover-words-and-fund-menu`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] `Depends On` features are done.
- [x] Read `user-story.md`, `design-proposal.md` and the referenced code.
- [x] No open question blocks this spec (OQ-469 … OQ-472 answered at Gate A).

## Implementation Tasks

Delivered as three PRs into develop, in this order (each releasable alone).

### PR 1 — chat fixes (backend)

- [x] 1.1 Confirm the exact tables/readers for funds (`IFundAliasCatalog`, fund universe, ETF = traded fund instrument) and listed underlyings; note them in `user-story.md` Data.
- [x] 1.2 FR-1: `CanonicalQueryEntityResolver` (or `SymbolCatalogMatcher`, one owner) tries contiguous sub-phrases longest first, exact keys only; match kind `leftover_words`; Ambiguous when several.
- [x] 1.3 FR-4: keep the typed mention on `EntityResolutionResult.NotFound` (new `TypedMention`, display only) and print it in `ComposeUnresolvedSymbol`; identity matching unchanged.
- [x] 1.4 Moved to PR 2 (task 2.4, done), see `user-story.md` Implementation Notes. FR-2: fund check after a company NotFound, behind a small Application port (`IFundSymbolLookup`), answers per capability with the FR-2 texts, 0 credits, reason code `subject_is_fund`.
- [x] 1.5 FR-3: allow `SecondAttemptReasons.NotUnderstood` after an early (fixed-rule) interpretation whose company slot is NotFound; keep the rewrite only when it resolves a company or fund; never for a structured action.
- [x] 1.6 FR-5: `SymbolGroundedFallbackEligibility` accepts the comprehensive-analysis follow-up action (by action kind/id from `RelatedFollowUpActionFactory`).
- [x] 1.7 `specs/bugs.md` BUG-145 row, OQ-469 … OQ-472 rows, CHANGELOG `[Unreleased]` Fixed line (Persian).

### PR 2 — answer-scope endpoint + typed industry comparison (backend)

- [x] 2.1 Application use case `GetSymbolAnswerScope` (read model, no domain change) + Infrastructure query over existing tables; 15-min cache; bounded result (all listed symbols, one row each).
- [x] 2.2 `GET api/ai/v1/symbols/answer-scope` (authenticated, rate-limited like option underlyings), explicit timeout on the query, 503 with problem details on failure.
- [x] 2.4 FR-2 (moved from PR 1): fund replies for share-only questions, using the symbol kind of 2.1; options/hedge for a
  fund already work through FR-1 (funds are `Companies` rows) and the option route's own listed/not-listed answer.
- [x] 2.3 FR-8: industry comparison for a fund or a share without the three gauges/peers answers with the FR-8 sentence (reason code `industry_comparison_not_applicable`, 0 credits) before the peer query.

### PR 3 — symbol menu (frontend)

- [x] 3.1 `useSymbolAnswerScope` hook (pattern of `use-option-underlyings.ts`); `symbolAnalysisPrompts` takes the scope; new prompt id `fund-portfolio` («پرتفوی X»); fallback to today's items while loading/failed.
- [x] 3.2 Wire in `symbol-actions-menu.tsx` and `mobile/symbol-sheet.tsx`.
- [x] 3.3 CHANGELOG `[Unreleased]` Changed line (Persian) for the menu.

## Tests

- [ ] Unit: resolver sub-phrase cases (AC-2 questions, a hidden symbol inside a common word stays unmatched, several matches → Ambiguous), real typo unchanged (AC-3), not-found wording (AC-4), fund replies per capability (AC-1), rewrite gating after a fixed rule, F163 chip eligibility (AC-5), FR-8 sentence.
- [ ] Integration: answer-scope endpoint (auth, shape, cache), one end-to-end chat turn for «نماد اطلس چطور اختیار نداره؟» with a fake catalog.
- [ ] Frontend (Vitest): menu items for a share with/without gauges, a non-ETF fund, an ETF with listed options (AC-6, AC-7), loading fallback.

## Definition Of Done

- [ ] `dotnet test` green except `specs/test-baseline.md`; no new warnings.
- [ ] In `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; typecheck adds no new error.
- [ ] AC-1 … AC-8 checked; AC-9 is the owner's check after release.
- [ ] `specs/README.md` index line under 178; `docs/` chat-understanding section updated.
- [ ] CHANGELOG lines present.
