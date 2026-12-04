# Tasks: TSETMC Major Shareholders Sync («سهامداران عمده»)

Status: Gate B: Approved by Kamran on 2026-12-03 (with the snapshot dating rule of requirement 5 and OQ-332)

## Feature Folder

`181-tsetmc-major-shareholders`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`, "Recording Approval").
- [x] The features in `Depends On` are done (none).
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-327 – OQ-332 answered).
- [x] Work on branch `feature/181-tsetmc-major-shareholders` from `develop`; generate the migration on top of the latest `develop` migrations of `FinancialIngestionDbContext`.

## Implementation Tasks

### 1. Fixtures and domain (`FinancialCopilot.Domain/Financial/Shareholders/`)

- [x] 1.1 Save the 2026-12-03 probe responses as test fixtures (`tests/FinancialCopilot.UnitTests/Fixtures/Feature181/`): فولاد `Last`, فولاد dated 20261202, شپنا `Last` + dated (lists that differ between dates).
- [x] 1.2 `ShareholderName` value object (raw + key; uses `PersianSymbolNormalizer` letter folding plus ZWNJ/space folding).
- [x] 1.3 `MajorShareholding`, `ShareholdingSnapshot` (merge duplicate keys, drop invalid rows with a count, total ≤ 100.5, fingerprint).
- [x] 1.4 `ShareholdingComparison.Compare` → `HolderChange` list (Entered/Left/Increased/Decreased/Unchanged).
- [x] 1.5 `ShareholdingAcceptance` (first, changed, unchanged, empty-after-non-empty, refused).
- [x] 1.6 `ShareholderPublication.IsNew(published, lastCompleted)` and `ShareholderAttemptSchedule` (weekly `Day HH:mm` slots in IRST → the due slot and the next slot for a given UTC instant; missed-slot rule of 6 hours).

### 2. Application (`FinancialCopilot.Application/FinancialData/Shareholders/`)

- [x] 2.1 Ports: `IMajorShareholdersSource` (`GetLatestAsync`, `GetPublishedDatesAsync(insCode, date)`), `IShareholdingSnapshotStore`, `IShareholderSyncRunStore` (queue, lease, progress, complete), `IShareholderInstrumentCatalog` (all ordinary shares; one by code).
- [x] 2.2 Use case `SyncMajorShareholders` (all symbols / single symbol; per-instrument outcome; consecutive-failure abort; cancellation; progress every 25 instruments).
- [x] 2.3 Use case `RunScheduledShareholderAttempt` (slot → publication check → `NoNewData` / `CheckFailed` / full run).
- [x] 2.4 Queries `GetShareholderSyncStatus`, `GetInstrumentShareholders`.
- [x] 2.5 Options `TsetmcShareholdersOptions` (section `TsetmcShareholders`) with validation; defaults as in the story.

### 3. Infrastructure

- [x] 3.1 `TsetmcShareholderCdnClient` (typed `HttpClient`: timeout, size cap, retry on timeout/5xx/429 with jitter, User-Agent, JSON → application rows) under `Financial/Providers/Tsetmc/Shareholders/`.
- [x] 3.2 Rows + EF configurations for the three tables; migration `Feature181MajorShareholders`; `has-pending-model-changes` clean.
- [x] 3.3 EF stores: snapshot store (latest per instrument, insert/replace in one transaction), run store (queue, lease with `LeaseExpiresAt`, `Abandoned` takeover, unique slot), instrument catalog (`IRO…`, active, one per ISIN).
- [x] 3.4 DI registration in `ServiceCollectionExtensions` (options `ValidateOnStart`, `AddHttpClient`), API and Worker.

### 4. Worker

- [x] 4.1 `MajorShareholdersSyncWorker`: every 15 s picks up a queued run; checks the due slot and runs `RunScheduledShareholderAttempt` once per slot; marks its own `Running` run `Abandoned` on start-up recovery; register in `Worker/Program.cs`.
- [x] 4.2 `TsetmcShareholders` section in `Worker/appsettings.json` and `API/appsettings.json` (switches off), `.env.example` lines without secrets.

### 5. API

- [x] 5.1 `AdminShareholdersController` (`DataAdmin`): `POST /sync`, `GET /status`, `GET /{instrumentCode}`; contracts in `API/Contracts/AdminShareholdersContracts.cs`; audit log line with the actor.

### 6. Frontend (`src/frontend`)

- [x] 6.1 Client `integrations/financial-copilot/shareholders-admin-client.ts`.
- [x] 6.2 Page `components/admin/major-shareholders-page.tsx` + route `routes/admin_.data.shareholders.tsx` + menu item «سهامداران عمده» in `data-management-shell.tsx` (group «منابع داده»); status card, run-all with confirmation and progress, symbol picker (`FundInstrumentPicker` kind `security`), holder table with change badges, recent runs.

### 7. Documentation

- [x] 7.1 `docs/providers/` (or `docs/tsetmc-webservice-datasource.md`): the CDN endpoints, the date convention, the schedule, config keys, failure behaviour.
- [x] 7.2 `docs/domain-glossary.md` terms; `specs/README.md` index entry; `specs/backlog.md` (chat answers, alerts, dated backfill, holder → company link).
- [x] 7.3 `CHANGELOG.md` `[Unreleased]` Persian line for admins, with the exact switch keys in the release notes.

## Tests

- [x] Unit: domain (1.2–1.6), use cases with fakes (2.2–2.4), adapter with a fake `HttpMessageHandler` (3.1), worker slot logic with `FakeTimeProvider` (4.1) — AC-01, AC-02, AC-04, AC-05, AC-09.
- [x] PostgreSQL integration: migration, unique keys, change-only storage, replace on correction, lease takeover — AC-03, AC-06.
- [x] HTTP integration: controller status codes and authorization — AC-07.
- [x] Architecture tests: Domain/Application free of EF, `HttpClient` and API types.
- [x] Frontend (Vitest): page states (idle, running, failed run, single symbol with badges, switch off) — AC-08.
- [x] No test makes a live call to TSETMC.

## Deviations From The Plan (implementation, 2026-12-03)

- Instrument scope: ISIN prefixes `IRO1`, `IRO3`, `IRO5`, `IRO7` instead of every `IRO…` (the others are options and other types; checked on the TSETMC market watch). One row per instrument code.
- Refused lists (total above 100.5%) are counted as `Refused` in their own column, not as failures, and do not count toward the consecutive-failure limit.
- The page searches symbols through a new endpoint `GET /instruments?query=` instead of `FundInstrumentPicker`, which does not return the TSETMC instrument code.
- Instrument codes are written as JSON strings (17-digit codes exceed what a JavaScript number holds exactly); `/sync` accepts a string or a number.
- `GET /{instrumentCode}` returns 404 only for an instrument that is not an active ordinary share; with no snapshot it returns 200 with `observedOn` null.
- Run progress is shown as counts, not as a bar.

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`. — 2026-12-04 on 5052da48: architecture 45/45; integration 1386 passed, 4 failed under full-run load (`TahlilAppTopUpEndpointTests` OpenAPI, two `TelegramFinancialStatement143EndToEndTests`, one `Feature125PostgreSqlIntegrationTests` case), all 11 tests of those groups pass when run alone; unit failures in the full run were the two baseline `Feature141DeveloperUatAuthorizationTests` plus 143 recognizer, channel monthly report and 089 renderer tests that pass when run alone. None touches this feature.
- [x] `dotnet ef migrations has-pending-model-changes --context FinancialIngestionDbContext` reports no pending model changes.
- [~] In `src/frontend`: `npm run lint`, `npm run test` and `npm run build` green, and `npm run typecheck` adds no type error beyond `specs/test-baseline.md`. — 2026-12-03: lint, build and the page's tests green; typecheck equal to the baseline. The full Vitest run has failures outside this feature: 5 s timeouts that change between runs under load, and four failing on their own as well (`admin-in-app-messages`, `markdown-message` quarterly table, `monthly-product-trend-chart` failed message, `fa-terminology` on `profile-editor.tsx` and `grounded-answer-layout-browser-fixture.tsx`, committed 2026-11-14/17). None imports a file of this feature.
- [~] Acceptance criteria in `user-story.md` checked (AC-10 by the owner after release). AC-01–AC-09 checked by tests; AC-10 open.
- [x] Reference docs updated (7.1, 7.2).
- [x] `CHANGELOG.md` `[Unreleased]` line (7.3).
- [x] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`; defects → `specs/bugs.md`.

## Release Notes For The Owner (after merge)

- Migration `Feature181MajorShareholders` runs with the API start-up migration path.
- Server `.env`: `TsetmcShareholders__Enabled=true`, `TsetmcShareholders__ScheduleEnabled=true`, then `docker compose up -d api worker`.
- First check: from the server, `curl -sI https://cdn.tsetmc.com/api/Shareholder/GetInstrumentShareHolderLast/46348559193224090` on both outbound IPs (AC-10).
