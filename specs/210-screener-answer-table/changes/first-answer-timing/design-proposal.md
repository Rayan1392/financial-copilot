# First-answer speed of filter answers: step timing, then daily cache

Status: Approved — Gate A and Gate B 2026-12-16 09:51 UTC (owner card «تأیید هر دو Gate»)
Owner choice 2026-12-16 09:37 UTC: "measure first, then cache".

## Why
The first answer to a filter question («سهم‌های با P/E زیر ۷ و P/S زیر ۱٫۱») is slow, while «۱۰ نماد بعدی» is fast.
The admin conversation log cannot tell where the time goes. The question and the answer are saved in one transaction,
so both carry the same time. These turns used no language model (no tokens, route `semantic:technical_screen`),
so the time is spent in routing and data reads.

## Part 1: step timing (this Gate)
- A small per-turn timer in the Application layer (`ITurnStageTimer`, scoped per request). Its stages:
  `gate` (fixed rules and routing), `billing_reserve`, `execute` (the capability), `persist` (saving the exchange),
  `total`. Inside the valuation and technical lists it adds `valuation_read`, `snapshots_read`, `names_read`
  and `sort`.
- The timings are written into the stored answer's usage (`Usage.StageTimings`, a list of name and milliseconds).
  This is a JSON field inside the existing message payload, so there is no migration. Older answers have no timings.
- The admin «لاگ گفتگوها» turn detail shows them as one compact line, for example
  «زمان: کل ۴٫۲ ث · مسیریابی ۰٫۳ · P/E و P/S ۰٫۹ · تکنیکال ۲٫۶ · ذخیره ۰٫۲».
  The list page gets a «زمان پاسخ» column.
- The same values go to the structured log line once per turn (no secrets, no question text).
- Not shown to users. Not used for billing.
- Cost: a few stopwatch calls. A failure to measure never fails the answer.

## Part 2: daily cache (separate Gate after the numbers)
Only once Part 1 shows where the time goes. The likely shape:
- The technical screen reads every instrument's daily snapshot and parses its full JSON payload (indicators, pivots,
  history) to use the summary gauge and the eligibility. A per-trading-date in-memory cache of the parsed set
  (or a slim projection: symbol, eligibility, summary) is rebuilt only when the newest snapshot date changes.
- The P/E and P/S gauge set changes only when gauges are fetched. A short cache (for example 10 minutes) keyed by the
  newest fetch time.
- The first question of the day still builds the cache; every later question skips it.
- Memory bound: one set per date (about 2,000 instruments), with old dates dropped.

## Open questions
- OQ-A: show the timing only to admins in the log (proposed), or also in the API diagnostics?
- OQ-B: keep timings on Telegram and API-client turns too (proposed: yes, same field).
