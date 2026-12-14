# Tasks: A verb is never a symbol in option questions; a put choice without a holding is a selection

Status: Gate A: Approved by Kamran on 2026-12-14 — plan proposed, Gate B not approved

## Feature Folder

`196-option-decision-support/changes/verb-not-symbol`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On done (168, 188, 196 S1/S2, BUG-142 released in v1.88.0).
- [x] Read `user-story.md`, `design-proposal.md` and the referenced code.
- [x] No open question blocks this spec (OQ-a chip yes, OQ-b keep 8 s; F2 decided by card).

## Implementation Tasks

### 1. Verbs (F1)

- [ ] 1.1 `OptionTradeVerbs` word table (Application, options) with an `IsTradeVerb(token)` helper.
- [ ] 1.2 `OptionComparisonIntentRules.TryMatch`: consume trade verbs (never company text).
- [ ] 1.3 `OptionDomainDetector.Complexity`: a trade verb adds `decision`.
- [ ] 1.4 Deterministic extractor: trade verbs never become the underlying (check `OptionsReading.SymbolFillers` too).

### 2. Ask-for-symbol chip (F1, OQ-a)

- [ ] 2.1 Follow-up provider for option selection `AskSymbol` and option comparison `required_input_missing`: one chip
  by side, built with the existing `RelatedFollowUpActionFactory` / suggested-action pattern; registered in DI.

### 3. Put choice without a holding (F2)

- [ ] 3.1 `OptionHedgeIntentRules.Read`: holding value only with a holding cue or share count.
- [ ] 3.2 `OptionHedgeIntentRules.TryMatch`: choice word + buysPut + no holding → null.
- [ ] 3.3 `OptionDeterministicExtractor`: same case → `contract_selection` (put, money, underlying).

### 4. Docs

- [ ] 4.1 `specs/bugs.md` BUG-151 row; `specs/open-questions.md` OQ-a/OQ-b as answered; backlog line for non-option rules.
- [ ] 4.2 CHANGELOG `[Unreleased]` Fixed line (Persian).

## Tests

- [ ] T1 Rule tests (FR-1/2, AC-2, AC-6) in `OptionComparison168Tests` / new `Bug151VerbNotSymbolTests`.
- [ ] T2 Detector + coordinator: no fast path; scripted model → selection AskSymbol; timeout → free question (AC-1).
- [ ] T3 Gate test with the exact reel text inside an active hedge task, model timeout (AC-3); holding variants (AC-4).
- [ ] T4 Chip test (FR-5). F196 corpus rows for both prod texts.
- [ ] T5 Unit suite + option/semantic integration tests; failures compared with a clean develop run (cloud env baseline).

## Definition Of Done

- [ ] Release build and tests green, no failure outside `specs/test-baseline.md` (restore with `-p:NuGetAudit=false` here
  only because of the new Identity 10.0.13 advisories; CI behaviour reported separately).
- [ ] Acceptance criteria checked; docs and CHANGELOG updated.
- [ ] PR to develop.
