# Tasks: Fund Categories, Category Lists In Chat, And A Fund-Types Guide

Status: Gate B: Approved by Kamran on 2026-12-06 (decision card «تأیید Gate B»)

## Feature Folder

`187-fund-categories`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done.
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-391–395 answered at Gate A).

## Implementation Tasks

### 1. Domain (`FinancialCopilot.Domain/Financial/FundCatalog`)

- [x] T1 `FundCategory` enum + `FundCategoryFamily` + Persian labels (one owner).
- [x] T2 `FundNameCategoryRules`: normalization and ordered rules (requirement 3), returning category, suggestion and evidence.
- [x] T3 `FundClassification` aggregate: automatic vs admin results, override with reason, "admin wins" invariant.
- [x] T4 `FundListingKey` and the board-copy rule (main symbol + digit, same name → one fund).

### 2. Persistence and classification run

- [x] T5 `FundClassificationRow` + configuration + migration `Feature187FundClassifications` (additive only).
- [x] T6 Universe reader (traded «IRT» units ∪ unlisted `InvestmentFunds`), read-only over existing tables.
- [x] T7 Nadpco `FundTypeTitle` → `FundCategory` mapping table (anticorruption, Infrastructure), unmapped titles logged.
- [x] T8 Portfolio evidence for «کالای» funds from `FundCommodityCertificatePositions` (latest active report).
- [x] T9 Use cases: dry run, apply, override, list; audit lines; run after the TSETMC instrument sync behind
      `FundCategories:ClassificationEnabled` (default false).

### 3. Admin

- [x] T10 `AdminFundCategoriesController` (4 endpoints, admin policy).
- [x] T11 «دسته‌بندی صندوق‌ها» tab: counts, Unknown queue, override dialog with reason, dry-run and apply buttons.

### 4. Chat

- [x] T12 `FundCategoryIntentRules` (requirement 8) wired before `FundPortfolioIntentRules`, behind `FundCategories:ChatEnabled`.
- [x] T13 `FundCategoryListCapabilityExecutor`: list query with the day's prices, paging, 5-minute cache, billing status
      `FundCategoryListAnswered` (1 credit), free empty/clarification reply.
- [x] T14 Web card `FundCategoryListCard` + Telegram text composer (15 rows per message).
- [x] T15 F183 catalog entries under «صندوق‌ها» shown only when `ChatEnabled`.

### 5. Guide page

- [x] T16 `src/frontend/src/lib/funds-guide/content.ts` + `/funds-guide` route (pattern of `/options-guide`); draft text
      sent to the owner as a file before merge.
- [x] T17 Links from `/market-guide` and from the chat card; a `/guide` link once F186 is merged (else backlog line).

### 6. Rollout

- [ ] T18 Release with both switches off; the owner runs the dry run on `/admin/fund-portfolio`; I post counts per category,
      per source and the Unknown list.
- [ ] T19 After the owner's OK: apply, review Unknowns, turn on `ClassificationEnabled`, then `ChatEnabled`.
- [ ] T20 CHANGELOG: guide line ships with the release; the chat line ships when `ChatEnabled` is turned on.

## Tests

- [x] Unit: rules with real prod names, board copies, admin-wins invariant, intent positives and negatives, billing status.
- [x] Routing regression: all existing fund portfolio, fund holders, F184, BUG-100 tests with `ChatEnabled` on and off.
- [x] Integration: migration, universe reader, list query and paging (Testcontainers Postgres, as other fund tests).
- [x] Architecture tests: the FundCatalog domain references no Infrastructure type.
- [x] Frontend (Vitest): card, admin tab, guide content and navigation tests.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [x] `dotnet ef migrations has-pending-model-changes --context FinancialProviderDbContext` reports none.
- [ ] In `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no new error.
- [ ] Acceptance criteria in `user-story.md` all checked.
- [x] `specs/README.md` index entry; `docs/domain-glossary.md` gets «دستهٔ صندوق» (fund category).
- [ ] CHANGELOG lines as in T20.
- [ ] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md` (phase 2 map, phase 3 yields).

## Implementation Notes (2026-12-06)

- Deviations, reported to the owner: the web card pages client-side («نمایش بیشتر», 30 rows) instead of a chat «ادامه»
  follow-up; the Telegram/stored text names the first 30 funds and «و N صندوق دیگر» instead of 15-row messages; the text
  carries no URL (a relative path is useless in Telegram). The daily run is a worker job at 20:30 Tehran instead of a hook
  in the TSETMC sync (no coupling to the sync).
- Owner additions on 2026-12-06: the official-name list `ETF_Funds_Names.xlsx` is embedded as
  `Infrastructure/Financial/FundCatalog/Data/fund-official-names.tsv` (second name source); a kindless name with shares
  ≥ 70% of total assets is «سهامی عادی» (source Portfolio; decision card «بله، خودکار»). New name rules from that list:
  «صنایع» → sector, «اوراق دولتی» → fixed income; silver certificates decide silver funds.
- Test results: unit green except the 2 baseline `Feature141DeveloperUatAuthorizationTests` and 2
  `TelegramAssistantResponseRenderer089Tests` that fail in this container for culture/font reasons (unrelated); the
  integration suite's failures in this container are the same set on `develop` (checked on a sample of 39 tests).
