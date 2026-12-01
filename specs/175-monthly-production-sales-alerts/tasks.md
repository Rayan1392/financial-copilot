# Tasks: Monthly Production and Sales Alerts — slice 1 (detection and Telegram)

Status: Gate B: Approved by the owner on 2026-12-01 («Gate B مورد تایید است، هر دو مورد»); Gate A approved the same day

## Feature Folder

`175-monthly-production-sales-alerts`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The backtest (`docs/sql-queries/monthly-production-sales-alert-backtest.sql`) was run on production and the
  owner accepted its rates, or the owner accepts starting on the local rates (design section 14.1). Owner, 2026-12-01
  («هر دو مورد»): start on the local rates, and the owner also runs the script on production. The production result
  is still awaited; thresholds are configuration, so it can change them without a code change.
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-253 to OQ-260 are answered).

## Implementation Tasks

### 1. Tracer bullet (switches off)

- [x] 1.1 One path end to end with one rule (company sales amount, fixed median 1): a new report → evaluation row →
  one signal → one subscriber → reservation → Telegram intent → delivered → commit. Real tables, real worker,
  PostgreSQL test with the fake Telegram gateway.
- [x] 1.2 Verify the two billing assumptions of `user-story.md` while building 1.1: lifetime of a reservation against
  the longest deferral, and a new operation code for a worker-started charge. Record the result here; if either
  fails, stop and report before group 2.
  Result, 2026-12-01 (read from the code before building 1.1; reported to the owner; OQ-261 and OQ-262 answered the same day: (A), the proposals below):
  - **Reservation lifetime: the assumption fails.** A reservation lives 5 minutes
    (`UsageReservationAuthorizationService.DefaultReservationDuration`), with no per-call duration, and
    `ExpireAbandonedAsync` releases it. A message can wait hours in quiet hours. "Reserve before queueing, commit on
    delivery" (requirement 9, AC-11) cannot be built on it. Proposed instead: check the spendable balance and the
    cap when the message is prepared; reserve and commit in one step when the delivery outcome arrives. Nothing is
    charged without a delivery and nothing is charged twice; the gap is that credits spent elsewhere between
    preparing and delivering can let one message through unpaid.
  - **Operation code: holds, with one decision.** The price of an operation is one fixed number per code in
    `DefaultPricingPolicy`, so three codes are needed (1, 2 and 5 credits). `ReserveAsync` does not check plan
    capabilities itself; the existing callers call `ValidateCanExecuteAsync` first, which needs seeded rows per plan
    (a Billing migration). Proposed: no capability check and no new rows — every plan that has
    `Notifications.Telegram` (all four today) may use the alert and pays per message.
  - Group 2 does not depend on either point and was built first.
- [x] 1.3 Checkpoint: show the owner the path and the findings of 1.2.

### 2. Domain (`Domain/Financial/MonthlyActivityAlerts/`, pure)

- [x] 2.1 Value objects: `ProductLineKey` (normalised title + unit), `ChangeRatio`, `SignalKind`, `SignalLevel`,
  `SignalDirection`, `JalaliMonth`.
- [x] 2.2 `NonProductLineClassifier` with the D3 list; tests on real titles from the local data, both ways.
- [x] 2.3 `MonthlyActivitySignalPolicy`: inputs are the month's product figures, up to 12 earlier months, the same
  month of last year, the market median and the thresholds; output is the evaluation figures and the signals.
  Covers the six-month minimum, missing months as zero, major products, confirmations, rename guard.
- [x] 2.4 `MarketMedianPolicy`: same month from 30 evaluations, otherwise the previous month, otherwise none.
- [x] 2.5 `MonthlyActivityAlertSubscription` root: enable, scope, mode, cap, notice state; `AlertPriceTierPolicy`
  (1, 2, 5); `SpendingCapPolicy`; `CorrectionPolicy` (level rises or direction flips).
  Built 2026-12-01 (not committed), 67 unit tests pass. Deviations: the Jalali month type is `ReportMonth`; the cap
  decision is a method of the subscription (`DecideSpending`), not a separate policy; `ProductLineKey` takes
  already normalised text, so the one existing normaliser (`MonthlyProductComparisonNormalizer`, Application) stays
  the only owner of that rule.

### 3. Application (`Application/FinancialData/MonthlyActivityAlerts/`)

- [x] 3.1 Ports: `IMonthlyActivityReportReader` (new reports, product figures of a company for 13 months plus last
  year), `IMonthlyActivityEvaluationStore`, `IMonthlyActivityAlertSubscriptionRepository`,
  `IMonthlyActivityAlertDeliveryStore`, `IAlertCreditGateway` (reserve, commit, release), `IAlertAudienceReader`
  (subscribers for a company, paged, with followed count and mute state).
- [x] 3.2 `EvaluateNewMonthlyReports`: bounded run, one report at a time, idempotent, counts.
- [x] 3.3 `DeliverMonthlyActivityAlerts`: for each evaluation with signals not yet fanned out — audience, mode,
  cap, tier, reserve, queue the intent, record the delivery; free notices for cap and no credits.
- [x] 3.4 `SettleMonthlyActivityAlertCharge`: called with a terminal notification outcome; commits or releases.
- [x] 3.5 `GetMyMonthlyActivityAlertSettings` (with the estimate over three months) and
  `UpdateMyMonthlyActivityAlertSettings` (version check).
- [x] 3.6 `BackfillMonthlyActivityEvaluations(fromMonth, toMonth, dryRun)`: evaluations and signals for past months,
  never a delivery. Needed so the first live month has a previous-month median and an estimate.
- [x] 3.7 `MonthlyActivityAlertOptions` (switches, thresholds, bounds, default caps, lookback), validated at startup.

### 4. Infrastructure (`Infrastructure/Financial/MonthlyActivityAlerts/`)

- [x] 4.1 Row classes, configurations and migration `Feature175MonthlyActivityAlerts` on `FinancialIngestionDbContext`.
- [x] 4.2 Report reader: `NewlyAvailableMonthlyReports` narrowed to the provider and report type; one query per
  company for the history; no line-item load for unrelated companies.
- [x] 4.3 Stores and repository (unique keys, version concurrency, paged audience query using the existing
  `FollowedSymbols` index on `ExternalCompanyId`).
- [x] 4.4 Credit gateway over `IBillableAccountResolver`, `ICreditReservationService` and `IUsageFinalizationService`,
  following `CodalAlertSummaryUseCase`; reservation key from the delivery's unique key; register the operation code.
- [x] 4.5 Notification side: event types `MonthlyActivityAlert`, `MonthlyActivityAlertCapReached`,
  `MonthlyActivityAlertNoCredits`; a small text-renderer seam in `NotificationDispatcher` (a renderer chosen by
  event type, the generic renderer stays the default) and the Persian renderer for the three types.
- [x] 4.6 Outcome hook: the alert-history handoff processing calls `SettleMonthlyActivityAlertCharge` for these
  event types; idempotent on the delivery row.

### 5. Worker, API and configuration

- [x] 5.1 `MonthlyActivityAlertWorker`: interval, lookback, evaluation then delivery, each behind its switch and in
  its own try/catch; retries with backoff; one instance at a time.
- [x] 5.2 `MonthlyActivityAlertsController` (`GET`/`PUT api/v1/monthly-activity-alerts/me`), contracts, permission.
- [~] 5.3 Admin action for 3.6 with dry run, on the existing admin data operations surface.
- [x] 5.4 `MONTHLY_ACTIVITY_ALERTS_ENABLED`, `MONTHLY_ACTIVITY_ALERTS_DELIVERY_ENABLED` (default false) in
  `appsettings.json`, `docker-compose.yml` and `.env.example`.

### 6. Frontend

- [x] 6.1 Client functions in `src/frontend/src/integrations/financial-copilot/monthly-activity-alerts.ts`.
- [x] 6.2 `monthly-activity-alert-settings.tsx` on `/_app/telegram-link`, labels of `user-story.md`, hidden when the
  API returns 404, disabled without a Telegram link.

### 7. Documentation

- [x] 7.1 `docs/domain-glossary.md` (signal, evaluation, market median, the two modes), data model doc, operations
  doc (switches, backfill, what to watch in the first month).
- [x] 7.2 `specs/README.md` entry; `CHANGELOG.md` Persian line under `[Unreleased]`; `specs/backlog.md` (own
  volatility rule; Persian templates for other notification types).

### Deviations from the plan (2026-12-01, built in one pass after OQ-261 and OQ-262)

- **1.1 / 1.3.** The tracer path was not built as a separate first step: 1.2 was answered from the code before any
  building, so the full path was built directly and is proven by `MonthlyActivityAlerts175PostgreSqlTests`. The
  checkpoint with the owner was the report of 1.2.
- **3.2–3.4.** The three use cases are one class, `MonthlyActivityAlertRunner`, with three steps (evaluate, fan out,
  settle); the worker makes one call.
- **3.6 / 5.3.** The backfill is automatic: before evaluating a new report the runner evaluates the
  `BackfillMonths` (3) months before it, marked `Backfill`, never delivered. No admin action and no dry run were
  built (→ `specs/backlog.md`).
- **4.4.** Affordability is asked with a reservation that is released at once, because the rule for unlimited
  plans, cooldown and expired credits lives only in `ReserveAsync`. Three operation codes in `DefaultPricingPolicy`
  take their prices from the Domain tier policy. No plan capability rows, no Billing migration (OQ-262).
- **4.6.** The alert-history handoff processor was not changed. Settlement reads the status of the queued
  `NotificationIntents` row of each pending delivery. The only edit to shared delivery code is the renderer lookup
  in `NotificationDispatcher`.
- **5.2.** No new permission: the endpoints use the existing `WatchlistReadSelf` / `WatchlistWriteSelf` policies,
  like the Codal alert endpoints.
- **Data model.** One table more than a column: `MonthlyActivityEvaluations` also stores `Origin` and
  `FanOutCompletedAtUtc`; deliveries use the status values Pending, Charged, NotDelivered, Unpaid.
- **Corrections.** A correction is compared with the signals of the previous revision, not with what each user
  was sent (→ `specs/backlog.md`).
- **Mute.** A muted company is suppressed by the dispatcher (existing symbol preference), so the message is
  prepared and then not delivered and not charged; it counts against the cap until it is settled.

## Tests

- [x] Unit (73 pass, `MonthlyActivityAlerts175Tests`): classifier titles; signal policy against hand-computed cases and edge cases (zero base, missing months,
  five and six earlier months, rename, falls); median policy; tier boundaries 9, 10, 20, 21; cap; correction policy;
  message text.
- [x] Integration (PostgreSQL, 9 pass, `MonthlyActivityAlerts175PostgreSqlTests`): idempotent evaluation and
  backfill; fan-out with scope and mode; delivered → charged; suppressed → not charged; unpaid; cap and no-credit
  notices; correction; switches; settings with version conflict and validation.
  Added 2026-12-01: `MonthlyActivityAlerts175BacktestParityTests` (AC-01: the stored signals of a month equal the
  backtest script's on a 36-company fixture with every kind, level and direction) and
  `MonthlyActivityAlerts175BillingPostgreSqlTests` (6 pass: the affordability check holds nothing, a delivery is
  charged once per key at 1, 2 and 5 credits, a charge without credits changes nothing).
  Added 2026-12-01 (second round): two runs at once on two connections (every evaluation, delivery, intent, cap
  notice and charge exists once); a muted company through the real `NotificationDispatcher` (suppressed, not
  charged); `MonthlyActivityAlerts175EndpointTests` (6 pass, HTTP: 401 without credentials, 404 while off, 400 for
  an unknown scope, mode or cap, 409 for a stale version, read–save–read, `no-store`).
  Not written: a second user at HTTP level (the route is `/me` only).
- [x] Architecture (4 tests; the whole project, 41, passes): `MonthlyActivityAlerts175ArchitectureTests` — the Domain folder has no infrastructure, clock or
  IO dependency; Application depends on ports only; the dispatcher does not reference this feature's types.
- [x] Frontend (Vitest, 6 pass): the settings block — load, save, estimate, tier line, hidden on 404, disabled without link.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] `dotnet ef migrations has-pending-model-changes --context FinancialIngestionDbContext` reports no pending changes.
- [ ] In `src/frontend`: `npm run lint`, `npm run test` and `npm run build` green; `npm run typecheck` adds no type
  error beyond `specs/test-baseline.md`.
- [ ] Acceptance criteria in `user-story.md` all checked (AC-20 by the owner).
- [ ] Reference docs updated (group 7).
- [ ] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`; defects found → `specs/bugs.md`.

## Expected files

- New: `Domain/Financial/MonthlyActivityAlerts/*`, `Application/FinancialData/MonthlyActivityAlerts/*`,
  `Infrastructure/Financial/MonthlyActivityAlerts/*`, one migration, `Worker/MonthlyActivityAlertWorker.cs`,
  `API/Controllers/MonthlyActivityAlertsController.cs` and its contracts, the two frontend files and their test,
  four test files.
- Changed: `Infrastructure/ServiceCollectionExtensions.cs`, `Infrastructure/Notifications/NotificationDispatcher.cs`
  (renderer seam only), the alert-history handoff processor (settlement call), `Worker/Program.cs`,
  `API/Security/*` (permission), `appsettings.json`, `docker-compose.yml`, `.env.example`, the admin data
  operations controller, `_app.telegram-link.tsx`, docs.

## Risks and order

- Group 1 comes first because the billing assumptions decide the shape of groups 3 and 4.
- The dispatcher change is the only edit to shared delivery code; it is kept to a renderer lookup with the old
  renderer as default, and covered by the existing dispatcher tests.
- The working tree holds another session's uncommitted Feature 174 work in `ServiceCollectionExtensions.cs`,
  `AuthorizationPolicies.cs`, `appsettings.json`, `docker-compose.yml`, `.env.example` and the specs index. Edits
  there are additive and staged by hunk.
- Release order on production: migration → evaluation on, delivery off → backfill of the previous months → owner
  reads one month (AC-20) → delivery on.
