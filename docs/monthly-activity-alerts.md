# Monthly Production and Sales Alerts (Feature 175)

Design and decisions: `specs/175-monthly-production-sales-alerts/design-proposal.md` (slice 1) and
`specs/175-monthly-production-sales-alerts/changes/alerts-in-messages/design-proposal.md` (slice 2, in-app
delivery). This page is for operating it.

## What it does

1. **Evaluates** each newly received single-month production and sales report (NoavaranCurrentApi, `ProductSales`,
   `OutputType = 0`) once, for everybody, and stores the result in `MonthlyActivityEvaluations` and
   `MonthlyActivitySignals`.
2. **Queues a message** per subscribed user and report (`MonthlyActivityAlertDeliveries`). With
   `InAppEnabled` off (slice 1): one Telegram `NotificationIntents` row. With it on (slice 2): one message in the
   user's «پیام‌ها» inbox, plus a free Telegram copy for a user with a linked account.
3. **Charges** 1, 2 or 5 credits. With `InAppEnabled` off: when the Telegram message is delivered; a message that
   is suppressed, expires or is dead-lettered is never charged. With it on: when the in-app message is written;
   delivery of the free Telegram copy is not checked and changes nothing.

All three steps run in `MonthlyActivityAlertWorker` (Worker host), every `MonthlyActivityAlerts:IntervalSeconds`
(300). Each step has a unique key, so a pass that fails half-way is repeated safely.

## Switches

| Setting | Env var | Default | Effect |
|---|---|---|---|
| `MonthlyActivityAlerts:Enabled` | `MONTHLY_ACTIVITY_ALERTS_ENABLED` | false | Evaluation runs; the settings API and screen appear |
| `MonthlyActivityAlerts:DeliveryEnabled` | `MONTHLY_ACTIVITY_ALERTS_DELIVERY_ENABLED` | false | Messages are queued and charged |
| `MonthlyActivityAlerts:InAppEnabled` | `MONTHLY_ACTIVITY_ALERTS_IN_APP_ENABLED` | false | Needs `DeliveryEnabled`. Charges on the in-app message; a Telegram link is no longer required to turn the alert on |
| `MonthlyActivityAlerts:AppUrl` | `MONTHLY_ACTIVITY_ALERTS_APP_URL` | empty | Link at the end of each message |

With `InAppEnabled` off, delivery also needs `Notifications:Dispatcher:Enabled`, a linked Telegram account and the
plan capability `Notifications.Telegram`. With it on, every subscriber gets the in-app message regardless of a
Telegram link; the dispatcher and plan capability only affect the free Telegram copy. Thresholds and bounds are in
the same section (`ImportantRatio`, `BigAmountRatio`, `BigQuantityRatio`, `MinimumMarketReports`, …) and are
validated at startup; a bad value stops the host.

Users set the alert on «هشدارها» (`/alerts`, phone `/m/account/alerts`), reached from the account menu and the
phone's account page. The entry appears only while the settings API answers (404 while `Enabled` is off);
«اتصال تلگرام» only links to it (BUG-081, change `alert-settings-entry`).

## Turning it on

1. Deploy; the migration `Feature175MonthlyActivityAlerts` adds four tables and changes none. Slice 2 adds one
   nullable column, `auth_in_app_conversations.SystemThreadKey` (Auth stream); it changes no existing row.
2. Set `MONTHLY_ACTIVITY_ALERTS_ENABLED=true` and leave delivery off. On the first new report the worker also
   evaluates the three months before it (`BackfillMonths`), without any delivery. This gives the first live month
   a market median and gives the settings screen its estimate.
3. Read one month of stored signals against the reports (queries below).
4. Set `MONTHLY_ACTIVITY_ALERTS_DELIVERY_ENABLED=true`. Signals stored while delivery was off are announced then;
   to avoid that, complete them first:
   `UPDATE "MonthlyActivityEvaluations" SET "FanOutCompletedAtUtc" = now() WHERE "FanOutCompletedAtUtc" IS NULL;`
5. Optionally, once delivery is stable, set `MONTHLY_ACTIVITY_ALERTS_IN_APP_ENABLED=true` to move the charge to
   the in-app message and let users without Telegram turn the alert on.

Turning any switch off stops the corresponding step at the next pass. Nothing needs to be undone.

## What to look at

```sql
-- Share of evaluated reports that alert, per Jalali month. Compare with the backtest
-- (docs/sql-queries/monthly-production-sales-alert-backtest.sql): about 17% big, 49% any, locally.
SELECT "JalaliYear", "JalaliMonth", "Origin",
       count(*) FILTER (WHERE "Status" = 'Evaluated')                     AS evaluated,
       count(*) FILTER (WHERE "HighestLevel" = 2)                         AS big,
       count(*) FILTER (WHERE "HighestLevel" >= 1)                        AS any_signal,
       count(*) FILTER (WHERE "Status" <> 'Evaluated')                    AS not_evaluated,
       min("MarketMedian") AS median_min, max("MarketMedian") AS median_max
FROM "MonthlyActivityEvaluations"
GROUP BY 1, 2, 3 ORDER BY 1, 2, 3;

-- The signals of one company.
SELECT e."JalaliYear", e."JalaliMonth", e."RatioToAverage", e."MarketMedian", e."MarketMedianSource",
       s."Kind", s."Level", s."Direction", s."ProductTitle", s."Ratio", s."PreviousMonthRatio", s."LastYearRatio"
FROM "MonthlyActivityEvaluations" e JOIN "MonthlyActivitySignals" s ON s."EvaluationId" = e."Id"
WHERE e."ExternalCompanyId" = '4' ORDER BY e."PeriodEnd" DESC, s."Level" DESC;

-- Deliveries and charges of the current month.
SELECT "Status", count(*), sum("Credits") FROM "MonthlyActivityAlertDeliveries"
WHERE "CreatedAtUtc" > now() - interval '31 days' GROUP BY 1;
```

The worker logs one line per pass that did something: reports evaluated and backfilled, reports with signals,
messages queued, cap and no-credit stops, charged, not delivered, unpaid, in-app written, in-app not deliverable.

- `Unpaid` is a message whose credits were gone by the time it was settled (OQ-261): with `InAppEnabled` off, a
  delivered Telegram message; with it on, this does not happen (the charge is tried right after the in-app write,
  in the same pass). It is not retried.
- With `InAppEnabled` off, a `Pending` delivery older than the message lifetime (72 hours) means the dispatcher is
  not running.
- With `InAppEnabled` on, `InboxNotDeliverable` rows are a recipient who is not an enabled, unlocked tenant member,
  or a message past the 2,000-character body limit of «پیام‌ها» (the composer is written to stay well under it).
- `not_evaluated` rows are reports with fewer than six earlier months or without product lines.

## Late reports and the Codal catch-up (BUG-133)

Monthly reports otherwise reach us only through the Noavaran channel posts (Feature 133) or a manual admin fetch; a
missing or failed post was never retried, and no stored report knew its Codal publish time. Since BUG-133
([change](../specs/175-monthly-production-sales-alerts/changes/late-monthly-reports/user-story.md)):

- `MonthlyReportCatchUpWorker` (Worker host) reads Codal's market-wide list of monthly activity letters
  (`LetterType=58`, newest first, through the fund Codal client: same pacing, timeouts and block handling) every
  `MonthlyReportCatchUp:IntervalSeconds` (1800), down to the newest letter of the previous complete pass or
  `LookbackDays` (10; the first pass `InitialLookbackDays`, 25). Each letter is stored once in
  `MonthlyReportPublications` (TracingNo, symbol, company, Jalali month, correction, publish time).
- A letter is first checked `GraceMinutes` (20) after publication, leaving room for the channel post. If the report is
  missing it is fetched with the single-company direct ingestion (the Feature 133 path), at most `MaxFetchesPerPass` (20)
  companies a pass. A fetch that does not bring it is retried after 30 min, 1, 2, 4, 8 h, then every 12 h, until
  `GiveUpAfterHours` (72) after publication (`GaveUp`, one warning).
- Feature 175 takes, for each live report, the newest letter of its company and month published before the report was
  received. Received within `MonthlyActivityAlerts:LateAfterHours` (24) of publication: normal message. Within
  `SuppressAfterDays` (7): message with «این گزارش … در کدال منتشر شده و با تأخیر به دست ما رسیده است.». Later: stored
  and counted in the market median, never announced or charged (`Delivery = 'Suppressed'`). When the first report we
  stored came from a correction letter, the message says «این پیام بر پایه‌ی اصلاحیه‌ی گزارش این ماه است.». A report
  without a known letter is announced as before.

| Setting | Env var | Default |
|---|---|---|
| `MonthlyReportCatchUp:Enabled` | `MONTHLY_REPORT_CATCHUP_ENABLED` | false |
| `MonthlyReportCatchUp:IntervalSeconds`, `LookbackDays`, `InitialLookbackDays`, `MaxPagesPerPass`, `MaxFetchesPerPass`, `GraceMinutes`, `GiveUpAfterHours` | `MonthlyReportCatchUp__…` | 1800, 10, 25, 60, 20, 20, 72 |
| `MonthlyActivityAlerts:LateAfterHours`, `SuppressAfterDays` | `MonthlyActivityAlerts__…` | 24, 7 |

Turning it on: set `MONTHLY_REPORT_CATCHUP_ENABLED=true` and recreate the worker. The log line
«Monthly report catch-up: pages …» appears every pass. Read-only checks:

```sql
-- Letters by status (Waiting/GaveUp are reports the provider has not returned).
SELECT "Status", count(*), min("PublishedAtUtc") FROM "MonthlyReportPublications" GROUP BY 1 ORDER BY 1;
-- Live evaluations by delivery class since the switch.
SELECT "Delivery", count(*), max("LateHours") FROM "MonthlyActivityEvaluations"
WHERE "Origin" = 'Live' AND "EvaluatedAtUtc" > now() - interval '7 days' GROUP BY 1;
```

Turning it off stops the worker at the next start; letters and evaluation columns stay and change nothing.

## Known limits

- A report among the first thirty of its month is measured against the previous month's market median.
- Product identity is the normalised title plus unit. A renamed product is recognised only when a product of the
  same unit disappears in the same month.
- `MonthlySalesAnomalyDetector` (the insight feed) still uses its own ±30% rule (OQ-259).
- With `InAppEnabled` on, every alert and free notice of a user lands in one «پیام‌ها» thread
  («هشدار گزارش تولید و فروش ماهانه»), newest last; nothing removes old messages from it (OQ-282). The message
  does not link to the «روند تولید و فروش» answer (OQ-280).
