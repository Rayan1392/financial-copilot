# Tasks: Fund total assets in chat

Status: Gate B: Approved by Kamran on 2026-12-15 (card «تأیید برنامه (OQها طبق پیشنهاد)»; OQ-548, OQ-549 as proposed)

## Feature Folder

`209-fund-total-assets`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`, "Recording Approval").
- [x] The features in `Depends On` are done (their `tasks.md` definition of done is ticked).
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-548, OQ-549 proposed values are used until answered).

## Implementation Tasks

### 1. Data (Application + Infrastructure)

- [x] T1 `FundCategoryMember`: add `TotalAssets` and `TotalAssetsPeriodEnd`; fill them in `EfCoreFundCatalogReader` from the
  `latestReports` it already reads (no new query).

### 2. Intent

- [x] T2 `FundCategoryIntentRules`: `ParseRequest` → `(FundCategory, FundCategoryView)`; assets and size words (FR-1) as
  framing that set `Assets`; `Parse` stays for callers that need only the category.
- [x] T3 `FundPortfolioIntentRules`: `AssetsOnly` flag on `FundPortfolioRequest` when an assets word + a size word and no
  portfolio word (FR-7); carried in the task-state slot.

### 3. Answers

- [x] T4 `FundCategoryListCardBuilder.Build(category, members, view)`: schema 2, `View`, `Assets` summary, 62-day window,
  rows by total assets with `ShareOfSum`/`InSum` (FR-4); list view unchanged.
- [x] T5 `FundCategoryListTextComposer`: assets text (FR-5) and NoData text (FR-6); executor passes the view, observer logs it.
- [x] T6 Fund portfolio executor: `AssetsOnly` → short text answer + suggestion (FR-7) via a new
  `FundPortfolioTextComposer.ComposeTotalAssets`.

### 4. Web and Telegram picture

- [x] T7 `src/frontend/src/lib/chat/fund-category-list.ts`: parse schema 2 (`view`, `assets`, row fields); schema 1 still parses.
- [x] T8 `fund-category-list-card.tsx`: summary bar and total-assets/share column in the assets view (FR-8); light/dark,
  phone width; the Telegram picture renders it.

### 5. Docs

- [x] T9 `specs/README.md` index line, `docs/domain-glossary.md` «Fund Total Assets», «چه بپرسم؟» question
  «جمع دارایی صندوق‌های اهرمی» (hidden while the switch is off); backlog line for the list «ارزش بازار» fix.
- [x] T10 CHANGELOG `[Unreleased]` Persian Added line — held back while `FundCategories:ChatEnabled` is off in prod (the
  one-fund answer is not behind the switch, so its own Added line ships).

## Tests

- [x] Unit: intent (AC-1, AC-2, AC-4 wordings, a fund name still wins), card sum/window/order/share (AC-3), text composer,
  one-fund executor (report, no report), switch off (AC-6).
- [x] Frontend (Vitest): parser schema 1 and 2; card assets view renders the summary; list view unchanged (AC-5).

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md` (see PR for the run).
- [x] In `src/frontend`: `npm run lint`, `npm run test` and `npm run build` green, and `npm run typecheck` adds no type error beyond `specs/test-baseline.md`.
- [x] Acceptance criteria in `user-story.md` all checked.
- [x] Reference docs updated: `specs/README.md` index entry, affected `docs/*.md` and `README.md` sections.
- [x] User-visible change: a Persian, user-facing line under `## [Unreleased]` in `CHANGELOG.md`.
- [x] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`; defects found → `specs/bugs.md`.

## Deviations

- FR-1: a plural fund word with an assets word and no size word («دارایی صندوق‌های اهرمی») is also the assets view; a list word
  («لیست دارایی صندوق‌های اهرمی») keeps the list.
- FR-7: «ارزش/اندازه/حجم صندوق اهرم» are size questions on their own; «دارایی» still needs a size word. No new slot: the
  executor reads the question text, and the card carries `TotalAssetsOnly` (web and Telegram show the sentence only).
