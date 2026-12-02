# Tasks: Refresh of option answer cards without a charge

Status: Gate B: Approved by the owner on 2026-12-02 («Gate B تأیید», after the written plan was presented). Gate A: Approved by the owner on 2026-12-02
Implementation: closed on 2026-12-02 at the owner's word («اگه کار دیگه نداری تسک رو ببند»). All three steps are committed
(`6b96ab29`, `effe1a64`, `65e377d9`); not released. Left with the owner: AC-14. Follow-ups are in `specs/backlog.md`.

## Feature Folder

`168-option-comparison-answers/changes/option-answer-refresh`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On: 168, 170, 171 and 172 are released, but their `tasks.md` have open rows (168 AC-23 and test rows; 170 AC-12; 171
  AC-11; 172 tasks 2.7 and 5.3, AC-13). This change uses only their released use cases and cards. Confirmed by the owner with Gate B
  on 2026-12-02: these rows do not block it.
- [x] Read `user-story.md`, its references and `docs/domain-glossary.md` ("Option Market").
- [x] No open question blocks this spec (OQ-296 to OQ-299 are answered).
- [x] Other sessions' files are in the tree: stage own hunks only; build and test in a clean worktree.

## Implementation Tasks

### 1. Step 1 — comparison card, end to end

- [x] 1.1 Failing tests first: rebuild rules (AC-04), use case outcomes (AC-06), no side effect (AC-01), card behaviour (AC-03, AC-05,
  AC-08, AC-10).
- [x] 1.2 `OptionComparison.RequestedExpiryDate` (optional), `CurrentVersion = 3`, set in `OptionComparisonPolicy` when the query names
  an expiry; frontend type. Saved version 1 and 2 answers deserialize as before.
- [x] 1.3 Application, `AI/OptionAnswerRefresh/`: `OptionAnswerRefreshRequest` (rebuild rules of requirement 4, comparison only in this
  step), `OptionAnswerRefreshUseCase` (find the message of the owner, rebuild, run `IOptionComparisonUseCase`, typed outcome).
  Dependencies: `IConversationRepository`, `IMessageRepository`, the option use case, `OptionAnswersOptions`. Nothing else.
- [x] 1.4 `IMessageRepository.FindAsync(conversationId, messageId)` and its EF Core implementation: one row by key, no tracking.
- [x] 1.5 `OptionAnswersOptions.RefreshEnabled` (default true) and `RefreshMinimumGapSeconds` (default 15; validated 5 to 300).
- [x] 1.6 `AiFacadeController`: the route of requirement 1, the outcome mapping of requirement 6, the log line; the two availability
  members in `AiFacadeContracts.cs`.
- [x] 1.7 Frontend: `refreshOptionAnswer` server function in `lib/chat.functions.ts`; `lib/chat/option-answer-refresh.ts` (wording,
  outcome mapping, hook with gap, single flight, 10 s limit, per-message result kept for the session);
  `components/app/option-answer-refresh.tsx` (button, data time, status line with `role="status"`).
- [x] 1.8 `message-list.tsx`: give the cards the conversation and message identity through a context that is absent in
  `ReadOnlyAssistantAnswer`; the parents of `MessageList` pass the conversation id.
- [x] 1.9 `option-comparison-card.tsx`: header control, shows the refreshed payload, keeps its tab state; the data time moves from
  the footer to the control. Browser fixture with the control in every layout.
- [x] 1.10 PostgreSQL measurement of the read (NFR) and the E2E test of task group 4.
- [x] 1.11 Docs: `docs/domain-glossary.md` (option answer refresh), `specs/README.md` index entry, 168 `user-story.md` pointer,
  `CHANGELOG.md` under `## [Unreleased]` (`Added`, Persian), the two configuration keys in the configuration reference.
- [x] 1.12 **Checkpoint:** step 1 is reported with its test results (see "Result of step 1"); AC-14 waits for the owner.

### 2. Step 2 — contract analysis, volatility and screen

- [x] 2.1 Failing tests first: rebuild of the three kinds; a round trip of every screen filter field, sort key and direction (AC-12).
- [x] 2.2 Rebuild rules and use case branches for `ContractAnalysis`, `Volatility` and `Screen`; their switches
  (`OptionAnalyticsOptions`) give 503. A screen whose saved filters no longer pass `OptionScreenCriteria.TryCreate` is
  `no_option_answer`.
- [x] 2.3 `option-analytics-card.tsx` (contract analysis and volatility) and `option-screen-card.tsx`: the shared control; each card
  names its own data time (order book for contract analysis and screen, underlying price time for volatility).
- [x] 2.4 Tests and browser fixtures of the three cards; CHANGELOG line.

### 3. Step 3 — scenario

- [x] 3.1 Failing tests first: AC-13.
- [x] 3.2 `OptionScenarioAnalysis.RequestedTargetPrices` (optional), `OptionAnalytics.CurrentVersion = 5`, set by
  `OptionScenarioUseCase`; frontend type.
- [x] 3.3 Rebuild rule and use case branch for `Scenario`; `option-scenario-card.tsx` with the control. The user's choices on the card
  (percent or amount, selected cell) stay.
- [x] 3.4 Tests, browser fixture, CHANGELOG line, the note on scenarios saved before this step.

## Tests

- [x] Unit (`OptionAnswerRefreshTests`): rebuild rules per kind with version 1, 2 and 3 comparison fixtures; expiry rule; contract mark;
  outcomes; switch off; fakes that fail the test on any write.
- [x] Integration, PostgreSQL (`OptionAnswerRefreshE2ETests`): ask, store a newer order book, refresh, compare; credit balance, usage
  rows and message rows unchanged; other user, other tenant, user message, unknown id; duration.
- [x] Architecture tests green; the new use case references no Billing, model or provider type (AC-11).
- [x] Vitest: control states, each outcome line, gap, single flight, read-only, switch off, older API, tab state, wording list.
- [x] Browser: AC-09 for each card of the step. Done for the comparison card (step 1), the contract analysis, volatility and
  screen cards (step 2) and the scenario card (step 3).
- [x] No live provider call and no live model call in any test.

## Definition Of Done

- [~] `dotnet test src/backend/FinancialCopilot.sln --configuration Release`: no failure outside `specs/test-baseline.md`; PostgreSQL
  tests with Docker on; integration results compared with clean `HEAD`. Run once in a clean worktree; the comparison of the
  integration failures with clean `HEAD` was stopped at the owner's word (see "Result of step 1").
- [x] `dotnet ef migrations has-pending-model-changes` reports none for the conversations and the financial DbContexts.
- [x] In `src/frontend`: lint, test and build green; typecheck adds nothing beyond the baseline. Lint was run on the files of this
  change, not on the whole tree.
- [~] Acceptance criteria of the step checked; AC-14 by the owner. AC-01 to AC-13 are checked (AC-12 in step 2, AC-13 in step 3);
  AC-14 is open with the owner.
- [x] Docs and CHANGELOG updated; questions, deferred work and defects recorded.

## Expected Files

- Backend, new: `Application/AI/OptionAnswerRefresh/*` (request, use case, outcome). Changed: `OptionComparisonContracts.cs`,
  `OptionComparisonPolicy.cs`, `OptionAnswersOptions.cs`, `ConversationContracts.cs`, `ConversationRepositories.cs`,
  `AiFacadeController.cs`, `AiFacadeContracts.cs`, DI registration; step 3: `OptionScenarioContracts.cs`, `OptionScenarioUseCase.cs`,
  `OptionAnalyticsContracts.cs`.
- Frontend, new: `lib/chat/option-answer-refresh.ts`, `components/app/option-answer-refresh.tsx`. Changed: `lib/chat.functions.ts`,
  `lib/chat/option-comparison.ts`, `lib/chat/option-analytics.ts`, `message-list.tsx` and its parents, the four cards, fixtures.
- Tests and docs as listed. No migration.

## Risks

- **Message identity of a live answer.** The chat maps `assistantMessageId` to the message id; if a streamed answer has no server id
  until reload, task 1.8 stops and the owner is told.
- **Shared request budget.** Refresh taps count against the user's 60 requests a minute; the gap and single flight keep one card at 4 a minute at most.
- **Screen rebuild.** A filter field that the saved view does not carry exactly makes the screen not refreshable; the round-trip test
  of 2.1 finds it before the card ships.
- **Rollback.** An older image ignores the new payload members and has no route; the client then shows no button (AC-07).

## Rollout (owner)

With the next version after the owner's word. No `.env` change is needed: refresh is on by default. To stop it:
`OptionAnswers__RefreshEnabled=false`. To change the gap: `OptionAnswers__RefreshMinimumGapSeconds`.

## Result of step 1 (2026-12-02)

Done: the read, the rebuild rules for the comparison, payload version 3, the button on the comparison card (desktop chat and `/m`),
tests, docs. Steps 2 and 3 are not started.

**Deviations from the plan**

- **Task 1.6:** the route is in its own `OptionAnswerRefreshController` (same base route, policy and rate limit as
  `AiFacadeController`), which also writes the log line. `AiFacadeController` only gained the two availability members.
- **Task 1.4:** `IMessageRepository.FindAsync` has a default implementation over `ListByConversationAsync`, so the seven test
  doubles of the interface did not change; the stored repository overrides it with the keyed read.
- **Tasks 1.7 and 1.8:** the card imports no server function. The message list gives its cards a refresh scope
  (`OptionAnswerRefreshScopeProvider`: the call, the gap, the capabilities) and the id of the message; the card-side module
  (`option-answer-refresh.tsx`) only draws and keeps the state. The first form, in which the card imported the server function, broke
  the browser fixture of the card (`test:option-comparison-browser`) and was replaced.
- **Task 1.9:** with the control the data time stands beside the button; without it (read-only views, pictures, refresh off) the
  footer line «زمان عمق سفارش» stays as it was.
- **Ops, not in the plan's file list:** `docker-compose.yml` and `.env.example` map `OPTION_ANSWERS_REFRESH_ENABLED` and
  `OPTION_ANSWERS_REFRESH_MINIMUM_GAP_SECONDS`, so the stop switch can be set from the server `.env`.
- **Test of a released change:** `OptionVolumeColumns168Tests` asserted payload version 2; it now asserts 3.
- **Failing tests first (1.1):** the backend unit tests were written before the code; the frontend tests after it.

**Measurement (NFR)**

- PostgreSQL, 200 contracts, pooled connections, the test run alone: median 78 ms for the whole read (fastest 64 ms), of which the
  comparison itself, unchanged by this change, takes 61 ms.
- Inside the whole suite the same five runs took 131 to 286 ms. The requirement of 100 ms is therefore met only on an idle machine.
  The automated assertion is a guard at 500 ms, not the requirement. After that last edit the test was compiled, not run again.
- The message is read with one keyed query; no INSERT, UPDATE or DELETE is sent.

**Tests**

- Backend, clean worktree at `3d363327` plus this change, `dotnet test src/backend/FinancialCopilot.sln -c Release`: architecture 41 of
  41. Unit 5,598 of 5,628; of the 30 failures 27 are in the baseline as committed at `HEAD`, one is BUG-050, and two
  (`TelegramAssistantResponseRenderer089Tests`, `TelegramChannelMonthlyReportHandlerTests`) pass when run alone. Integration 1,219
  passed, 115 failed, 159 skipped of 1,493. One of the 115 was this change's own timing test (above). Two more were timing tests of
  released option features in the same loaded run (`OptionScreen172PostgreSqlTests` p95, `OptionVolumeColumns168PostgreSqlTests`
  read timeout). The other 112 were **not** compared with clean `HEAD`: the comparison run was stopped when the owner said no more
  tests were needed. None of them is in a class of this change; `AiFacadeEndpointTests` (4 failures) uses the conversation
  repositories this change touched and was not checked either.
- This change's own tests: unit 108 of 108 with the comparison tests; `OptionAnswerRefreshE2ETests` 7 of 7 on the in-memory host
  (one of them with a second API client in another tenant), and the PostgreSQL test.
- `dotnet ef migrations has-pending-model-changes`: none for `ConversationDbContext` and `FinancialIngestionDbContext`.
- Frontend: 1,122 of 1,125 pass; the three failures (`fa-terminology`, `markdown-message`, `monthly-product-trend-chart`) are in
  files this change does not touch, and the three browser suites without tests are the known ones. Type errors 37, as in the
  baseline. Build green. `test:option-answer-refresh-browser`: 42 cases; `test:option-comparison-browser`: all cases.

**Open**

- AC-14 (owner): a refreshed card against the source site during the session.
- AC-01 was checked through the usage rows, the reservations and the messages of the conversation, not by reading the credit balance.
- AC-09: the result is announced through a `role="status"` line; it was not heard on a screen reader.
- When only the price of the underlying is newer and the order book is not, the card shows the new price but the data time beside
  the button (the order book's) does not change and no line says so.
- The production value of `TsetmcPolling:OptionOrderBookIntervalSeconds` was not checked.

## Result of step 2 (2026-12-02)

Done: the rebuild rules and use case branches for contract analysis, volatility and screen; the button on the three cards (desktop
chat and `/m`); tests, browser check, docs, CHANGELOG line. AC-12 is checked. Step 3 (scenario) is not started; a scenario message
still answers `no_option_answer`.

**Deviations from the plan**

- **Task 2.1:** the tests were written right after the code, not before it. The round trip covers every filter field (a test fails
  if a new `OptionScreenField` is not written by the screener), every sort key with both directions, the default order with and
  without a direction, and both sides.
- **Outcome of a contract that expired or is no longer listed:** requirement 6 has no code of its own for it, so it answers
  `no_option_contracts` («برای این نماد دیگر قرارداد فعالی فهرست نیست.»). A separate code was written first and taken out again,
  so the API contract of step 1 did not change.
- **Screen without a snapshot** (`NoSnapshot`, only before the first daily job): `no_option_answer`.
- **Task 2.3, screen:** the control names no data time; the card keeps its own group of three data times (snapshot, order book, open
  interest) right under it, so the order book time is not written twice. The volatility card names the underlying price time beside
  the button and keeps «زمان عمق سفارش» in its footer; the contract analysis card moves «زمان عمق سفارش» beside the button as the
  comparison card does.
- **Whether data is newer** is decided on every time a card shows (contract analysis and volatility: order book and underlying;
  screen: snapshot, order book and open interest), not only on the time written beside the button.
- **Test of step 1 repaired:** «stops waiting after ten seconds» failed two runs out of three (the timed-out answer settles a few
  promise steps after the clock); it now waits for the line. Five runs in a row passed.
- **Not in the plan's file list:** `option-analytics-fixture.ts` (the contract and volatility payloads of the card test, shared with
  the refresh tests and the browser fixture); `use-capability-availability.ts` exposes the three card switches the API already sent.

**Tests**

- Backend, clean worktree at `6b96ab29` plus this step: solution build green, no warning. Unit 5,678 of 5,680; the two failures
  (`Feature141DeveloperUatAuthorizationTests`) are in `specs/test-baseline.md` and fail at clean `HEAD` too. This change's unit tests
  80 of 80. Integration: `OptionAnswerRefresh*` 13 of 13 (5 new end to end on the in-memory host: contract analysis with a newer
  book and the same quantity and nothing written, volatility, screen with the same filters and order after a snapshot, scenario
  refused, availability), including the PostgreSQL test. Architecture 41 of 41. The whole integration suite was not run for this
  step.
- Frontend: 1,159 of 1,162; the three failures (`fa-terminology`, `markdown-message`, `monthly-product-trend-chart`) and the three
  browser suites without tests are the known ones of step 1. This step's tests: `option-answer-refresh-analytics.test.tsx`. Lint
  clean on the files of this change. Type errors: none in the files of this change; the tree has 38 against the baseline's 37, the
  extra one in another session's work in progress. Build green.
- `test:option-answer-refresh-browser`: 108 cases (42 comparison, 66 for the three new cards: 1440 to 320 px, both themes, compact,
  newer, same and failed answers). The first run stopped once on a screen case at 360 px (the button's box was not readable for one
  moment); the button was there at that width when probed, and the next whole run passed.

**Open**

- AC-14 (owner) now covers the three cards too: a refreshed card against the source site during the session.
- A screen refresh reads the same daily snapshot until the next nightly job; only book, spread, depth and open interest change in the
  session.

## Result of step 3 (2026-12-02)

Done: payload version 5 with the asked target prices of a scenario, the rebuild rule and use case branch for `Scenario`, the button on
the scenario card (desktop chat and `/m`), tests, browser check, docs, CHANGELOG line. AC-13 is checked. All three steps are
implemented; nothing is released.

**Deviations from the plan**

- **Task 3.1:** the backend code was written before its tests in this step; the tests were then run against it.
- **Rebuild of a scenario:** contract, stance, quantity, the asked changes, target prices, days and volatility shifts. The entry price
  is kept only when the person gave it (`EntryPriceSource` `user`); a price from the order book or the market basis is taken again.
  Changes that a target price was turned into are removed from `RequestedMoves` (recomputed as `round(target / price - 1, 4)`, as
  the scenario use case does), so a refresh does not ask for both. A scenario saved before version 5 has no target prices and asks
  for the saved changes from the new price (the docs and the CHANGELOG line say so).
- **Outcomes of a scenario:** unknown or expired contract → `no_option_contracts`; no underlying price → `no_underlying_price`; every
  other failure of the scenario use case (no entry price, no volatility, no rate, axes over a cap, covered call on a put) →
  `no_option_answer`. `OptionAnalytics:ScenarioEnabled` off → 503.
- **Card state:** the volatility tab, percent or amount, and the price under the chart cursor stay. A tab the new answer lacks falls
  back to the current volatility; the cursor price is held inside the range of the new curves. The plan named a "selected cell";
  the card has no selected cell, the cursor price is its selection.
- **Tests of released features:** `OptionAnalytics170E2ETests` and `OptionScenario171E2ETests` asserted payload version 4; they now
  assert 5.

**Tests**

- Backend, clean worktree at `effe1a64` plus this step: unit and integration test projects build with no warning. Unit tests of the
  refresh, scenario and analytics classes 265 of 265 (`OptionAnswerRefreshTests` adds 22 scenario cases and the scenario case of the switch test). Integration
  `OptionAnswerRefresh*`, `OptionAnalytics170*`, `OptionScenario171*` 66 of 66, among them the new end-to-end refresh of a scenario
  sold at the person's own price (version 5, same position, entry price 150 `user`, same asked change, nothing written, no model or
  provider call). Architecture 41 of 41. The whole unit and integration suites were not run for this step.
- Frontend: 1,164 of 1,169. Three failures are the known ones (`fa-terminology`, `markdown-message`,
  `monthly-product-trend-chart`), with the three browser suites without tests. The other two (`option-practice-panel`,
  `option-practice-ticket`, Feature 174, not touched by this change) passed 35 of 35 when run alone. This step's file
  `option-answer-refresh-analytics.test.tsx`: 21 of 21 (6 new for the scenario card). Lint clean on the files of this
  change. Type errors: none in the files of this change; the tree has 37, as in the baseline. Build green.
- `test:option-answer-refresh-browser`: 130 cases (22 new for the scenario card: 1440 to 320 px, both themes, compact, newer, same
  and failed answers); all passed.

**Open**

- AC-14 (owner) now covers the scenario card too.
