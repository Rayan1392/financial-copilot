# Tasks: monthly production and sales quantity chart

Status: Gate A and Gate B: Approved by the owner on 2026-11-30

## Feature Folder

`077-ai-monthly-production-sales-trend-query/changes/production-sales-quantity-chart`

Paths below are relative to `src/backend/FinancialCopilot.<Layer>` and `src/frontend/src`.

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] OQ-236 is answered (a).
- [x] Record the failures of the unit, integration and frontend runs on a clean HEAD, for comparison.

## Implementation Tasks

### 1. Policy and contracts (Application/FinancialData/MonthlyReports)

- [x] 1.1 Failing tests first: `ProductionSalesQuantityPolicy077Tests` (AC-01 to AC-05, window, changes, ratio, notes).
- [x] 1.2 `ProductionSalesQuantityContracts.cs`: input rows, `ProductionSalesTrendResult` (schema version 1), statuses,
      port `IProductionSalesQuantityReader`, `ProductionSalesTrendOptions`.
- [x] 1.3 `ProductionSalesUnit` (normalization, not-selectable units) and `ProductionSalesQuantityPolicy` (pure).
- [x] 1.4 `ProductionSalesTrendTextComposer` (Persian answer and non-answers) with tests.

### 2. Read adapter (Infrastructure/Financial)

- [x] 2.1 `EfCoreProductionSalesQuantityReader` through `MonthlySalesSourceSelection`; bounded window, no tracking.
- [x] 2.2 PostgreSQL integration test: unaccepted, other provider and non-product reports are not read. If Docker is not
      available when it is run, the report says so.
- [x] 2.3 Read-only check on the local database: run the policy for all companies and compare with design 2.6 (460 of 462).

### 3. Routing and capability (V2)

- [x] 3.1 `ProductionSalesTrendIntentRules.TryMatch` with the table test of AC-06, English wordings included.
- [x] 3.2 Route constant, catalog definition (`GateRoutedOnly`), data requirements, `ChatCapabilityAvailability`,
      `SemanticCapabilityExecutionContracts`, `AiQueryBillingOperationSelector`, detected intent.
- [x] 3.3 `ConversationTaskStateContracts.PrepareAsync`: match before the sales trend, after the more specific rules.
- [x] 3.4 `FinancialCopilotWorkflowDefinition`: the sales-trend bypass (line 562) and the other direct sales-trend branches
      do not take a `production_sales_trend` frame. `MonthlyActivityTrendIntentRules` is not changed.
- [x] 3.5 `ProductionSalesTrendCapabilityExecutor` with the Feature 158 coverage reasons and the log entry.
- [x] 3.6 DI and options; `appsettings.json`, `docker-compose.yml`, `.env.example` (`PRODUCTION_SALES_TREND_ENABLED`,
      default false). Production reads only `appsettings.Production.json` and the server `.env`: the default needs no change.

### 4. Payload through the system

- [x] 4.1 Workflow messages and runner, `AiQueryResponse`, `ConversationContracts`, `MessagePersistenceFunction`.
- [x] 4.2 `AiFacadeContracts`, `AiFacadeHttpMapper`, `AiFacadeController` (availability flag); admin log payload list.
- [x] 4.3 Billing: 2 credits for `Available`, zero otherwise.
- [x] 4.4 Follow-ups in both directions (`RelatedFollowUpTexts`, `RelatedCapabilityFollowUpProviders`), switch aware.
- [x] 4.5 `ProductionSalesTrend077E2ETests` (AC-07, AC-08), with fakes only.

### 5. Telegram

- [x] 5.1 `TelegramChannelMonthlyReportHandler` asks «روند فروش ماهانه {symbol}»; regression tests with the switch on and
      off. Same commit as task 3.
- [x] 5.2 `TelegramAssistantResponseRenderer`: text of the new payload.
- [x] 5.3 `TelegramProductionSalesChartRenderer` (default view PNG) using the shared drawing parts of the monthly renderer;
      the help example in `TelegramAiAssistantAdapter` stays valid with the switch on and off.

### 6. Frontend

- [x] 6.1 Extract the sales chart palette to one shared owner with no visual change; add the production/sales pair.
- [x] 6.2 `lib/chat/production-sales-trend.ts`: parser with validation (an invalid payload falls back to the text answer),
      view model and tests.
- [x] 6.3 `production-sales-trend-card.tsx` and the phone variant: two views, tiles, ratio, legend, tooltip, table, notes.
- [x] 6.4 Block mapper, `message-list.tsx`, `chat.functions.ts`, text copy.
- [x] 6.5 Image copy and share of the visible view (`AnswerPictureContext`).
- [x] 6.6 `symbol-prompts.ts`, `symbol-actions-menu.tsx`, `symbol-sheet.tsx`, `use-capability-availability.ts`.
- [x] 6.7 `scripts/production-sales-trend-card.browser.mjs` with a fixture page: 360, 390 and 1280 px, light and dark, both
      views, share picture; look at every picture.

### 7. Documents

- [x] 7.1 `specs/README.md` (index entry and the OQ-236 rule text), `docs/architecture.md`, `docs/domain-glossary.md`
      («مقدار تولید», «مقدار فروش», «واحد مبنای شرکت»).
- [x] 7.2 `CHANGELOG.md` `[Unreleased]`: Persian line, only if the owner releases it switched on.

## Tests

- [x] Unit, integration and architecture tests as above; Vitest from the uppercase `C:` path.
- [x] No live LLM call in any test or check.

## Rollout and rollback

1. Release with the switch off. 2. The owner sets `PRODUCTION_SALES_TREND_ENABLED=true` in the server `.env` and restarts
the API. 3. Check AC-16. Rollback: set it to false and restart. There is no data to undo.

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release`: no failure outside `specs/test-baseline.md`
      and the clean-HEAD record.
- [x] No pending model changes (no migration expected).
- [~] `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no error.
- [~] Acceptance criteria checked. AC-16 confirmed by the owner on 2026-11-30 (production,
      v1.44.0, switch on). Real-device sharing (AC-13) stays open until the owner confirms it.
- [x] Reference docs, open questions, backlog and bugs updated.

## Verification record (2026-11-30, uncommitted tree on HEAD 219c29e7)

Compared by test name with a clean-HEAD worktree of 219c29e7:

| Run | Clean HEAD | This change | New failures |
|---|---|---|---|
| Unit (Release) | 28 failed / 5,098 passed | 28 failed / 5,202 passed (twice) | none |
| Architecture | 33 passed | 33 passed | none |
| Integration (PostgreSQL in Docker) | 254 failed / 950 passed / 159 skipped | 251 failed / 970 passed / 159 skipped | none |
| Vitest | 5 tests and 3 scripts failed | 3 tests and the same 3 scripts failed | none |
| Typecheck | 37 errors | 37 errors, same files | none |

- `npm run build` green. ESLint on the changed files: only the CRLF noise of this tree and the react-refresh warning that the
  other browser fixtures have. Lint and the full Vitest run are not green on clean HEAD, so that box is `[~]`.
- Model changes: none from this change. `FinancialProviderDbContext` reports pending changes on clean HEAD too (BUG-067).
- Task 2.3: 464 companies on the local database in 19 s: 460 `Available`, 2 `NoProductionQuantity`, 2 `NoUsableUnit`.
- `Monthly_trend_is_rendered_as_a_deterministic_png_with_a_concise_caption` (existing, starts real browsers) failed once in a
  run under load, then passed in 2 full runs and 4 runs alone; this change does not touch what it renders.
- Browser check: `evidence/browser/`. No live LLM call was made.

## Deviations

1. AC-01: the left-out share of بکابل is 0.1857 %, shown as 0.19 %; the approved text said 0.18 %.
2. The contracts are in `FinancialData/ProductionSales`, not `FinancialData/MonthlyReports`.
3. «بررسی» is accepted as an explicit filler word, so the Telegram help example stays valid with the switch on.
4. An explicit request without a company uses the company of the active task, or asks for one.
5. The button to this answer is added to the sales chart only when the company has quantities.
6. The card draws its bars with plain HTML, not Recharts; one component serves desktop and phone.
7. Quantities of 100,000 and more are shown without decimals.
8. AC-15: the only changed sales-chart expectation is the question text of the Telegram channel handler.
9. Test infrastructure: the materialization interceptor of `Feature148ChatHost` became one shared instance. Every host had
   its own, EF Core counts each as an internal service provider, and the two new hosts passed the limit of 20 (64 unrelated
   PostgreSQL tests failed in the full run until this change).
