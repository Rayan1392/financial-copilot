# Tasks: Askable Question Catalog and New-Chat Redesign

Status: Gate B: Approved by Kamran on 2026-12-04

## Feature Folder

`183-askable-question-catalog`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`, "Recording Approval").
- [x] The features in `Depends On` are done (none).
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] OQ-348 to OQ-353 in `specs/open-questions.md` are answered.

## Delivery Order

Two slices, each releasable on its own:

- **Slice 1** (groups 1 to 4): catalog, endpoint, help reply, web and phone.
- **Slice 2** (groups 5 and 6): Telegram.

No database change. No new setting except `TelegramGateway:RegisterCommandsOnStart`.

## Implementation Tasks

### 1. Catalog (backend, Application)

Expected files: new folder `src/backend/FinancialCopilot.Application/AI/Orchestration/AskableQuestions/`.

- [x] 1.1 Add the catalog definition: topics and questions as immutable records, with the id rule, the slot kinds and
      the placeholder token checked at construction (requirements 1 to 3 and 9).
- [x] 1.2 Add `IAskableQuestionCatalog` and its implementation: the listed view for a moment in time, built from the
      capability registry, `IChatCapabilityAvailability`, the Feature 154 routing scope, the Feature 161 cash flow
      scope, `OptionAnswersOptions` and `TimeProvider` (requirements 4 to 8). Reuse one availability rule with
      `AiFacadeController.GetCapabilityAvailability`; do not write the rule twice.
- [x] 1.3 For each catalog question, name the existing test that proves its wording routes to its capability, or add
      a deterministic one where routing is rule-based. Write the questions that have no deterministic test into
      `user-story.md` under AC-23 for the owner's production check. Confirm the sent wording of «روند تولید و فروش»
      against change 077. No live model call.
- [x] 1.4 Register the catalog in `ServiceCollectionExtensions`.

### 2. API and help reply (backend)

- [x] 2.1 Add `GET /api/ai/v1/questions/catalog` to `AiFacadeController` with its HTTP response records in
      `FinancialCopilot.API/Contracts`; the controller only maps the view.
- [x] 2.2 Change `AssistantHelpReplyComposer` to read its samples from the catalog (requirement 10); remove its own
      sample list.

### 3. Web `/chat` (frontend)

Expected files: `src/frontend/src/lib/chat/question-catalog.ts` (new), `src/frontend/src/lib/chat.functions.ts`,
`src/frontend/src/routes/_app.chat.tsx`, new components under `src/frontend/src/components/app/`,
`src/frontend/src/components/app/prompt-input.tsx`, the symbol picker files.

- [x] 3.1 Add the server function and `useQuestionCatalog` (one query key, 5 minutes, no retry), the catalog types,
      the function that builds a question from an entry and a slot value, and the topic presentation map (icon and
      tone per topic id, with a default for an id the frontend does not know).
- [x] 3.2 Change the symbol picker and `useStarterSelection` to take a catalog question in place of a starter prompt;
      keep `starterPickerSymbols`.
- [x] 3.3 Build the empty state: small line, headline button, summary line, centred composer, topic chips
      (requirements 11 to 13, 17, 19). Give `PromptInput` the layout variant it needs; the thread page keeps its
      present layout.
- [x] 3.4 Build the in-place catalog: anchor chips, sections, rows, close, Escape, focus handling (requirement 14).
- [x] 3.5 Wire row selection: send, symbol picker, composer prefill with the example selected (requirement 15).
      Extend the composer seed with a selection range.
- [x] 3.6 Remove `starter-card.tsx`, `starter-card-grid.tsx`, `new-chat-introduction.tsx`, the prompt list of
      `starter-prompts.ts`, and their tests and browser fixture; keep what other components still import.

### 4. Phone `/m` (frontend)

Expected files: `src/frontend/src/routes/m.index.tsx`, `src/frontend/src/routes/m.c.$threadId.tsx`,
`src/frontend/src/components/mobile/mobile-composer.tsx`, new components under `src/frontend/src/components/mobile/`.

- [x] 4.1 Build the home page: bottom-anchored headline block, «دیده‌بان من», install card, version link
      (requirement 20).
- [x] 4.2 Build the catalog bottom sheet on the existing `BottomSheet`: title, summary line, anchor chips, sections,
      56 px rows, and the symbol picker as a second step with a way back (requirements 22 and 23).
- [x] 4.3 Add the «چه بپرسم؟» button to `MobileComposer` (optional prop), and use it on `/m` and `/m/c/$threadId`
      (requirements 21 and 24); offline state (requirement 25).
- [x] 4.4 Remove `mobile-starter-list.tsx` and its tests.

### 5. Telegram assistant (backend, Infrastructure)

- [x] 5.1 Add the shared Telegram definitions to `FinancialCopilot.Application/Telegram`: the command menu
      (`/ask`, `/credits`) and the `ask.t.v1:` / `ask.q.v1:` callback format with its parser.
- [x] 5.2 In `TelegramAiAssistantAdapter`: `/ask`, `/start` and `/help` send the catalog message and topic buttons;
      remove the fixed help text (requirement 27).
- [x] 5.3 Handle the topic callback (requirement 28) and the unknown-id sentence (requirement 30).
- [x] 5.4 Extract the "answer a typed question" path into one method and run the question callback through it
      (requirement 29).
- [x] 5.5 Serve the catalog and topic lists to a user without a linked account, with the link line; keep the link
      prompt for a question button (requirement 31).

### 6. Telegram gateway

- [x] 6.1 Add `SetMyCommandsAsync` to `TelegramApiClient` (scope: all private chats) and call it once on worker start
      when `TelegramGateway:RegisterCommandsOnStart` is on; log the result; never stop polling (requirement 26).
- [x] 6.2 Acknowledge an `ask.q.v1:` callback before the primary call, as analysis offer buttons are today.
- [x] 6.3 Add `TelegramGateway__RegisterCommandsOnStart` to the gateway's documented settings and example env file.

### 7. Documentation

- [x] 7.1 `docs/domain-glossary.md`: the term "askable question catalog", topic, question, slot.
- [x] 7.2 `docs/ui-copy-glossary-fa.md`: the headline, «تازه», «نمونه», and «تولید و فروش» as the fixed word order.
- [x] 7.3 `specs/README.md` index entry; a note in the starter card change folders of Features 153, 159 and 168 that
      Feature 183 replaces the cards.
- [x] 7.4 `specs/backlog.md`: desktop thread entry, watchlist-based suggestions, Bale bot, fund and contract pickers,
      in-place message edit in Telegram, the "Financial Copilot" name left in other Telegram texts.
- [x] 7.5 `CHANGELOG.md`, `## [Unreleased]`: one Persian user-facing line per slice.

## Tests

- [x] Unit (`tests/FinancialCopilot.UnitTests`): catalog invariants (AC-01, AC-02), availability filtering and counts
      (AC-03), «تازه» window and topic order with a fake clock (AC-04), sent wording of the former starter cards
      (AC-06), a routing check for every question (task 1.3), help reply (AC-07; `AssistantHelpReply121Tests` updated).
- [x] Unit: Telegram adapter (`TelegramAiAssistant089Tests`): the three commands, topic callback, question callback
      with a fake orchestration service, replay, unknown id, unlinked user, callback length (AC-17 to AC-19).
- [x] Unit: gateway (`TelegramGateway130Tests`): `setMyCommands` payload, failure does not stop polling, the early
      acknowledgement of a question callback (AC-16).
- [x] Integration (`tests/FinancialCopilot.IntegrationTests`): the catalog endpoint for a signed-in and an anonymous
      request (AC-05), in `AssistantHelpReply121EndpointTests`.
- [x] Architecture tests stay green: 45 of 45.
- [x] Frontend (Vitest): the catalog library, the web empty state, open catalog and page (AC-08 to AC-12), the phone
      home, sheet, composer button and thread page (AC-13 to AC-15), and the removed starter files (AC-20).
- [x] Browser: `scripts/question-catalog.browser.mjs` with its fixture replaces `scripts/starter-cards.browser.mjs`;
      22 checks passed, evidence in `evidence/browser/`.
- [x] No test calls a live model, the Telegram API or the production database.

## Definition Of Done

- [x] Backend tests, run on 2026-12-04 in the Debug configuration (a test host of another session held the Release
      output): unit 6,334 of 6,336 passed, the 2 failures are the `Feature141DeveloperUatAuthorizationTests` rows of
      `specs/test-baseline.md`; architecture 45 of 45; 68 integration tests of the classes this feature touches
      passed. The whole integration project was not run (it is not in the baseline and needs PostgreSQL).
- [~] In `src/frontend`: `npm run test`: every test of this feature passes; 3 tests fail on files this feature does not
      touch (BUG-097) and some others fail only under load. `npm run build` green. `npm run typecheck`: 37 errors,
      equal to the baseline. `npm run lint`: the files of this feature are clean; about 1,100 formatting errors
      remain in 81 other files (`specs/backlog.md`).
- [x] Acceptance criteria AC-01 to AC-20 in `user-story.md` checked; AC-21 to AC-23 are the owner's checks.
- [x] Both themes and the widths 375, 768, 1024 and 1440 px (web) and 320 to 430 px (phone) looked at in the browser.
- [x] Reference docs updated (group 7).
- [x] New questions → `specs/open-questions.md` (none); deferred work → `specs/backlog.md`; defects found →
      `specs/bugs.md` (BUG-097).
