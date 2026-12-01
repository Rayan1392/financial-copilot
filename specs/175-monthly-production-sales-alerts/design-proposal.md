# Design Proposal: Monthly Production and Sales Alerts (Feature 175)

Status: Gate A: Approved by the owner on 2026-12-01 («Gate A تأیید، با پیشنهادهای OQها موافقم»; OQ-253 to OQ-260 = agent's proposals)

## Feature Folder   `175-monthly-production-sales-alerts`
## Layers / Area    backend, database, frontend, telegram-gateway, ops · FinancialData, Notifications, Billing
## Priority         P2
## Complexity       XL (three slices; each slice has its own Gate B)
## Depends On       None (builds on released Features 057/059 monthly activity, 087 Telegram link, 090/091/099 alerts, 153 PWA)
## References       `specs/059-monthly-activity-output-type-segmentation/user-story.md`, `specs/129-monthly-product-production-sales-intelligence/`, `specs/136-monthly-sales-rate-trend/KglPelletIdentityInvestigation.md`, `specs/153-mobile-pwa-workspace/spec.md`, `docs/sql-queries/monthly-production-sales-alert-backtest.sql`, `docs/domain-glossary.md`

## Request

Owner, 2026-12-01: users who turn the alert on are told, in the app, in Telegram and as a phone notification, when
a company's newly received monthly production and sales report shows a sharp rise or fall in sales amount, a sharp
rise or fall in quantity, or a product that was not in the company's mix before. The agent decides what "sharp"
means. Later the same day the owner fixed the subscription scope, the credit price, and the phone channel (section 5).

## 1. Findings (read-only discovery)

- **Reports.** `MonthlyReports` holds one row per company, month and `OutputType` (0 single month, 1 year to date,
  2 adjustments, 3 and 4 year to previous month). NoavaranCurrentApi keeps every revision as its own row and marks
  one as `IsAccepted`. Local data: 464 companies, accepted single-month reports from Farvardin 1404 to Aban 1405
  (20 months). There is no domain event when a report is stored; new reports are found by polling.
- **A detector exists.** `MonthlySalesAnomalyDetector` (`Infrastructure/Financial/Insights/MarketInsightDetectors.cs`)
  runs every five minutes on newly available reports and raises an `InsightEvent` when company sales are 30% or more
  away from the 12-month average. It ignores backfilled months. It knows nothing about quantities or products.
- **Product identity.** `ProviderProductCode` is empty in all 1.3 million line items and `ProviderProductId` is set in
  95. In practice a product is its normalised title plus unit, as `MonthlyProductTrendContracts.ProductKey` already
  falls back to. Titles carry the category as a suffix («… فروش صادراتی», «… درآمد ارائه خدمات», «… برگشت از فروش»).
- **Notifications.** The Notifications module has intents, preferences (quiet hours, daily cap, cooldown, digest), a
  dispatcher and a worker. Its only channel is Telegram (`enum NotificationChannel { Telegram }`). Telegram accounts
  are linked to app accounts (Feature 087).
- **In the app.** `api/v1/alerts/me` (Feature 099) returns a user's alert history, but no screen calls it. The only
  inbox is the admin message inbox of Feature 165.
- **Phone.** There is no native app. The PWA has a manifest and a service worker that only caches; Feature 153 left
  push out of scope.
- **Follow and credits.** Followed symbols (`api/v1/followed-symbols`), plan capabilities (`IPlanCapabilityService`)
  and credit reservation (`ICreditReservationService`) exist.
- **Backtest.** `docs/sql-queries/monthly-production-sales-alert-backtest.sql` replays the rules on stored history.
  Fixed thresholds of ±30% and ±50% against the 12-month average marked 47% of reports as the top level, because
  nominal sales sit 45–65% above their own 12-month average in most months and about 25% below it in Farvardin.
  The rules of D2 are the result of that test; their rates are in section 3.

## 2. What it is

When a company's single-month report arrives, the system evaluates it once, independent of any user, and stores the
signals it finds. Each subscribed user whose scope covers that company then gets one message for that report, on
every channel they have, and is charged once.

Example message: «کگل، گزارش مهر ۱۴۰۵: مبلغ فروش ۲٫۱ برابر میانگین ۱۲ ماهه (پس از حذف رشد عمومی بازار)؛ تولید گندله
یک‌سوم میانگین ۱۲ ماهه.» with a link to the «روند تولید و فروش» answer.

## 3. Rules and their measured rates

A change is a ratio to the average of the previous 12 months. A rise to 2x and a fall to 1/2 count as equally large.

| Signal | Level | «همه‌ی تغییرات مهم» | «جهش‌ها و افت‌های بزرگ» |
|---|---|---|---|
| Company sales amount, relative to the market median of the month, previous month agrees (1.2x) | company | from 1.5x | from 2x |
| Production quantity, last year (1.3x) and previous month (1.2x) agree | major product | from 1.5x | from 3x |
| Sales quantity, same confirmations | major product | from 1.5x | not sent |
| New product: absent in the previous 12 months | product | 2% of the month's sales or more | 10% or more |

Local history, the six months in which every rule can fire (Ordibehesht to Mehr 1405, 2,673 reports of 451 companies):

| Mode | Reports that send a message | Messages a month over all companies |
|---|---|---|
| «جهش‌ها و افت‌های بزرگ» | 17.5% | about 78 |
| «همه‌ی تغییرات مهم» | 48.8% | about 218 |

Farvardin 1405 is the outlier: 48% of reports reach the big level, almost all of them falls.

## 4. Scope by slice

1. **Detection and Telegram.** Signals stored per report; subscription, modes, credit charge, spending cap; Telegram
   delivery; settings screen.
2. **In the app.** Alert list and unread mark, built on the Feature 099 API.
3. **Web Push on the PWA.** Push subscription, service-worker handler, VAPID keys, permission prompt.

## 5. Decisions already made by the owner (2026-12-01)

- Scope is the user's choice: all companies, or the user's followed symbols.
- Price per message: fewer than 10 followed companies 1 credit; 10 to 20 (both ends included) 2 credits; more than
  20, or all companies, 5 credits.
- One charge per report message, whatever the number of signals and channels.
- When credits run out the user gets one free "credits finished" message.
- A monthly spending cap, and a mode that sends only the largest changes, under a meaningful name.
- Phone notification means Web Push on the PWA.
- Product-level sales amount is not a signal. Non-product lines are excluded from every figure.

## 6. Out of scope

- Service companies' monthly reports (`ServiceSales`), banks, insurers, investment and holding companies.
- CyclicalWaves and CodalDb monthly rows (no product lines, rows overwritten in place).
- Alerts on year-to-date or adjustment output types; a separate "material correction" alert.
- Per-user thresholds. A user picks a mode, not numbers.
- Native apps, email, SMS.
- Any wording that recommends buying or selling.

## 7. Key decisions

### D1. Detect once per report, deliver to many

Detection belongs to the financial data context and is the same for every user. A new `MonthlyActivitySignal` set is
computed per accepted single-month report and stored. Delivery reads stored signals and the subscriptions. Neither
side calls the other; the stored signal row is the contract. Evaluating per user, as conditional trackers do, would
repeat the same work for every subscriber and make results differ between users.

The rules live in a pure Domain policy (`MonthlyActivitySignalPolicy`): inputs are the month's product figures, the
12-month history and the market median; output is the list of signals. No database or clock inside.

### D2. The rules of section 3

- **Baseline.** Average of the previous 12 months; a month the product is missing from counts as zero. At least six
  earlier months are required, otherwise the report is not evaluated.
- **Sales amount is measured against the market.** The company's ratio is divided by the median ratio of all
  evaluated companies of the same month. This removes inflation and common seasonality without a price index.
- **Confirmation.** The previous month must move the same way (1.2x). Quantities must also agree with the same month
  of last year (1.3x). A missing comparison month means no signal.
- **Major product.** At least 10% of the company's sales amount over the previous 12 months. Small lines swing by
  hundreds of percent and mean nothing.
- **Thresholds are configuration**, validated at startup, not constants in code.

### D3. Non-product lines are excluded

Left out of every figure, including the company total: lines whose title contains «ارائه خدمات» (this category holds
«سود سرمایه گذاریها»), lines ending in «برگشت از فروش», investment profit, and other-income lines. Export lines and
toll manufacturing («کارمزدی») stay. «سود سوزآور» is a product. The list is one owned classifier in the Domain with
tests on real titles; the backtest's pattern is its first version. Excluded lines are about 1.2% of the sales amount.

### D4. Product identity and "new product"

- The key is the existing fallback: normalised title plus normalised unit, per company.
- New means no row in the previous 12 months, in a company with at least six earlier months.
- **Rename guard.** If a product with the same unit was present last month and is missing this month, the new product
  is treated as a probable rename and no signal is raised (OQ-253). In the backtest this is about 40% of candidates.
- A product whose export line appears for the first time is a new line, not a new product; the message says so.

### D5. Subscription and modes

One subscription per user: on or off, scope (followed symbols or all companies), mode, monthly spending cap. A user
may mute single companies (existing symbol preference).

- **«جهش‌ها و افت‌های بزرگ»** — default. The right-hand column of section 3.
- **«همه‌ی تغییرات مهم»** — everything in the table.

The screen states the expected volume in plain numbers taken from the last three months, for the user's own scope.

### D6. Credits

- Charged when the message is handed to the first channel that accepts it; one charge per user and report.
- The tier is decided at that moment from the scope and the number of followed companies.
- **Spending cap.** A monthly limit in credits, set by the user (default in OQ-254). At the cap, messages stop until
  the next Jalali month and the user is told once, free of charge.
- **No credits.** One free "credits finished" message, then silence until credits return. Signals are still stored,
  so the in-app list (slice 2) can show what was missed without content: count only.
- A failed delivery on every channel is not charged.

### D7. Delivery rules

- **One message per report**, signals ordered by size, at most five named products, then "and N more".
- **Idempotency.** Deduplication key = user + company + period. A re-run sends nothing new.
- **Corrections.** A new accepted revision is evaluated again. A message goes out only if the highest level rises or
  a signal changes direction; it is marked «اصلاحیه» and charged as a new message (OQ-258).
- **Backfill.** Only the latest period of a company, published or first stored within the last 10 days, can alert.
  The existing `InsightSourceFreshness.NewlyAvailableMonthlyReports` filter is reused.
- **Start of the month.** Until 30 reports of a month exist, the previous month's market median is used (OQ-256).
- **Quiet hours, daily cap, digest** of the Notifications module apply unchanged. A digest lists reports; each listed
  report is one charge.

### D8. Channels

`NotificationChannel` gains `InApp` and `WebPush`. Each channel is a transport behind the existing dispatcher port.
A failure of one channel does not block the others. Web Push needs a subscription store (endpoint, keys, user agent,
last success), removal of subscriptions the push service reports as gone, and a payload with no figures beyond the
company and one line, because a lock screen is public.

### D9. Existing sales anomaly insight

`MonthlySalesAnomalyDetector` keeps its ±30% rule for the insight feed in this feature. The backtest shows that rule
fires on two thirds of reports; replacing it is a separate decision (OQ-259).

## 8. Data model (draft, additive)

- `MonthlyActivitySignals`: report key (provider, company, period, revision fingerprint), signal kind, level, product
  key and title, ratio, confirmations, market median used, rule version, created at. Unique on report key + kind +
  product key.
- `MonthlyActivityAlertSubscriptions`: actor, tenant, enabled, scope, mode, monthly cap, updated at.
- `MonthlyActivityAlertDeliveries`: actor, company, period, level sent, credits charged, tier, charged at; unique on
  actor + company + period + revision reason.
- `WebPushSubscriptions` (slice 3).

## 9. API (draft, actor-scoped, `private, no-store`)

- `GET/PUT api/v1/monthly-activity-alerts/me` — subscription, with the expected monthly volume and cost.
- `GET api/v1/alerts/me` — existing; gains this alert type (slice 2).
- `POST/DELETE api/v1/push-subscriptions/me` (slice 3).

## 10. Frontend

- Settings: switch, scope, mode with the two names and one line each, spending cap, expected volume and cost.
- Slice 2: bell with unread count, list, each item opens the «روند تولید و فروش» answer for that company.
- Slice 3: permission prompt only after the user turns the phone channel on; iOS hint to add the app to the home
  screen first.

## 11. Security, reliability, observability

- All reads and writes are scoped to the signed-in actor and tenant. Signals contain public report data only.
- Fan-out is bounded: batches per report, a queue with a size limit, a per-run time budget. The first days of a month
  bring hundreds of reports; with the all-companies scope each produces one intent per subscriber.
- Charging and enqueueing are one unit of work per user and report; a retry cannot charge twice.
- Outbound calls (Telegram gateway, push services) have explicit timeouts, bounded retries with backoff, and a
  circuit breaker per channel.
- Metrics: reports evaluated, signals by kind and level, share of reports that alert (the backtest's number, live),
  messages sent and failed by channel, credits charged, cap and no-credit stops, rename suppressions.
- A master switch `MonthlyActivityAlerts:Enabled`, default off, and one switch per channel.

## 12. Alternatives considered

- **Fixed percent thresholds** (the first idea): rejected by the backtest, 47% of reports at the top level.
- **Compare with the previous month only**: 27% of reports move more than 50% month to month.
- **Each company against its own volatility**: about 8–12% of reports and no market median needed, but 20 months of
  history is too short to estimate it per company, and it hides a change that is normal for a volatile company yet
  large in money. Worth a second look when more history exists (backlog).
- **Conditional tracker rules** (Feature 091): the limit of five rules and per-user evaluation do not fit.
- **Extending Codal alert subscriptions** (Feature 090): those announce every report; this feature filters by content.

## 13. Risks

- **Rates come from a local database with 20 months of history.** Production may differ; the first months after
  release may differ again.
- **The big mode still fires on 17.5% of reports**, above the 10% first aimed for. With all companies that is about
  78 messages and 390 credits a month. The cap is the user's protection; the screen must show the number up front.
- **Farvardin.** Half of all reports reach the big level, nearly all as falls (OQ-255).
- **Title-based identity.** A rename that also changes the unit, or a split of one line into two, still looks new.
- **Web Push from Iran.** Chrome and Android deliver through FCM, whose reachability without a VPN is not known to
  the agent; iOS delivers only to a PWA added to the home screen (iOS 16.4 or later).
- **Provider revisions.** A late correction can turn a sent alert into a wrong one; the message names the report
  version it was based on.

## 14. Check before Gate B

1. Run the backtest on production and compare the rates of section 3.
2. Test Web Push on real devices in Iran, without a VPN: Android Chrome, iOS home-screen PWA, desktop Chrome and
   Firefox. Slice 3 is planned only if this passes.
3. Read the exclusion classifier's misses: titles it removes that are products, and non-products it keeps.
4. Confirm how credits are reserved and committed for a background charge with no user request in progress.
5. Count subscribers the fan-out must handle at launch, to size batches.

## 15. Acceptance criteria (draft; finalised after Gate A)

- A newly accepted single-month report with at least six earlier months produces the signals of section 3 and no
  others; the same report evaluated twice produces the same rows once.
- Lines of D3 change no figure.
- A backfilled or older period produces no message.
- A subscribed user receives exactly one message per report and is charged once, by the tier in force at send time.
- At the cap and at zero credits the user gets one free notice and no further messages or charges.
- In the big mode no message is sent for a report whose signals are all at the lower level.
- A probable rename raises no new-product signal.
- With the master switch off nothing is evaluated, sent or charged.

## 16. Questions for the owner

| Id | Question | Agent's proposal |
|---|---|---|
| OQ-253 | Probable rename of a product | No signal |
| OQ-254 | Default monthly spending cap | 30 credits for followed symbols, 150 for all companies; the user can change it |
| OQ-255 | Farvardin and other months when most of the market moves together | Nothing special in the first release; the message states the market median of the month |
| OQ-256 | Market median before 30 reports of the month exist | Use the previous month's median |
| OQ-257 | Order of slices | Telegram, then in the app, then Web Push after the device test |
| OQ-258 | A correction that changes the result | Send again, marked «اصلاحیه», charged as a new message |
| OQ-259 | The existing ±30% sales anomaly insight | Leave it in this feature; decide separately |
| OQ-260 | Is the 17.5% rate of the big mode acceptable, or should production quantity leave that mode (9.0%)? | Keep 17.5% with the cap |

## 17. Delivery after Gate A

User story and tasks for slice 1 only, then Gate B for slice 1. Slices 2 and 3 get their own plans.
