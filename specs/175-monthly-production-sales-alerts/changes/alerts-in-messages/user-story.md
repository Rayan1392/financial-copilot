# User Story: Monthly production and sales alerts in «پیام‌ها» (Feature 175, slice 2)

## Feature Folder   `175-monthly-production-sales-alerts/changes/alerts-in-messages`
## Layers / Area    backend, database, frontend, ops · FinancialData, Notifications, Authentication (in-app messages)
## Priority         P2
## Complexity       M
## Depends On       175-monthly-production-sales-alerts (slice 1, released dark in 1.45.0), 165-admin-in-app-messages
## References       `design-proposal.md` in this folder (approved at Gate A, 2026-12-01); 175 `design-proposal.md` and `user-story.md`; 165 `design-proposal.md`; `docs/monthly-activity-alerts.md`; `docs/domain-glossary.md` (alert mode, spending cap, alert delivery); `AuthDbContext` (`InAppConversationRow`, `InAppMessageRow`), `FinancialIngestionDbContext` (`MonthlyActivityAlertDeliveryRow`, `NotificationSymbolPreferenceRow`); OQ-261, OQ-278 to OQ-282

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a user who turned on the monthly production and sales alert,
I want each alert to arrive in «پیام‌ها» in the app,
so that I see it without Telegram and find earlier alerts in one place.

## Business Context

Slice 1 delivers alerts by Telegram only and needs a linked Telegram account. Many web and PWA users have none.
The inbox of Feature 165 already has the unread dot, the list and the read mark, on desktop and phone.

## Scope

- A system message per alert in one thread per user, «هشدار گزارش تولید و فروش ماهانه» (OQ-278).
- Every subscriber gets it; a Telegram link is no longer needed to turn the alert on (OQ-279).
- The charge is taken when the message is written to the inbox. The Telegram copy is free and its delivery is not
  checked (OQ-281 and the owner's note at Gate A).
- The two free notices (cap reached, no credits) in the same thread.
- The author label «هشدار خودکار» and no reply box for the thread.
- A switch `MonthlyActivityAlerts:InAppEnabled`, off by default.

## Out Of Scope

- A link from the message to the «روند تولید و فروش» answer (OQ-280 → `specs/backlog.md`).
- Removing old alert messages (OQ-282 → `specs/backlog.md`).
- A channel choice in the settings; Web Push (slice 3); any change to the rules, modes, tiers or cap of slice 1.
- Making the inbox a channel of the notification dispatcher.

## Functional Requirements

1. With `Enabled`, `DeliveryEnabled` and `InAppEnabled` on, the runner handles each subscriber of an evaluated
   report in this order: an existing delivery of this report and reason is continued, not judged again; otherwise
   spending cap, then mute, then affordability; then the delivery row, the inbox message, the charge, the Telegram
   intent.
2. A company the user muted (existing symbol preference) gets no inbox message, no Telegram intent and no charge.
3. The inbox message is written once per delivery: its idempotency key is the delivery id.
4. All alerts and notices of a user are in one conversation per tenant and user, created on first use, with
   replies off. Staff lists never show it.
5. The message counts as unread until the user opens the thread; the existing dot and count include it.
6. After the message is written the delivery is charged once (key `monthly-activity-alert:{deliveryId}`) and marked
   `Charged`. If the charge is refused for lack of credits the message stays and the delivery is `Unpaid`; it is
   not retried.
7. The Telegram intent is queued as in slice 1 for every delivery; the dispatcher decides whether it is sent. Its
   outcome changes neither the charge nor the delivery status.
8. A recipient who is not an enabled, unlocked member of the tenant, or is not a user, gets no message; the
   delivery is closed as `NotDelivered` and not charged.
9. The cap-reached and no-credits notices are written to the thread once, with the keys slice 1 uses.
10. A message longer than the body limit (2,000 characters) is refused, not cut; the delivery is `NotDelivered`.
11. With `InAppEnabled` off, behaviour is exactly that of slice 1. Deliveries queued by slice 1 and still pending
    keep the slice 1 settlement (charge after Telegram delivery).
12. `GET api/v1/monthly-activity-alerts/me` reports whether inbox delivery is on. With it on, the settings switch
    can be turned on without a Telegram link, and the text says where the alert arrives and when it is charged.
13. A user's reply to the thread is refused (`message-replies-disabled`); the screen offers none.

## Data / Schema

- `AuthDbContext`, table `auth_in_app_conversations`: new column `SystemThreadKey` (text, at most 64, nullable);
  unique index on (`TenantId`, `RecipientUserId`, `SystemThreadKey`) where `SystemThreadKey` is not null. One
  additive migration in the Auth stream. Existing rows are untouched.
- `auth_in_app_messages`: no change. System messages use one fixed author id (a constant, not a user row) and
  the existing unique index (`TenantId`, `AuthorUserId`, `IdempotencyKey`).
- No new column on `MonthlyActivityAlertDeliveries`: the in-app message's own idempotency key is the delivery id,
  so nothing needs a stored message id to look back up (deviation from the design's draft; see `tasks.md`).

## API

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| GET | `api/v1/in-app-messages/me`, `…/me/{id}` | unchanged | conversation gains `system` (bool) | true for the alert thread |
| GET, PUT | `api/v1/monthly-activity-alerts/me` | unchanged | gains `inAppDelivery` (bool) | true when `InAppEnabled` is on |

No new endpoint.

## UI

- `/messages` and `/m/account/messages`: the thread appears in the list like any conversation. In the detail the
  author label is «هشدار خودکار»; there is no reply box.
- Settings block (`monthly-activity-alert-settings.tsx`), with inbox delivery on: the switch is enabled without a
  Telegram link; the intro reads «… یک پیام در بخش پیام‌های برنامه برایتان می‌آید؛ اگر تلگرام را وصل کرده باشید همان
  پیام در تلگرام هم فرستاده می‌شود.»; the price line ends «… و هنگام ثبت پیام در پیام‌های برنامه کسر می‌شود.»; the
  Telegram hint becomes optional wording. With inbox delivery off the block is as released.

## Non-Functional Requirements

- No transaction spans the two contexts; every step is repeatable by its key and a pass that stops half-way is
  completed by the next pass.
- Appending to the thread locks the conversation row, as a reply does, so two runs cannot give two messages the
  same sequence.
- The system-message port accepts no caller-supplied author and is not reachable from any endpoint.
- Logs carry counts and ids only, no message text.
- New ports are owned by the Application layer; the Domain is not touched; the dispatcher still does not
  reference this feature.

## Acceptance Criteria

- [~] AC-01 A subscriber without a Telegram link gets one inbox message for a report that matches their mode and
  scope, and is charged the tier price once.
  The write and the single charge are tested with fakes; "without a Telegram link" is not separately exercised —
  the inbox path never reads the link at all, so it behaves the same with or without one.
- [~] AC-02 A subscriber with a Telegram link gets the inbox message and one Telegram intent; one charge in total;
  suppressing or failing the Telegram intent changes neither the charge nor the delivery status.
  The intent is queued and is tested to exist; that its outcome cannot affect the charge is true by construction
  (the charge already happened before it is queued), not exercised by driving the dispatcher to a real outcome.
- [x] AC-03 Repeating the run, or two runs at once, leaves one delivery, one inbox message and one charge.
  Tested with fakes where every pass re-offers the evaluation (the worst case for the per-delivery lookup); a real
  two-connection PostgreSQL run is pending (blocked on the Auth migration, task 1.2).
- [~] AC-04 A pass that fails after the delivery row, or after the inbox message, is completed by the next pass
  without a second message or charge, and the cap is not counted against the delivery itself.
  Failing after the inbox message and charge (resuming to queue only the free Telegram copy) is tested. Failing
  right after the delivery row, before the inbox write, is covered by the same code path as a fresh attempt
  (idempotent by delivery id) but has no test of its own.
- [x] AC-05 A muted company: no message, no intent, no charge, no delivery row.
- [ ] AC-06 All alerts and notices of a user are in one conversation with replies off; a second user has their own.
  Not tested: needs the Auth migration of task 1.2.
- [ ] AC-07 The staff list and staff detail do not show the thread; a user's reply to it is refused.
  Not tested, same reason. By inspection: the list/detail query already excludes a `SystemThreadKey` conversation
  from the staff audience, and `RepliesEnabled = false` already makes `ReplyAsync` refuse any reply.
- [ ] AC-08 The unread count rises by one per alert and falls when the thread is opened.
  Not tested, same reason; by inspection, the existing unread query counts any unread staff message, system or not.
- [ ] AC-09 Charge refused for lack of credits after the message was written: delivery `Unpaid`, no retry.
  Not tested at this slice's own test files; `ChargeAndSettleAsync` is shared with slice 1, whose own tests cover
  this outcome for the Telegram path.
- [ ] AC-10 A disabled, locked or non-user recipient: no message, delivery `NotDelivered`, no charge.
  Not tested. By inspection: `InboxAlertPublisher` returns `NotDeliverable` for a non-`User` actor without a
  store call; a disabled or locked recipient is refused inside `EfCoreSystemMessageStore`.
- [ ] AC-11 Cap reached and no credits: one free notice each in the thread, as often as slice 1 allows.
  Not tested with `InAppEnabled` on; slice 1's own tests cover the cap and no-credit paths for the Telegram-only
  case, which this code shares up to the point the notice is composed.
- [ ] AC-12 The longest message the composer can produce (five products, correction mark, link) is under 2,000
  characters.
  Not tested; `MonthlyActivityAlertMessageComposer.MaxProductTitleLength` was added to keep this true but no test
  measures the worst case.
- [x] AC-13 `InAppEnabled` off: no inbox row is written and the slice 1 tests pass unchanged. A pending slice 1
  delivery is still settled on Telegram delivery after the switch is turned on.
  The first half is tested directly (and the mute reader is asserted never called); the existing slice 1 test
  suite (`MonthlyActivityAlerts175PostgreSqlTests`, 9 pass) is unaffected by this change's edits.
- [~] AC-14 The API reports `system` and `inAppDelivery`; the screens show «هشدار خودکار», no reply box, and a
  settings switch that works without Telegram when inbox delivery is on.
  The frontend half is tested (Vitest, both files). The API fields exist in code but are not tested over HTTP
  (blocked on the Auth migration the test host needs to apply).
- [ ] AC-15 Architecture tests: Feature 175 Application depends on ports only; in-app messages do not reference
  Feature 175; the dispatcher references neither. Not re-run; by inspection, the new files keep the same
  dependency direction as the ones `MonthlyActivityAlerts175ArchitectureTests` already checks.
- [ ] AC-16 Owner check on the local stack: turn the alert on without Telegram, receive an alert in «پیام‌ها»,
  see the credit taken. Needs the owner, after the migration of task 1.2 exists and is applied locally.

## Assumptions

- A subscription's actor id is the user id of the Auth context for actor type `User` (as slice 1 assumes for the
  Telegram link).
- One fixed system author id is acceptable in `auth_in_app_messages.AuthorUserId`; the column has no foreign key.
- The Telegram copy keeps using quiet hours, daily cap and digest of the Notifications module.
