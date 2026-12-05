# Design proposal: daily shareholder run stores a stale TSETMC list (BUG, خزامیا 1405/09/14)

Status: **Approved** — Gate A and Gate B by Kamran on 2026-12-05 (decision card in the project thread). Addendum the same evening: store under the session the list follows (owner asked how to record the real trading date for late lists).
Change folder (after approval): `specs/181-tsetmc-major-shareholders/changes/dated-daily-read/`
Layers / Area: backend · FinancialData
Reported by: Kamran, 2026-12-05 23:28 Tehran

## What happened (verified 2026-12-05 ~23:35 Tehran)

| Source | BFM امیدلوتوس پارسیان in خزامیا (2589887561569709) |
|---|---|
| TSETMC dated list `dEven 20261205` (after Wednesday 09/12 session) | 1,159,338,155 (1.262%), change −43,384,000 |
| TSETMC dated list `dEven 20261206` (after Saturday 09/14 session) | **1,115,581,377 (1.214%), change −43,756,778** |
| TSETMC `GetInstrumentShareHolderLast` at 23:35 | 1,115,581,377 (now updated) |
| TSETMC website at 23:27 (owner's screenshot) | 1,159,338,155, −43,384,000 (still the old list) |
| **Sapio stored after the 23:00 run** | **1,159,338,155 — "after session 09/14, unchanged since 09/11"** |

Cause: the publication check reads the **dated** endpoint of three probe shares (فولاد، فملی، شستا) and saw the
2026-12-06 list at 23:00. The run itself then reads every share with the **"Last"** endpoint
(`Shareholder/GetInstrumentShareHolderLast/{code}`), which TSETMC updates later and not for all shares at once. For
خزامیا it still returned Wednesday's list, so Sapio recorded "unchanged" and **confirmed the old list as held through
session 09/14** (change 181 «latest-session-date»). TSETMC's own page showed the same stale list at 23:27, which is why
the owner saw "the same change as yesterday".

How many of the 3,722 shares were read stale is unknown from outside the database; the run reported 1,317 changed, so
at least those got the new list.

## Proposed fix

1. **Daily runs read the dated endpoint, not "Last".** A scheduled or manual all-symbols run that has a publication
   (`PublishedFor`, e.g. 2026-12-06) reads `Shareholder/{code}/{PublishedFor:yyyyMMdd}` and uses only the rows dated
   `PublishedFor`. Same number of requests as today (one per share). The single-symbol read keeps "Last".
2. **A share with no list dated `PublishedFor` is not stored and not confirmed.** It is counted as «منتظر انتشار»
   (new count) instead of «بدون تغییر». Its old list is no longer stamped as held through the new session.
3. **Follow-ups finish the waiting shares.** While a run of the evening has waiting shares, the next follow-up (30-min
   rule from v1.60.0) reads only those shares again, until 24:00. A run with no waiting shares stops the follow-ups as
   today.
4. **Repair of 1405/09/14.** A one-off admin action «بازخوانی فهرست جلسه» re-reads every share with the dated endpoint for
   2026-12-06 and replaces the 09/14 snapshot where it differs (existing same-day replace rule). Run once after deploy.

## Open question for the owner

- A share that was halted (no trade) may never get a list dated `PublishedFor`. Proposal: after 24:00 its last list
  simply stays as it is (not confirmed for that session); no error.

## Out of scope

- Gap backfill of a session missed entirely (backlog item from «schedule-retry»).

## Plan outline (Gate B detail after Gate A)

Domain: none beyond a «waiting» read outcome. Application: `RunAllAsync` takes the publication date and uses
`GetDatedListsAsync`; new outcome/count; follow-up selects waiting shares. Infrastructure: run-store count column
(migration). Admin page: «منتظر انتشار» column + repair button. Tests for خزامیا-style stale reads, halted share,
follow-up of waiting shares.

## Deviations at implementation (reported to the owner)

- No repair button (item 4). After deploy, one manual «دریافت برای همه نمادها» does the repair: it checks the publication
  (list dated 2026-12-06 after session 1405/09/14), reads the dated lists and replaces the 09/14 snapshot where it differs.
- Addendum (owner, 2026-12-05 23:30): a run with a publication stores its lists under `AfterSession` (the session they
  follow), not under the Tehran day of the read, so a list read after midnight or Wednesday's list read on Thursday/Friday
  keeps its trading date. Runs without a publication (single symbol, a manual run whose check failed) keep the read day.
