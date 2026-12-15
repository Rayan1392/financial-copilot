# Tasks: Fund total assets in chat

Status: Gate A: Approved by Kamran on 2026-12-15 — plan proposed, Gate B not approved

## Feature Folder

`209-fund-total-assets`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`, "Recording Approval").
- [ ] The features in `Depends On` are done (their `tasks.md` definition of done is ticked).
- [ ] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [ ] No open question in `specs/open-questions.md` blocks this spec (OQ-548, OQ-549 proposed values are used until answered).

## Implementation Tasks

### 1. Data (Application + Infrastructure)

- [ ] T1 `FundCategoryMember`: add `TotalAssets` and `TotalAssetsPeriodEnd`; fill them in `EfCoreFundCatalogReader` from the
  `latestReports` it already reads (no new query).

### 2. Intent

- [ ] T2 `FundCategoryIntentRules`: `ParseRequest` → `(FundCategory, FundCategoryView)`; assets and size words (FR-1) as
  framing that set `Assets`; `Parse` stays for callers that need only the category.
- [ ] T3 `FundPortfolioIntentRules`: `AssetsOnly` flag on `FundPortfolioRequest` when an assets word + a size word and no
  portfolio word (FR-7); carried in the task-state slot.

### 3. Answers

- [ ] T4 `FundCategoryListCardBuilder.Build(category, members, view)`: schema 2, `View`, `Assets` summary, 62-day window,
  rows by total assets with `ShareOfSum`/`InSum` (FR-4); list view unchanged.
- [ ] T5 `FundCategoryListTextComposer`: assets text (FR-5) and NoData text (FR-6); executor passes the view, observer logs it.
- [ ] T6 Fund portfolio executor: `AssetsOnly` → short text answer + suggestion (FR-7) via a new
  `FundPortfolioTextComposer.ComposeTotalAssets`.

### 4. Web and Telegram picture

- [ ] T7 `src/frontend/src/lib/chat/fund-category-list.ts`: parse schema 2 (`view`, `assets`, row fields); schema 1 still parses.
- [ ] T8 `fund-category-list-card.tsx`: summary bar and total-assets/share column in the assets view (FR-8); light/dark,
  phone width; the Telegram picture renders it.

### 5. Docs

- [ ] T9 `specs/README.md` index line, `specs/187-fund-categories` cross-link, `docs/` fund answer section, `/guide` example
  questions if the guide lists fund questions; backlog line for the list «ارزش بازار» fix.
- [ ] T10 CHANGELOG `[Unreleased]` Persian Added line — held back while `FundCategories:ChatEnabled` is off in prod (the
  one-fund answer is not behind the switch, so its own Added line ships).

## Tests

- [ ] Unit: intent (AC-1, AC-2, AC-4 wordings, a fund name still wins), card sum/window/order/share (AC-3), text composer,
  one-fund executor (report, no report), switch off (AC-6).
- [ ] Frontend (Vitest): parser schema 1 and 2; card assets view renders the summary; list view unchanged (AC-5).

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] In `src/frontend`: `npm run lint`, `npm run test` and `npm run build` green, and `npm run typecheck` adds no type error beyond `specs/test-baseline.md`.
- [ ] Acceptance criteria in `user-story.md` all checked.
- [ ] Reference docs updated: `specs/README.md` index entry, affected `docs/*.md` and `README.md` sections.
- [ ] User-visible change: a Persian, user-facing line under `## [Unreleased]` in `CHANGELOG.md`.
- [ ] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`; defects found → `specs/bugs.md`.
