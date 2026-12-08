# BUG-133 — Monthly production/sales reports reach us days late and alert as new — design proposal

Status: Gate A approved by Kamran on 2026-12-08 with the recommended answers to §5 (late rule a, parts A+B+C together, one-time catch-up). Layers: backend, database, ops. Area: FinancialData, Notifications.
Related: specs/133-telegram-channel-monthly-report-trigger, specs/057-nadpco-monthly-activity-freshness-and-sales-lookup,
specs/175-monthly-production-sales-alerts, docs/monthly-activity-alerts.md, change «codal-fetch-skip-stored» (Codal list client).

## 1. What happened (prod, read-only, 2026-12-08)

| | بپیوند (13957) | غالبر (30) |
|---|---|---|
| Aban 1405 report on Codal | 1405/09/07 18:10 Tehran (2026-11-28 14:40 UTC) | 1405/09/07 17:57 Tehran; correction 1405/09/16 14:46 |
| First stored by us | 2026-12-07 08:30 UTC | 2026-12-07 11:22 UTC |
| What made us fetch it | `nadpco-single-monthly-direct` run from an admin endpoint (no channel post exists) | Noavaran channel post msg 5516 for the **correction** |
| Alert | 08:34 UTC, `initial`, 5 credits | 11:22 UTC, `initial`, 5 credits (no «اصلاحیه» line: we never had the original) |

- Monthly ProductSales reports enter prod only through Feature 133 (Noavaran mirror channel posts, one company per post)
  or a manual admin fetch. The daily NADPCO scheduled sync ran only FinancialStatements/FundamentalIndexes; it requested
  no monthly data for these companies between 2026-11-25 and 2026-12-07 (spec 057 Phase B refresh is skipped; likely the
  "manual monthly backfill completed" marker is missing — to be confirmed).
- No channel post for either original Aban report was stored. 2026-11-28 had 14 `Failed` channel-monthly rows whose
  ResponseJson names no company, so we cannot tell which reports they were. A failed or missing post is never retried.
- `MonthlyReports.ProviderPublishedAtUtc` and `PublishedAt` are NULL in every row: the ProductSales payload gives no
  usable publish time, so Feature 175 cannot tell a 9-day-old report from a fresh one (`GetNewReportsAsync` uses
  `LastSynchronizedAt` only).

## 2. Goals
1. A monthly report published on Codal is in our database within a bounded time (target: same day), even when the
   channel post is missing or fails.
2. Every stored monthly report knows when Codal published it and whether the letter was a correction.
3. A report that reaches us late does not look like fresh news to the user.

## 3. Proposed design

### Part A — Codal-driven catch-up (Reconciler)
- New worker job `MonthlyReportCodalReconciler` (Worker host), every 30 min (configurable), switch
  `MonthlyReportCatchUp:Enabled` (default false).
- Reads Codal's market-wide list of monthly activity letters (`LetterType=58`, newest first) with the existing Codal
  HTTP client pattern (explicit timeout, bounded pages, stop at the last seen publish key). Each letter gives symbol,
  period end (from the title), correction flag («اصلاحیه»), TracingNo and publish time.
- Stores each letter once in a new table `MonthlyReportPublications` (TracingNo unique; company resolved by symbol;
  status Pending → Fetched | NotYetAtProvider | Unresolved | GaveUp; attempts; next attempt time).
- For a Pending letter whose company/period has no stored revision synced after the letter's publish time, it calls the
  existing `ISingleCompanyMonthlyIngestionService` (same path as Feature 133). If Noavaran has no data yet, retry with
  backoff (30 min, 1 h, 2 h, … capped) for up to 3 days, then `GaveUp` with one warning log.
- Bounded: at most N fetches per pass (default 20), never more than one in flight per company; letters older than
  `LookbackDays` (default 10) are ignored. Feature 133 stays as the fast path; the reconciler only fills gaps, so a report
  the channel already delivered costs one cheap DB check.
- Metrics/logs: letters seen, fetched, waiting, given up, oldest waiting age.

### Part B — Publish time and correction on the stored report
- The reconciler records Codal publish time and correction flag per
  company/period in `MonthlyReportPublications`; Feature 175 reads it through its report reader port. No change to the
  NADPCO normalizer.

### Part C — Late-report rule in Feature 175 (owner decides, see §5)
- `MonthlyActivitySignalPolicy` gets a lateness input: `delay = EvaluatedAt − CodalPublishedAt` (unknown → treated as on
  time, i.e. today's behaviour).
- Recommended default: delay ≤ 24 h → normal message; 24 h < delay ≤ 7 days → message with a line
  «این گزارش {تاریخ انتشار} در کدال منتشر شده و با تأخیر به دست ما رسیده است.»; delay > 7 days → evaluated (keeps the
  market median complete) but not sent, no charge. Thresholds are settings.
- When the first version we store is a Codal correction, the message says «بر پایه‌ی اصلاحیه‌ی گزارش» so it matches what
  the user sees on Codal.

### Out of scope (to backlog)
- Why the 2026-11-28 channel posts failed (Feature 133 Failed rows keep no company); proposed: store company/period in
  the Failed ResponseJson for diagnosis.
- Some 1405-06 and 1405-07 rows of the same company share one RevisionFingerprint (e.g. بپیوند B0AE933E…); possibly the
  provider returned the same data for two months. Needs its own check.

## 4. Alternatives considered
1. **Turn on the existing spec 057 daily monthly refresh** (fix the marker): no new code, but every eligible company ×
   5 output types every day (thousands of vendor calls), still up to 24 h late, and still no publish time. Could be a
   stop-gap while A is built.
2. **Retry failed Feature 133 posts only**: does not help when the channel never posts a report.
3. **Only Part C with publish time from the channel post**: cheap, but reports we never get remain missing.

## 5. Open questions for the owner
1. Late-report rule: (a) label late messages and skip after 7 days (recommended), (b) label only, always send,
   (c) skip anything more than 24 h late.
2. Ship Part A+B+C together (recommended), or switch on the spec 057 daily refresh first as a stop-gap?
3. One-time catch-up after deploy for the current month (Aban 1405 letters on Codal that we never stored): fetch them
   with the late rule applied (recommended), or only from deploy time on?

## 6. Risks
- Codal list format change or blocking: the reconciler fails visibly (warning + metric) and Feature 133 keeps working.
- Symbol → company resolution misses (renamed symbols): status Unresolved, listed in logs; no guess.
- Extra NADPCO calls: bounded per pass and only for real gaps.
