# Monthly production and sales alerts in «پیام‌ها» (Feature 175, slice 2)

Status: Gate A: Approved by the owner on 2026-12-01 («Gate A تأیید، با پیشنهادهای OQها موافقم»; OQ-278 to OQ-282 = agent's proposals). The owner added on D4: writing to «پیام‌ها» charges the credit, delivery success is no longer checked, and the Telegram message is free.

## Feature Folder   `175-monthly-production-sales-alerts/changes/alerts-in-messages`
## Layers / Area    backend, database, frontend · FinancialData, Notifications, Authentication (in-app messages)
## Priority         P2
## Complexity       M
## Depends On       175-monthly-production-sales-alerts (slice 1, released dark in 1.45.0), 165-admin-in-app-messages
## References       175 `design-proposal.md` (section 4, D6, D7, D8, sections 9 and 10), 175 `user-story.md`, 165 `design-proposal.md`, `docs/monthly-activity-alerts.md`, `docs/domain-glossary.md`, OQ-257, OQ-261

## Request

The owner, 2026-12-01: start slice 2, and the alerts must appear in the «پیام‌ها» section of the app.

## What this changes in the approved design

The approved design (Gate A, 2026-12-01) described slice 2 as an alert list with a bell, built on the Feature 099
alert API (`GET api/v1/alerts/me`), with every item opening the «روند تولید و فروش» answer. The owner's request
replaces that: no new list and no bell; the alert is a message in the existing inbox of Feature 165. This is a
material change of sections 4, 9, 10 and D8, so it needs its own design approval.

## Discovery

- **The inbox today.** `auth_in_app_conversations` and `auth_in_app_messages` in the Auth migration stream
  (`AuthDbContext`). A conversation has a subject, a recipient, `RepliesEnabled` and messages; a message has an
  author user, `FromStaff`, a body of at most 2,000 characters and a read time. Bodies are shown as plain text.
- **Who can write.** Only a signed-in web user: staff start a conversation (permission, audit row), a user starts a
  support request. There is no system author.
- **Unread.** The dot on the account menu and the count come from unread `FromStaff` messages, capped at 100
  (shown as «۹۹+»). Opening a conversation marks the shown messages read.
- **Staff queue.** Staff see only conversations with `RepliesEnabled = true`. A conversation with replies off never
  reaches the admin list.
- **Slice 1 today.** The runner queues one Telegram intent per subscriber and report and charges after the intent
  is delivered (OQ-261). A subscription can be turned on only with a linked Telegram account. Mute, quiet hours,
  daily cap and digest are applied by the dispatcher, for Telegram.
- **No link target.** The app has no address that opens the chat with a question already asked, and a message
  body cannot carry a link.
- **Two contexts.** Alert rows live in `FinancialIngestionDbContext`, inbox rows in `AuthDbContext`. There is no
  shared transaction; every step must be repeatable by key, as in slice 1.

## Proposed design

### D1. The alert is a system message in the inbox

Each alert is one message in the user's inbox, written by the system. `FromStaff = true`, so the existing unread
dot, count, filter and read mark work unchanged. `RepliesEnabled = false`, so the user cannot reply and staff never
see these conversations. The author label for these messages is «هشدار خودکار», not «تیم ساپیو».

### D2. One thread per user (OQ-278)

All alerts of a user go into one conversation, «هشدار گزارش تولید و فروش ماهانه», newest last. A user on «همه‌ی
شرکت‌ها» with «همه‌ی تغییرات مهم» gets about 218 messages a month; one conversation each would bury support
conversations. The alternatives are one thread per company and one conversation per alert.

### D3. Who gets it (OQ-279)

Every subscriber gets the in-app message. Telegram becomes an addition for users who have linked it, no longer a
condition: the settings switch can be turned on without a Telegram link. No channel choice is added to the
settings in this slice.

### D4. Writing and charging (OQ-281)

The runner writes the in-app message during fan-out, in this order, each step repeatable by key:

1. spending cap, then mute of the company (new: read by the runner, because the dispatcher is not on this path),
   then the affordability check;
2. the delivery row (existing unique key);
3. the in-app message (idempotency key = the delivery id);
4. the charge (existing key `monthly-activity-alert:{deliveryId}`), then the delivery is marked `Charged`;
5. the Telegram intent, if the user has a link, as an addition that is not charged again.

So the charge moves from "after Telegram delivered" to "when the message is in the inbox". One charge per report
and user stays. Consequence: a Telegram copy held back by quiet hours, the daily cap or a digest no longer decides
the charge. If the credits are gone between step 1 and step 4, the message stays and the delivery is `Unpaid`, as
today. Deliveries queued by slice 1 before this change keep the old settlement.

This drops D8 of the approved design for this channel: the inbox is not a `NotificationChannel` behind the
dispatcher. Reason: quiet hours, digest and daily cap protect against interruption; an inbox does not interrupt.
Making the dispatcher multi-channel is a larger change with no gain here.

### D5. Free notices

The two free notices (cap reached, no credits) are also written to the thread, once, with the same keys as today.

### D6. No link to the answer in this slice (OQ-280)

The message names the symbol and the month, as the Telegram text does. Opening the «روند تولید و فروش» answer from
a message needs two things that do not exist: an address that asks a question in the chat, and links in message
bodies. Both go to the backlog.

### D7. Message text

The Telegram composer's text is reused. It lists at most five products; a test holds the longest possible message
under the 2,000-character limit of a body, and the writer refuses a longer one instead of cutting it.

### D8. Switch

A new switch `MonthlyActivityAlerts:InAppEnabled`, off by default. Off: slice 1 behaves exactly as released.
`DeliveryEnabled` stays the switch for any delivery.

## Data model (additive, Auth migration stream)

- `auth_in_app_conversations.SystemThreadKey` (nullable, at most 64 characters), unique per tenant and recipient
  where not null. `null` for every existing conversation.
- No change to `auth_in_app_messages`. System messages use one fixed author id and the delivery id as the
  idempotency key (existing unique index).
- No new column on `MonthlyActivityAlertDeliveries`: implemented without it (see the change's `tasks.md`); the
  in-app message's own idempotency key is the delivery id.

## Boundaries

- In-app messages (Application) gains a port for system messages: recipient, thread key, subject, body,
  idempotency key. It checks that the recipient is an enabled member; it writes no staff audit row.
- Feature 175 (Application) owns a port "put this alert in the user's inbox" and a port "is this company muted
  for this user"; Infrastructure implements both. The Domain is not touched.
- API: the conversation summary and detail gain `system: true|false`. No new endpoint.
- Frontend: the author label and the missing reply box for system threads; the settings block's text and the
  Telegram condition.

## Risks

- **Inbox volume.** Up to about 218 messages a month for the widest setting; the unread count stops at «۹۹+».
  Old alert messages are never removed (OQ-282).
- **Charge without Telegram delivery.** Intended by D4, but it changes OQ-261 and must be said in the settings text.
- **Two contexts, no transaction.** A crash between steps leaves a delivery without a message or a message without
  a charge; the next pass completes it by key. Tested with a failing step.
- **Disabled or locked users.** The inbox refuses them; the delivery is closed as not delivered, not charged.

## Verification

- Domain and Application tests with fakes: order of steps, repeat after a failure at each step, mute, cap, no
  credits, Telegram present and absent.
- PostgreSQL: one message per delivery under two runs at once; staff list does not show the thread; unread count.
- HTTP: `system` flag; a reply to a system thread is refused.
- Frontend: label, no reply box, settings without Telegram.

## Open questions

OQ-278 to OQ-282 in `specs/open-questions.md`, all answered at Gate A with the agent's proposal.
