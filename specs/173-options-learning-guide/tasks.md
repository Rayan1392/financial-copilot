# Tasks: Options Learning Guide and Help Link in Option Answers

Status: Gate A: Approved by the owner on 2026-11-30 — Gate B: Approved by the owner on 2026-11-30 («Gate B فیچر ۱۷۳ تأیید، پیاده‌سازی کن»)

## Feature Folder

`173-options-learning-guide`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`,
  "Recording Approval").
- [x] The features in `Depends On` are done: 168, 170 and 171 are released. Feature 172 is implemented and not
  released; tasks 4.5 and the sections 18–19 content ship with it or after it.
- [x] Read `user-story.md`, the design proposal, the references it lists and the relevant `docs/` files.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-223–228 answered 2026-11-30).

## Implementation Tasks

### 1. Content (frontend, data only)

- [x] 1.1 `src/frontend/src/lib/options-guide/content.ts`: typed levels, sections (anchor ids of requirement 3),
  glossary and common questions. Labels are imported from the option wording modules where a constant exists.
- [x] 1.2 Write the Persian text of the 21 sections, the glossary (every term of the wording modules) and the common
  questions. Use hypothetical round-number examples and only the recorded facts of requirement 5.
- [x] 1.3 Inline SVG diagrams with text alternatives: payoffs of long call, long put, short call and short put; covered
  call; time decay; delta against the underlying price.
- [x] 1.4 **Checkpoint (owner):** send the content (a Markdown export of the module) for review of the market-rule
  parts. Release waits for the answer (AC-09). Later tasks do not wait. Export ready:
  `specs/173-options-learning-guide/content-review.md` (market-rule paragraphs flagged). On 2026-11-30 the owner
  approved the corrections of the first review, then sent the settlement rules (OQ-237); the settlement texts of the
  guide, the cards and the text answers were rewritten from them. The owner accepted the new wording on
  2026-11-30 («متن جدید تأیید»).
  The placeholder symbols «اخابر» and «ضمخا۹۰۲۱» were accepted by the owner on 2026-11-30.

### 2. Page

- [x] 2.1 `src/frontend/src/lib/options-guide/navigation.ts`: validated `source`, return target, card-to-anchor map,
  guide href builder.
- [x] 2.2 `src/frontend/src/routes/options-guide.tsx`, lazy loaded:
  - header, intro, level index (sticky on desktop, collapsible on phones);
  - sections with «مثال فرضی» and «در ساپیو»;
  - glossary with normalized search, common questions, closing note;
  - hash scroll and focus.
- [x] 2.3 Sample question: copy, and open as a draft through Feature 166's router-state prefill; never sent.
- [x] 2.4 Option group in `src/frontend/src/lib/market-guide/catalog.ts` linking to the guide with `source`.

### 3. Card link

- [x] 3.1 `src/frontend/src/components/app/option-guide-link.tsx`: link text, icon, 44 px on phones, `source` from
  `useAnswerDensity()`, hidden in answer pictures.
- [x] 3.2 Add it as the last footer line of `option-comparison-card.tsx`, `OptionContractAnalysisCard` and
  `OptionVolatilityCard` (`option-analytics-card.tsx`) and `option-scenario-card.tsx`.
- [x] 3.3 Add it to Feature 172's `option-screen-card.tsx` (anchor `screening`).

### 4. Backend text line

- [x] 4.1 `OptionAnswersOptions.GuideUrl` with validation (empty, or absolute https, at most 200 characters, no query
  or fragment). Add it to `appsettings.json`, `docker-compose.yml` (`OPTION_GUIDE_URL`) and `.env.example`.
- [x] 4.2 `OptionGuideLine` (`Application/AI/Orchestration/`): line text, anchor per answer kind, `Append(text, url,
  anchor)`; empty url gives the text unchanged.
- [x] 4.3 `TelegramAssistantResponseRenderer`: in the option comparison and option analytics branches, add the line
  after the composed text, with the anchor of the analytics kind.
- [x] 4.4 `FinancialCopilotWorkflowDefinition`: add the line to the four `Unavailable` texts (option settings
  injected).
- [x] 4.5 Screen answers (Feature 172 kind `screen`) map to `screening`; ships with 172.
- [x] 4.6 «بلک‌شولز» → «بلک–شولز» in `OptionComparisonTextComposer.TheoreticalNote` and `OPTION_THEORETICAL_NOTE`;
  update pinned tests. Backend done (no backend test pinned the old text); the frontend constant is with the frontend
  work.
- [x] 4.7 (owner's decision, 2026-11-30) Word joiners around the dash of «بلک–شولز» in the card texts too
  (`option-analytics.ts`, `option-comparison.ts`, `option-screen.ts`, market-guide catalog), so the name does not break
  across lines on phones; test in `options-guide/content.test.ts`. Backend and Telegram texts unchanged
  (outside the decision; line breaks in Telegram not checked).

### 5. Quality

- [x] 5.1 `scripts/options-guide.browser.mjs`. It covers ten widths × light and dark, plus the card links of the 170,
  171 and 172 fixtures. It asserts no sideways scroll, contrast, 44 px targets, keyboard index, anchors and search, and
  no serious or critical axe-core finding.
- [x] 5.2 Screenshots in `specs/173-options-learning-guide/evidence/browser/`. Review them critically, fix the findings
  and capture again, at least one round.
- [x] 5.3 Rerun the 170, 171 and 172 browser checks (no regression; restore their tracked screenshots if unchanged in
  meaning).

### 6. Documentation

- [x] 6.1 `docs/option-contract-analytics.md` and `docs/option-comparison-answers.md`: the guide line and the setting.
- [x] 6.2 `specs/README.md` index entry; `specs/backlog.md` (links in tiles and term popovers; gamification ideas
  referenced from the design).
- [x] 6.3 `CHANGELOG.md` line under `[Unreleased]` once the content is accepted (AC-09).

## Tests

- [x] Frontend (Vitest):
  - content shape and unique anchors;
  - anchors pinned;
  - every term label has a glossary entry;
  - no banned word;
  - search normalization (ZWNJ, ی/ي, ک/ك, English);
  - navigation (`source`, return target, card anchors);
  - the route renders without network;
  - each card shows the link with the right href, including payloads of earlier versions;
  - the sample question is not sent and not in the URL.
- [~] Unit (backend):
  - `OptionAnswersOptions` validation;
  - `OptionGuideLine` (empty url unchanged, anchors per kind, pinned to the frontend list);
  - Telegram renderer: both option branches with and without the setting, valid MarkdownV2 escaping;
  - workflow: the four `Unavailable` texts with and without the setting. No unit harness builds the workflow, so the
    test covers `OptionGuideLine.Append` on the real `Unavailable` texts; the one-line wiring in the workflow is
    checked by review. An end-to-end check needs the PostgreSQL integration tests (no Docker here).
  - the «بلک–شولز» spelling.
- [x] Architecture: no new dependency direction (existing rules).
- [x] No live provider call and no live model call in any test.

## Definition Of Done

- [~] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside
  `specs/test-baseline.md`. Unit 28 failures of 5,126, all baseline or BUG-050; architecture 33/33; integration not
  run (no Docker).
- [x] In `src/frontend`: `npm run lint`, `npm run test` and `npm run build` green, and `npm run typecheck` adds no type
  error beyond `specs/test-baseline.md`. Vitest 901 passed, 3 failed tests plus 3 suites, all known (BUG-024, BUG-040,
  BUG-051); typecheck 37 = baseline; lint clean in touched files; build green.
- [~] Acceptance criteria in `user-story.md` all checked: AC-09 accepted by the owner on 2026-11-30; AC-04 partly by review only.
- [x] Reference docs updated: `specs/README.md` index entry, affected `docs/*.md`.
- [x] User-visible change: a Persian line under `## [Unreleased]` in `CHANGELOG.md` once the content is accepted.
- [x] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`; defects found → `specs/bugs.md`.

## Implementation Order

1 → 2 → 3 → 4 → 5 → 6. Groups 1–3 (frontend) and 4 (backend) are independent and can run in parallel. Task 1.4 is
sent to the owner as soon as 1.2 is drafted.

## Risks

- **Wrong market facts.** Only recorded facts are used, and the owner reviews them (1.4, AC-09).
- **Reads as advice.** Examples are hypothetical, risks sit beside every payoff, banned words are tested, and the page
  ends with the closing note.
- **Anchor drift.** Anchors are pinned on both sides by tests.
- **Length on phones.** Level index, collapsible navigation and anchors.
- **Feature 172 timing.** The screen link and sections 18–19 ship with 172.

## Rollout (owner, after release)

1. Set `OPTION_GUIDE_URL=https://sapioai.ir/options-guide` in the server `.env` and restart the API.
2. Open the guide from a card on the web and on the phone.
3. Check one Telegram option answer.

Rollback: empty `OPTION_GUIDE_URL` removes the Telegram and text line; the page and card links stay.
