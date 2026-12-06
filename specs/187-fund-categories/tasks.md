# Tasks: Fund Categories, Category Lists In Chat, And A Fund-Types Guide

Status: Gate A: Approved by Kamran on 2026-12-06 — plan proposed, Gate B not approved

## Feature Folder

`187-fund-categories`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [ ] The features in `Depends On` are done.
- [ ] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [ ] No open question in `specs/open-questions.md` blocks this spec (OQ-391–395 answered at Gate A).

## Implementation Tasks

### 1. Domain (`FinancialCopilot.Domain/Financial/FundCatalog`)

- [ ] T1 `FundCategory` enum + `FundCategoryFamily` + Persian labels (one owner).
- [ ] T2 `FundNameCategoryRules`: normalization and ordered rules (requirement 3), returning category, suggestion and evidence.
- [ ] T3 `FundClassification` aggregate: automatic vs admin results, override with reason, "admin wins" invariant.
- [ ] T4 `FundListingKey` and the board-copy rule (main symbol + digit, same name → one fund).

### 2. Persistence and classification run

- [ ] T5 `FundClassificationRow` + configuration + migration `Feature187FundClassifications` (additive only).
- [ ] T6 Universe reader (traded «IRT» units ∪ unlisted `InvestmentFunds`), read-only over existing tables.
- [ ] T7 Nadpco `FundTypeTitle` → `FundCategory` mapping table (anticorruption, Infrastructure), unmapped titles logged.
- [ ] T8 Portfolio evidence for «کالای» funds from `FundCommodityCertificatePositions` (latest active report).
- [ ] T9 Use cases: dry run, apply, override, list; audit lines; run after the TSETMC instrument sync behind
      `FundCategories:ClassificationEnabled` (default false).

### 3. Admin

- [ ] T10 `AdminFundCategoriesController` (4 endpoints, admin policy).
- [ ] T11 «دسته‌بندی صندوق‌ها» tab: counts, Unknown queue, override dialog with reason, dry-run and apply buttons.

### 4. Chat

- [ ] T12 `FundCategoryIntentRules` (requirement 8) wired before `FundPortfolioIntentRules`, behind `FundCategories:ChatEnabled`.
- [ ] T13 `FundCategoryListCapabilityExecutor`: list query with the day's prices, paging, 5-minute cache, billing status
      `FundCategoryListAnswered` (1 credit), free empty/clarification reply.
- [ ] T14 Web card `FundCategoryListCard` + Telegram text composer (15 rows per message).
- [ ] T15 F183 catalog entries under «صندوق‌ها» shown only when `ChatEnabled`.

### 5. Guide page

- [ ] T16 `src/frontend/src/lib/funds-guide/content.ts` + `/funds-guide` route (pattern of `/options-guide`); draft text
      sent to the owner as a file before merge.
- [ ] T17 Links from `/market-guide` and from the chat card; a `/guide` link once F186 is merged (else backlog line).

### 6. Rollout

- [ ] T18 Release with both switches off; the owner runs the dry run on `/admin/fund-portfolio`; I post counts per category,
      per source and the Unknown list.
- [ ] T19 After the owner's OK: apply, review Unknowns, turn on `ClassificationEnabled`, then `ChatEnabled`.
- [ ] T20 CHANGELOG: guide line ships with the release; the chat line ships when `ChatEnabled` is turned on.

## Tests

- [ ] Unit: rules with real prod names, board copies, admin-wins invariant, intent positives and negatives, billing status.
- [ ] Routing regression: all existing fund portfolio, fund holders, F184, BUG-100 tests with `ChatEnabled` on and off.
- [ ] Integration: migration, universe reader, list query and paging (Testcontainers Postgres, as other fund tests).
- [ ] Architecture tests: the FundCatalog domain references no Infrastructure type.
- [ ] Frontend (Vitest): card, admin tab, guide content and navigation tests.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] `dotnet ef migrations has-pending-model-changes --context FinancialProviderDbContext` reports none.
- [ ] In `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no new error.
- [ ] Acceptance criteria in `user-story.md` all checked.
- [ ] `specs/README.md` index entry; `docs/domain-glossary.md` gets «دستهٔ صندوق» (fund category).
- [ ] CHANGELOG lines as in T20.
- [ ] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md` (phase 2 map, phase 3 yields).
