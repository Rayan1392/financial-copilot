# Tasks: Sapio Product Guide («راهنمای ساپیو»)

Status: Gate B: Approved by Kamran on 2026-12-06 (decision card «تأیید و اجرا»)

## Feature Folder

`186-sapio-product-guide`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`, "Recording Approval").
- [x] The features in `Depends On` are done (183).
- [x] Read `user-story.md`, `design-proposal.md`, `guide-content.md` and the referenced code.
- [x] OQ-387 to OQ-390 answered (Gate A, as proposed).

## Delivery

One PR to `develop`, switch `ProductGuide:Enabled` off by default. The page and endpoint are visible on release; the
chat answer starts when the owner turns the switch on. No database migration.

## Implementation Tasks

### 1. Guide document (backend, Application)

Folder: `src/backend/FinancialCopilot.Application/AI/ProductGuide/`.

- [x] 1.1 Records `ProductGuideSection`, `ProductGuideStep`, `ProductGuideView`; route list `ProductGuideRoutes`
      (known public/app paths) validated at construction.
- [x] 1.2 `ProductGuideContent`: the hand-written sections from `guide-content.md` after the owner's review.
- [x] 1.3 `IProductGuideDocument` + implementation: sections + listed catalog topics/questions from
      `IAskableQuestionCatalog` for a moment in time; `RenderForModel()` produces the compact text given to the model.
- [x] 1.4 Register in `ServiceCollectionExtensions`.

### 2. Guide answer (backend, Application + Infrastructure)

- [x] 2.1 `ProductGuideOptions` (`Enabled`, `Model`, `TimeoutSeconds`, `MaxQuestionLength`, `DailyLimitPerUser`,
      `GuideUrl`) bound and validated on start; defaults in `appsettings.json` with `Enabled: false`.
- [x] 2.2 `ProductGuideFallbackEligibility` (pure) with one reason code per exclusion (requirement 5).
- [x] 2.3 `IProductGuideAnswerModel` port and `LlmProductGuideAnswerModel` (structured output contract, timeout, no
      retry, path validation, usage under operation `ProductGuide.Answer`).
- [x] 2.4 Daily counter port `IProductGuideUsageCounter`: decide between existing message metadata and an in-memory
      per-user counter after reading the message persistence model; report the choice. **Choice:** in-memory per user and
      Tehran day (`InMemoryProductGuideUsageCounter`), no schema change; a restart only gives a few extra free answers.
- [x] 2.5 `ProductGuideFallbackHandler.TryAnswerAsync`: eligibility → cap → model → reply composition (requirement 7);
      never throws for an expected failure.
- [x] 2.6 Hook in `FinancialCopilotWorkflowDefinition` outcome step, after `TrySymbolGroundedFallbackOfferAsync` and
      only when no analysis offer: replace `groundedAnswer` text and add the follow-up action; outcome, reason,
      telemetry and billing inputs untouched. **Deviation:** no extra follow-up action; the guide link is the last line
      of the text (as `OptionGuideLine` does), so the existing suggestions stay exactly as they are. The text is replaced
      only when it equals the generic text (`IsGenericNonAnswer`).
- [x] 2.7 Billing: exclude `ProductGuide.Answer` usage from the turn's charge in `AiFacadeBillingHook` (Legacy and
      UsageBased); prove with a test. **Done without touching the billing hook:** the guide call runs under its own usage
      key `<correlationId>:product-guide`, which the turn's settlement never claims; integration test
      `GuideAnswer_ChargesExactlyWhatTheSwitchedOffTurnCharges`.
- [~] 2.8 Admin conversation log: `guide_answer` marker on those turns. **Deferred (deviation):** needs a payload field, the admin API and the admin page; for now the structured log line «Product guide answer evaluated» (Replaced, Reason, Disposition, Channel, CorrelationId) shows every guide-answered turn. Backlog.
- [x] 2.9 Structured log line (requirement 10).

### 3. API

- [x] 3.1 `GET /api/ai/v1/guide` in `AiFacadeController` (anonymous, 5-minute cache); response records in
      `FinancialCopilot.API/Contracts`; the controller only maps the view.

### 4. Frontend

- [x] 4.1 `lib/product-guide/` server function, query hook (one key, 5 minutes, no retry) and types.
- [x] 4.2 Route `/guide` and component `components/app/product-guide/` (cards, topics with question links, not-supported
      block; loading/error/empty; phone layout).
- [x] 4.3 Entry points: chat header menu and account menu item «راهنمای ساپیو».
- [x] 4.4 Chat link from a question: reuse the Feature 183 question-to-chat path.

### 5. Telegram

- [x] 5.1 One line with the absolute guide URL in `/start` and `/help`.

### 6. Docs and release

- [x] 6.1 `docs/` AI query path note for the guide step; `specs/README.md` index row.
- [x] 6.2 CHANGELOG `[Unreleased]` Persian line for the guide page; the chat-answer line is added when the switch is
      turned on in production.

## Tests

- [x] Unit: eligibility (each exclusion), reply composition (each disposition and failure), path validation, cap,
      document route/topic consistency (AC-3, AC-5, AC-7, AC-9).
- [x] Workflow: switch off = identical reply (AC-1); switch on with fake model answers the options question (AC-2);
      Feature 163 offer wins (AC-4); billing unchanged on/off incl. UsageBased (AC-6); Telegram channel (AC-10).
- [x] Architecture tests stay green (Application does not reference Infrastructure).
- [x] Frontend Vitest: page states, question link, menu entries (AC-8).

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green; no failure outside `specs/test-baseline.md`. Unit 6840/6844 (the 2 baseline `Feature141DeveloperUatAuthorizationTests` + 2 env-only `TelegramAssistantResponseRenderer089Tests`), architecture 45/45, integration: the same 38 env-only failures as clean `develop` in this container (plus `FoundationEndpointTests.Health…`, which also fails on `develop` when run alone); Feature 186 integration 6/6.
- [x] Frontend type check, lint and Vitest green for every touched file; the 3 Vitest and 3 browser-script failures of the full run are pre-existing (fa-terminology «رمز عبور», markdown-message, monthly-product-trend-chart) and in files this feature does not touch.
- [x] Acceptance criteria AC-1 to AC-10 met; AC-11 listed for the owner's production check.
- [x] Reference docs updated (`specs/README.md`, CHANGELOG `[Unreleased]`, `.env.example`, docker compose); no new warnings.
