# Tasks: Sapio Product Guide («راهنمای ساپیو»)

Status: Gate A: Approved by Kamran on 2026-12-06 — plan proposed, Gate B not approved

## Feature Folder

`186-sapio-product-guide`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`, "Recording Approval").
- [ ] The features in `Depends On` are done (183).
- [ ] Read `user-story.md`, `design-proposal.md`, `guide-content.md` and the referenced code.
- [ ] OQ-387 to OQ-390 answered (Gate A, as proposed).

## Delivery

One PR to `develop`, switch `ProductGuide:Enabled` off by default. The page and endpoint are visible on release; the
chat answer starts when the owner turns the switch on. No database migration.

## Implementation Tasks

### 1. Guide document (backend, Application)

Folder: `src/backend/FinancialCopilot.Application/AI/ProductGuide/`.

- [ ] 1.1 Records `ProductGuideSection`, `ProductGuideStep`, `ProductGuideView`; route list `ProductGuideRoutes`
      (known public/app paths) validated at construction.
- [ ] 1.2 `ProductGuideContent`: the hand-written sections from `guide-content.md` after the owner's review.
- [ ] 1.3 `IProductGuideDocument` + implementation: sections + listed catalog topics/questions from
      `IAskableQuestionCatalog` for a moment in time; `RenderForModel()` produces the compact text given to the model.
- [ ] 1.4 Register in `ServiceCollectionExtensions`.

### 2. Guide answer (backend, Application + Infrastructure)

- [ ] 2.1 `ProductGuideOptions` (`Enabled`, `Model`, `TimeoutSeconds`, `MaxQuestionLength`, `DailyLimitPerUser`,
      `GuideUrl`) bound and validated on start; defaults in `appsettings.json` with `Enabled: false`.
- [ ] 2.2 `ProductGuideFallbackEligibility` (pure) with one reason code per exclusion (requirement 5).
- [ ] 2.3 `IProductGuideAnswerModel` port and `LlmProductGuideAnswerModel` (structured output contract, timeout, no
      retry, path validation, usage under operation `ProductGuide.Answer`).
- [ ] 2.4 Daily counter port `IProductGuideUsageCounter`: decide between existing message metadata and an in-memory
      per-user counter after reading the message persistence model; report the choice.
- [ ] 2.5 `ProductGuideFallbackHandler.TryAnswerAsync`: eligibility → cap → model → reply composition (requirement 7);
      never throws for an expected failure.
- [ ] 2.6 Hook in `FinancialCopilotWorkflowDefinition` outcome step, after `TrySymbolGroundedFallbackOfferAsync` and
      only when no analysis offer: replace `groundedAnswer` text and add the follow-up action; outcome, reason,
      telemetry and billing inputs untouched.
- [ ] 2.7 Billing: exclude `ProductGuide.Answer` usage from the turn's charge in `AiFacadeBillingHook` (Legacy and
      UsageBased); prove with a test.
- [ ] 2.8 Admin conversation log: `guide_answer` marker on those turns.
- [ ] 2.9 Structured log line (requirement 10).

### 3. API

- [ ] 3.1 `GET /api/ai/v1/guide` in `AiFacadeController` (anonymous, 5-minute cache); response records in
      `FinancialCopilot.API/Contracts`; the controller only maps the view.

### 4. Frontend

- [ ] 4.1 `lib/product-guide/` server function, query hook (one key, 5 minutes, no retry) and types.
- [ ] 4.2 Route `/guide` and component `components/app/product-guide/` (cards, topics with question links, not-supported
      block; loading/error/empty; phone layout).
- [ ] 4.3 Entry points: chat header menu and account menu item «راهنمای ساپیو».
- [ ] 4.4 Chat link from a question: reuse the Feature 183 question-to-chat path.

### 5. Telegram

- [ ] 5.1 One line with the absolute guide URL in `/start` and `/help`.

### 6. Docs and release

- [ ] 6.1 `docs/` AI query path note for the guide step; `specs/README.md` index row.
- [ ] 6.2 CHANGELOG `[Unreleased]` Persian line for the guide page; the chat-answer line is added when the switch is
      turned on in production.

## Tests

- [ ] Unit: eligibility (each exclusion), reply composition (each disposition and failure), path validation, cap,
      document route/topic consistency (AC-3, AC-5, AC-7, AC-9).
- [ ] Workflow: switch off = identical reply (AC-1); switch on with fake model answers the options question (AC-2);
      Feature 163 offer wins (AC-4); billing unchanged on/off incl. UsageBased (AC-6); Telegram channel (AC-10).
- [ ] Architecture tests stay green (Application does not reference Infrastructure).
- [ ] Frontend Vitest: page states, question link, menu entries (AC-8).

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green; no failure outside `specs/test-baseline.md`.
- [ ] Frontend type check, lint and Vitest green.
- [ ] Acceptance criteria AC-1 to AC-10 met; AC-11 listed for the owner's production check.
- [ ] Reference docs updated; no new warnings.
