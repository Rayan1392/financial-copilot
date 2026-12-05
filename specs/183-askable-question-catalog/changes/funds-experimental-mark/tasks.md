# Tasks: «آزمایشی» mark for the funds topic

Status: Gate B: Approved by Kamran on 2026-12-05

## Feature Folder

`183-askable-question-catalog/changes/funds-experimental-mark`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done.
- [x] Read `user-story.md` and the references it lists.
- [x] No open question in `specs/open-questions.md` blocks this spec.

## Implementation Tasks

- [x] `AskableTopic.ExperimentalNote` / `IsExperimental`; blank note rejected, note trimmed.
- [x] Funds topic note in `AskableQuestionCatalogContent`.
- [x] `AskableTopicHttpResponse.ExperimentalNote`.
- [x] Frontend `CatalogTopic.experimentalNote`; chip tag, `TopicExperimentalMark` in the desktop section and phone sheet; `.gold-ink-text`.

## Tests

- [x] `AskableQuestionCatalog183Tests` (content, topic rule, read), `AssistantHelpReply121EndpointTests` (field).
- [x] Vitest: `new-chat-home.test.tsx`, `question-catalog-sheet.test.tsx`.
- [x] `scripts/question-catalog.browser.mjs` asserts the chip tag's position; evidence in `evidence/browser/`.

## Definition Of Done

- [x] Release build with no warnings; unit, architecture and the touched integration tests green except `specs/test-baseline.md` rows and the known env-only `TelegramAssistantResponseRenderer089Tests`.
- [x] `npm run test` (touched suites), `npm run build` green; no new lint or type error in touched files.
- [x] Acceptance criteria checked.
- [x] `specs/README.md` entry updated.
- [x] Persian line under `## [Unreleased]` in `CHANGELOG.md`.
