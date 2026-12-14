# Tasks: A verb is never a symbol in option questions; a put choice without a holding is a selection

Status: Gate A: Approved by Kamran on 2026-12-14; Gate B: Approved by Kamran on 2026-12-14 (card «تأیید برنامه» 11:51Z)

## Feature Folder

`196-option-decision-support/changes/verb-not-symbol`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On done (168, 188, 196 S1/S2, BUG-142 released in v1.88.0).
- [x] Read `user-story.md`, `design-proposal.md` and the referenced code.
- [x] No open question blocks this spec (OQ-a chip yes, OQ-b keep 8 s; F2 decided by card).

## Implementation Tasks

### 1. Verbs (F1)

- [x] 1.1 `OptionTradeVerbs` word table (Application, options) with an `IsTradeVerb(token)` helper.
- [x] 1.2 `OptionComparisonIntentRules.TryMatch`: consume trade verbs (never company text).
- [x] 1.3 `OptionDomainDetector.Complexity`: a trade verb adds `decision`.
- [x] 1.4 Deterministic extractor: trade verbs never become the underlying (check `OptionsReading.SymbolFillers` too).

### 2. Ask-for-symbol chip (F1, OQ-a)

- [x] 2.1 Follow-up provider for option selection `AskSymbol` and option comparison `required_input_missing`: one chip
  by side, built with the existing `RelatedFollowUpActionFactory` / suggested-action pattern; registered in DI.

### 3. Put choice without a holding (F2)

- [x] 3.1 `OptionHedgeIntentRules.Read`: holding value only with a holding cue or share count.
- [x] 3.2 `OptionHedgeIntentRules.TryMatch`: choice word + buysPut + no holding → null.
- [x] 3.3 `OptionDeterministicExtractor`: same case → `contract_selection` (put, money, underlying).

### 4. Docs

- [x] 4.1 `specs/bugs.md` BUG-151 row; `specs/open-questions.md` OQ-a/OQ-b as answered; backlog line for non-option rules.
- [x] 4.2 CHANGELOG `[Unreleased]` Fixed line (Persian).

## Tests

- [x] T1 Rule tests (FR-1/2, AC-2, AC-6) in `OptionComparison168Tests` / new `Bug151VerbNotSymbolTests`.
- [x] T2 Detector + coordinator: no fast path; scripted model → selection AskSymbol; timeout → free question (AC-1).
- [x] T3 Gate test with the exact reel text inside an active hedge task, model timeout (AC-3); holding variants (AC-4).
- [x] T4 Chip test (FR-5). F196 corpus rows for both prod texts.
- [x] T5 Unit suite + option/semantic integration tests; failures compared with a clean develop run (cloud env baseline).

## Definition Of Done

- [x] Release build and tests green, no failure outside `specs/test-baseline.md` (restore with `-p:NuGetAudit=false` here
  only because of the new Identity 10.0.13 advisories; CI behaviour reported separately).
- [x] Acceptance criteria checked; docs and CHANGELOG updated.
- [x] PR to develop (PR 157).

## Deviations

- FR-6 narrowed: `Read` is unchanged. With a hedge word an amount stays the holding value («پوشش ریسک … ۵۰۰ میلیون تومان», F188
  rule); the BUG-151 case (put + buy verb + choice word + amount, no holding cue) is caught in `TryMatch` and in
  `TryMatchSymbolAnswer` (the hedge follow-up path inside a hedge task), so no hedge input is misread.
- The fixed-rule fallback keeps «با ۳۵ میلیون تومان» with an unknown money role (G3; F196 corpus q014… label these amounts
  `unresolved`). Only a model reading may give it a firm role. The answer type is selection either way.
- The verb test (AC-6) checks the Feature 178 catalog fixture, not the prod catalog.

## Results

- Unit 8,466: 4 failures, all the known cloud-env ones (2 `Feature141DeveloperUatAuthorizationTests`, 2
  `TelegramAssistantResponseRenderer089Tests`). Architecture 64/64. Corpus rows q217–q219 added.
- Restore here needs `-p:NuGetAudit=false`: Identity 10.0.13 packages have new advisories (NU1902/NU1903).
