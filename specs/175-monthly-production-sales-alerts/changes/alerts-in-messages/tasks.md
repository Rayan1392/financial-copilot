# Tasks: Monthly production and sales alerts in «پیام‌ها» (Feature 175, slice 2)

Status: Gate A: Approved by the owner on 2026-12-01. Gate B: Approved by the owner on 2026-12-01 («Gate B تأیید، با پیشنهادت موافقم، ادامه بده»; the parts without a migration first, the migrations after checking Features 176 and 177 with the owner)

## Feature Folder

`175-monthly-production-sales-alerts/changes/alerts-in-messages`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Slice 1 of Feature 175 and Feature 165 are in the released code (1.45.0).
- [x] Read `user-story.md`, `design-proposal.md` and the references they list.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-278 to OQ-282 are answered).

## Implementation Tasks

### 1. System messages in the inbox (Authentication context)

- [x] 1.1 Application: `ISystemMessagePublisher` in `Application/InAppMessages` — command with tenant, recipient
  user, thread key, subject, body, idempotency key; result `Written` (covers a fresh write and an idempotent
  replay — the plan's separate `AlreadyWritten` was dropped, nothing told the two apart), `RecipientIneligible`,
  `TooLong`. Body limit is `InAppMessageUseCases.BodyLimit`.
- [~] 1.2 Persistence: `InAppConversationRow.SystemThreadKey` and its unique filtered index are written
  (`InAppMessageRows.cs`). The Auth migration `Feature175SystemMessageThreads` is **not generated yet**: the Auth
  snapshot already carries Feature 176's uncommitted model changes, and generating now would fold both into one
  migration. Waiting on the owner to say whether 176 lands first or this is generated and reviewed alongside it.
- [x] 1.3 Infrastructure (`EfCoreSystemMessageStore`): recipient eligibility; find-or-create the thread
  (unique-violation → read again); lock the conversation row (`FOR UPDATE`) and append with the next sequence;
  replay by (`TenantId`, system author id, idempotency key); no staff audit row. The committed-messages counter
  was not extended with an `operation: system` tag — a cheap follow-up, not done.
- [x] 1.4 `ConversationSummary.System` (true when `SystemThreadKey` is set) through the store and the controller
  (list and detail both map it; no controller change was needed beyond the existing passthrough).
- [x] 1.5 Registration in `ServiceCollectionExtensions`.

### 2. Runner (FinancialData Application)

- [x] 2.1 Ports in `MonthlyActivityAlertContracts`: `IAlertInboxPublisher` (`Written`/`NotDeliverable`) and
  `IAlertMuteReader`.
- [x] 2.2 `MonthlyActivityAlertOptions.InAppEnabled` (default false); `IsValid` requires `DeliveryEnabled` when it
  is on.
- [x] 2.3 `PrepareMessageAsync`: looks the delivery up first (`IMonthlyActivityAlertDeliveryStore.FindAsync`, new)
  and continues it if found; otherwise mute (only on this path), cap, affordability (`DecideDeliveryAsync`). With
  `InAppEnabled`: inbox message → charge → settle; then the free Telegram intent. Without it: the slice 1 path,
  unchanged. A delivery already charged or unpaid but never telegrammed queues the free copy and stops there.
- [x] 2.4 Notices: with `InAppEnabled` also written to the thread, keyed by a SHA-256-derived id of the existing
  deduplication string (deterministic, so a repeated notice writes once).
- [x] 2.5 Delivery store: `FindAsync` added. `AttachInAppMessageAsync` was **not added** — there is no
  `InAppMessageId` to attach (see task 3.3). `GetUnsettledAsync` already excluded a non-`Pending` delivery by
  construction once 2.3 stopped putting inbox-settled deliveries through it; it was not changed.
- [x] 2.6 Run result and worker log line gain `InboxWritten` and `InboxNotDeliverable`.

### 3. Adapters (Infrastructure)

- [x] 3.1 `InboxAlertPublisher`: maps the alert to `ISystemMessagePublisher` (thread key
  `monthly-activity-alerts`, subject «هشدار گزارش تولید و فروش ماهانه», actor type `User` only).
- [x] 3.2 `EfCoreAlertMuteReader` on `NotificationPreferences` and `NotificationSymbolPreferences`.
- [~] 3.3 **Not implemented — deviation.** The plan called for `MonthlyActivityAlertDeliveryRow.InAppMessageId`
  and an Ingestion migration. It turned out unnecessary: the in-app message's own idempotency key is the
  delivery id, so nothing ever needs to read a stored message id back. No Ingestion migration is needed for
  slice 2 at all; only the Auth migration of task 1.2 is pending.
- [x] 3.4 Registrations; `MonthlyActivityAlerts:InAppEnabled` added to `API/appsettings.json` and
  `Worker/appsettings.json` (false), `docker-compose.yml` and `.env.example`
  (`MONTHLY_ACTIVITY_ALERTS_IN_APP_ENABLED`).

### 4. API and frontend

- [x] 4.1 `MonthlyActivityAlertSettingsResponse.InAppDelivery`; settings use case passes
  `DeliveryEnabled && InAppEnabled` through.
- [x] 4.2 `in-app-messages.ts` type and `in-app-messages.tsx`: label «هشدار خودکار» for a system thread (the reply
  box is already hidden by `repliesEnabled`, confirmed — no change needed there).
- [x] 4.3 `monthly-activity-alerts.ts` type and `monthly-activity-alert-settings.tsx`: switch without Telegram,
  intro, price line and Telegram hint as in the user story, only when `inAppDelivery` is true.

### 5. Documents

- [x] 5.1 `docs/monthly-activity-alerts.md`: the third switch, the new order of steps, when the charge is taken,
  monitoring query, turn-on order, known limits (one thread, no link).
- [x] 5.2 `docs/domain-glossary.md` (Alert Delivery, System Thread), `specs/README.md` index line,
  `specs/backlog.md` (link to the answer, removal of old alert messages).
  **Not done:** the `CHANGELOG.md` line, at the release-manager session's request (2026-12-01, "do not push or
  edit CHANGELOG.md from here on"). Left for that session or the owner to add when this slice is released.
- [x] 5.3 175 `user-story.md`: notes at FR7 (who receives), AC-11 and AC-19 pointing to this change.

## Tests

- [x] Unit (runner with fakes, `MonthlyActivityAlerts175RunnerTests`, 6 pass): the inbox write charges once and
  queues a free Telegram copy; repeated fan-out charges and queues only once; a muted company gets neither
  channel; `InAppEnabled` off reproduces slice 1 and never asks about mute; an undeliverable inbox closes the
  delivery and charges nothing; a delivery charged but never telegrammed is completed without a recharge.
  Not written at this level: message-too-long (`MaxProductTitleLength` keeps the composer under the body limit,
  asserted only by inspection, not a test), the cap and no-credit notice paths with `InAppEnabled` on.
- [ ] PostgreSQL, system messages (one thread per user/tenant, idempotent write, two writers at once, ineligible
  recipient, staff exclusion, refused reply, unread count) — **not written**: blocked on the Auth migration of
  task 1.2.
- [ ] PostgreSQL, runner with the real inbox publisher on the two contexts — **not written**, same reason.
- [ ] HTTP (`system`, `inAppDelivery`) — **not written**, same reason (the test host migrates the database).
- [ ] Architecture — **not written**; existing `MonthlyActivityAlerts175ArchitectureTests` already covers the
  three rules this slice must keep, but was not re-run against the new files.
- [x] Frontend (Vitest): one case added to `in-app-messages.test.tsx` (label, no reply box) and one to
  `monthly-activity-alert-settings.test.tsx` (switch and copy with `inAppDelivery`); both files pass (12/12).

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: not run as a whole (API's
  running local debug session locks its output DLL); Domain, Application, Infrastructure, Worker and UnitTests
  built and passed individually; API, ArchitectureTests and IntegrationTests are blocked by the file lock, not by
  a known compile error.
- [ ] `dotnet ef migrations has-pending-model-changes` — pending; no migration exists yet for `AuthDbContext`
  (task 1.2). `FinancialIngestionDbContext` needs none (task 3.3 deviation).
- [x] In `src/frontend`: the two touched test files pass and are lint-clean; the full `npm run lint`, `npm run
  test` and `npm run build` were not re-run for the whole project.
- [ ] Acceptance criteria in `user-story.md` all checked (AC-16 by the owner): pending the PostgreSQL/HTTP tests
  above.
- [x] Reference docs updated (group 5), except the `CHANGELOG.md` line (see 5.2).
- [x] New questions → `specs/open-questions.md` (OQ-278 to OQ-282, answered); deferred work →
  `specs/backlog.md`; no new defect found.
