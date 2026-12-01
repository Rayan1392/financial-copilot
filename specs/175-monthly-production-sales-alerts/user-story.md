# User Story: Monthly Production and Sales Alerts — slice 1 (detection and Telegram)

## Feature Folder

`175-monthly-production-sales-alerts`

## Layers / Area

Layers: backend, database, frontend, ops
Area: FinancialData, Notifications, Billing

## Priority

P2

## Complexity

L (slice 1 of three; slices 2 and 3 get their own stories and plans)

## Depends On

None. Builds on released features: 057/059 (monthly activity), 087 (Telegram link), 090 (Codal alert subscriptions),
followed symbols, the Notifications module and Billing.

## References

- `specs/175-monthly-production-sales-alerts/design-proposal.md` (approved at Gate A on 2026-12-01; OQ-253 to OQ-260)
- `docs/sql-queries/monthly-production-sales-alert-backtest.sql` (the rules as SQL; reference for expected results)
- `docs/domain-glossary.md` terms used: Monthly Report, Output Type, Followed Symbol, Notification Intent
- Data model: `FinancialIngestionDbContext` — `MonthlyReports`, `MonthlyReportLineItems`, `FollowedSymbols`,
  `NotificationIntents`, `NotificationOutcomeHandoffs`
- Code: `Infrastructure/Financial/Insights/MarketInsightDetectors.cs` (`InsightSourceFreshness`,
  `SubscribedCodalAnnouncementDetector`), `Infrastructure/Notifications/NotificationDispatcher.cs`,
  `Infrastructure/Financial/CodalAlerts/CodalAlertSummaryUseCase.cs` (reserve and commit outside chat),
  `Billing/Contracts/BillingContracts.cs`
- Related specs: `specs/059-monthly-activity-output-type-segmentation/user-story.md`,
  `specs/129-monthly-product-production-sales-intelligence/`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a signed-in user who follows companies,
I want a Telegram message when a company's new monthly production and sales report shows a large change,
so that I learn about it without opening every report myself.

## Business Context

Around 450 production companies publish a monthly report in the first days of each Jalali month. Most reports hold
nothing unusual. The value is in the few that do, told once, with the size of the change and what it was measured
against. Each message costs credits, so the user must see the expected volume and can cap the spending.

## Scope

- Signals computed once per newly accepted single-month report of NoavaranCurrentApi (`ReportType = ProductSales`,
  `OutputType = 0`), stored, independent of users.
- The four signals and two modes of design section 3; non-product lines excluded (D3); rename guard (D4).
- One subscription per user: on or off, scope (followed symbols or all companies), mode, monthly spending cap.
- One Telegram message per user and report, in Persian, with a link to the app.
- Credits: 1, 2 or 5 per message by tier; balance and cap checked before sending, charged on delivery (OQ-261).
- Free notices: spending cap reached; credits finished.
- Settings block on the Telegram page, with expected monthly volume and cost.
- Master switch, default off.

## Out Of Scope

- Alert list and bell in the app (slice 2); Web Push (slice 3).
- Changing `MonthlySalesAnomalyDetector` (OQ-259).
- Service companies, CyclicalWaves and CodalDb monthly rows, other output types.
- Per-user thresholds; a rule based on each company's own volatility (→ `specs/backlog.md`).
- A Persian template system for other notification types. Only the seam this feature needs is added.

## Functional Requirements

1. **Evaluation.** For each newly available report (the existing `NewlyAvailableMonthlyReports` rule, narrowed to
   NoavaranCurrentApi and `ProductSales`) the system stores one evaluation row with the company's sales amount, its
   12-month average, the number of earlier months and the ratio. A report with fewer than six earlier months is
   stored as not evaluated, with the reason.
2. **Market median.** The median of the ratios of the same month, once 30 evaluations of that month exist; before
   that, the previous month's median; if neither exists, the report raises no sales-amount signal.
3. **Signals.** As design section 3 and D2: company sales amount (1.5x / 2x, previous month agrees by 1.2x),
   production quantity of major products (1.5x / 3x, last year 1.3x and previous month 1.2x agree), sales quantity
   of major products (1.5x, lower level only), new product (2% / 10% of the month's sales amount). Falls use the
   inverse ratios.
4. **Excluded lines.** Lines matching the D3 classifier take part in no figure.
5. **New product.** Absent in the previous 12 months; no signal when a same-unit product present last month is
   missing this month (OQ-253).
6. **Corrections.** A new accepted revision of an evaluated report is evaluated again. Users are told again only if
   the highest level rises or a signal changes direction; that message is marked «اصلاحیه» and charged (OQ-258).
7. **Who receives.** Users with the subscription on, whose scope covers the company (all companies, or the company
   is among their followed symbols and not muted), whose mode covers the report's highest level, who have a linked
   Telegram account and the `Notifications.Telegram` capability.
   Amended by `changes/alerts-in-messages` (slice 2, `MonthlyActivityAlerts:InAppEnabled`): every matching
   subscriber, with no Telegram link required; a linked account additionally gets a free Telegram copy.
8. **Price.** By the tier in force when the message is prepared: fewer than 10 followed companies 1 credit; 10 to 20
   2 credits; more than 20, or all companies, 5 credits.
9. **Charging** (amended 2026-12-01, OQ-261 = A; a credit reservation lives five minutes and cannot be held
   until delivery). When the message is prepared the user's spendable balance and cap are checked. Credits are
   reserved and committed in one step when the message is delivered; a message that ends in any other terminal
   state is never charged. One charge per user, company, period and reason (first message or one correction). A
   retry never charges twice. Known gap, accepted: credits spent elsewhere between preparing and delivering can
   let one message through unpaid; it is recorded as unpaid, not retried. Every plan that has
   `Notifications.Telegram` may use the alert; there is no separate plan capability (OQ-262 = A).
10. **Spending cap.** Credits committed and reserved in the current Jalali month never exceed the user's cap.
    Defaults: 30 for followed symbols, 150 for all companies (OQ-254). At the cap the user gets one free notice for
    that month and no further messages until the next month.
11. **No credits.** When a reservation fails for lack of credits the user gets one free notice; no further notice
    until a later message has been charged successfully.
12. **Message.** Company symbol, Jalali month, each signal with its ratio and what it was compared with, the market
    median used, at most five products then «و N مورد دیگر», a link to the app, and the standing disclaimer. No
    buy or sell wording.
13. **Estimate.** The settings response states, for the user's current scope and each mode, how many messages and
    credits the last three evaluated months would have produced.
14. **Switch.** With `MonthlyActivityAlerts:Enabled` off nothing is evaluated, queued or charged, and the settings
    block is hidden. A second switch, `DeliveryEnabled`, lets evaluation run alone first.

## Data / Schema

`FinancialIngestionDbContext`, one additive migration `Feature175MonthlyActivityAlerts`:

- `MonthlyActivityEvaluations` — provider, external company id, period end, Jalali year and month, revision
  fingerprint, sales amount, 12-month average, earlier months, ratio, market median used, median source (same month
  or previous), highest level, status (evaluated or not, with reason), rule version, evaluated at. Unique on
  provider + company + period end + revision fingerprint. Index on Jalali year + month.
- `MonthlyActivitySignals` — evaluation id, kind, level, direction, product key, product title, unit, ratio,
  previous-month ratio, last-year ratio, share. Unique on evaluation id + kind + product key.
- `MonthlyActivityAlertSubscriptions` — tenant, actor, actor type, enabled, scope, mode, monthly cap, cap notice
  month, no-credit notice sent at, version, updated at. Unique on tenant + actor + actor type.
- `MonthlyActivityAlertDeliveries` — tenant, actor, actor type, evaluation id, external company id, period end,
  reason, level, tier, credits, charge status (reserved, committed, released), reservation key, notification intent
  id, Jalali charge month, created at, settled at. Unique on tenant + actor + actor type + company + period end +
  reason. Index on actor + Jalali charge month.

No change to existing tables. Money columns are `numeric`; ratios `numeric(18,6)`.

## API (if any)

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| GET | `api/v1/monthly-activity-alerts/me` | — | subscription, followed count, current tier, credits used this month, estimate per mode, Telegram link state | `private, no-store`; 404 when the feature is off |
| PUT | `api/v1/monthly-activity-alerts/me` | enabled, scope, mode, monthly cap, version | the same as GET | validates cap (1 to 5,000); version conflict returns 409 |

## AI Query Path (if any)

None.

## UI (if any)

A block «هشدار گزارش تولید و فروش ماهانه» on `/_app/telegram-link`, under the Codal alert settings:

- Switch «هشدار فعال باشد».
- Scope: «نمادهای دنبال‌شده‌ی من» / «همه‌ی شرکت‌ها».
- Mode: «جهش‌ها و افت‌های بزرگ» (دو برابر شدن یا نصف شدن فروش، سه برابر یا یک‌سوم شدن تولید، محصول جدید بااهمیت) /
  «همه‌ی تغییرات مهم» (تغییرهای ۱٫۵ برابری به بالا در فروش، تولید و مقدار فروش، و محصول جدید).
- «سقف مصرف ماهانه» in credits, and credits used this month.
- Estimate line: «با این انتخاب، در سه ماه گذشته به‌طور میانگین ماهی N پیام و M اعتبار می‌شد.»
- Price line with the three tiers and the user's current tier.
- Without a linked Telegram account: the block explains that the link is needed and the switch is disabled.

RTL, same components as the Codal alert settings. Telegram: one new message text and two notice texts.

## Non-Functional Requirements

- **Purity.** Rules, the line classifier, tier and cap decisions are Domain code with no database, clock or IO.
- **Bounds.** One run handles at most a configured number of reports and a time budget; fan-out pages subscribers;
  the previous-month backfill is a separate, restartable admin action with a dry run.
- **Idempotency.** Evaluation, signals, deliveries, reservations and intents each have a unique key; every step can
  be repeated.
- **Isolation.** Own worker and switch; a failure never stops report ingestion or insight generation.
- **Authorization.** Subscription endpoints are scoped to the signed-in actor and tenant.
- **Observability.** Structured logs and counters: reports seen, evaluated, skipped by reason, signals by kind and
  level, share of reports that alert, subscribers matched, messages queued, credits reserved, committed, released,
  cap and no-credit stops, rename suppressions, run duration.
- **Configuration.** Thresholds and bounds in `MonthlyActivityAlertOptions`, validated at startup.

## Acceptance Criteria

- [x] AC-01 On the fixture history, the stored signals of a month equal the result of the backtest SQL for that
  month (same kinds, levels and products).
- [x] AC-02 A report evaluated twice leaves one evaluation and one set of signals.
- [x] AC-03 Lines of design D3 change no figure; «سود سوزآور» and «… کارمزدی» lines are kept.
- [~] AC-04 A report with fewer than six earlier months, an older period, or a backfilled month queues no message.
  Open: the six-month minimum and the latest-period rule are tested; a backfilled month is covered by the shared freshness rule, with no test of its own here.
- [x] AC-05 A probable rename raises no new-product signal.
- [x] AC-06 With fewer than 30 evaluations of the month, the previous month's median is used and recorded.
- [x] AC-07 A user in «جهش‌ها و افت‌های بزرگ» gets no message for a report whose highest level is the lower one;
  a user in «همه‌ی تغییرات مهم» does.
- [x] AC-08 Scope: a followed-symbols user gets messages only for followed, unmuted companies; an all-companies user
  for every company.
  A muted company is tested with the real dispatcher on PostgreSQL: the message is prepared, suppressed as
  `SymbolMuted`, never charged, and its credits leave the month's spending.
- [x] AC-09 Tiers: 9 followed → 1 credit; 10 and 20 followed → 2; 21 followed → 5; all companies → 5.
- [x] AC-10 One message and one charge per user and report; repeating the run, or two runs at once, changes neither.
  Two runs at once are tested on PostgreSQL with two connections, for evaluation, fan-out, the cap notice and settlement.
- [x] AC-11 Delivered → charged once (amended, OQ-261). Suppressed, expired or dead-lettered → nothing charged. Delivered with no credits left → recorded as unpaid, no retry.
  Proven on the billing tables with the real reservation, finalization and pricing services
  (`MonthlyActivityAlerts175BillingPostgreSqlTests`); only the account lookup is a stand-in there.
  Amended again by `changes/alerts-in-messages` (slice 2): with `InAppEnabled` on, the charge moves to the in-app
  write and the Telegram copy's delivery is not checked; see that change's own acceptance criteria.
- [~] AC-12 At the cap: one free notice in that Jalali month, no further messages or reservations; they resume the
  next month.
  Open: the cap and the single notice are tested; resuming in the next month is covered only by the Domain test of the notice.
- [x] AC-13 No credits: one free notice, no message; no second notice until a later charge succeeds.
- [x] AC-14 A correction that raises the level or flips a direction sends one message marked «اصلاحیه» with one
  charge; a correction that changes neither sends nothing.
- [x] AC-15 The message is Persian, names the comparison and the market median, lists at most five products, and
  contains no buy or sell wording.
- [x] AC-16 `GET` returns the estimate per mode; it equals the count over the last three evaluated months for the
  user's scope.
- [~] AC-17 `PUT` rejects another user's data, an out-of-range cap and a stale version.
  Cap range (400), stale version (409) and an unknown scope or mode (400) are tested through HTTP.
  Open: the route is `/me` only, so another user's data cannot be addressed; there is no test with a second user.
- [x] AC-18 With the master switch off: no evaluation, no intent, no reservation, endpoints return 404, the block is
  hidden. With only delivery off: evaluations and signals are stored, nothing is queued or charged.
  Both switches are tested at the runner, the 404 of both endpoints through HTTP, the hidden block in the frontend.
- [x] AC-19 The settings block saves, shows the estimate and the current tier, and is disabled without a Telegram link.
  Amended by `changes/alerts-in-messages` (slice 2): with in-app delivery on, the switch works without a link; see
  that change's own acceptance criteria.
- [ ] AC-20 Owner check on production, delivery off: one month of stored signals read against the reports.

## Assumptions

- Checked in task 1.2: a reservation lives five minutes, so charging moved to delivery (OQ-261); three operation
  codes carry the three prices.
- `Notifications:Dispatcher:Enabled` is on in production. If it is off, delivery waits for the owner to turn it on.
- Followed symbols and monthly reports share `ExternalCompanyId`, as the Codal alert detector already assumes.
- The local rates (17.5% and 48.8% of reports) hold on production; the owner runs the backtest there (design 14.1).
