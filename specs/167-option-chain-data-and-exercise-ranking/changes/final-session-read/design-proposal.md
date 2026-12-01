# Final read of the session: prices, indices and option order book

Status: Gate A: Approved by the owner on 2026-12-01 («با همه پیشنهادات موافقم»; OQ-271 to OQ-273 = agent's proposals)

## Feature Folder   `167-option-chain-data-and-exercise-ranking/changes/final-session-read`
## Layers / Area    backend (worker) · FinancialData
## Priority         P2
## Complexity       S
## Depends On       054, 167 (released); read by 168, 170–172, 174
## References       BUG-079, BUG-058, BUG-073, OQ-245, 174 `design-proposal.md` D3, 159 `changes/equilibrium-intraday-price`

## Request

Owner, 2026-12-01, after the comparison card of وبملت differed from the source's page: «برای BUG-079 هم طرح جدا بنویس».

## 1. Findings

1. `TsetmcPollingWorker` reads trades, indices and the option book while `time <= 12:30:00`, each at least 60 seconds after its last read
   and on a 30-second tick. The last read is usually 0 to 90 seconds before the close; nothing reads the close itself.
2. Prices: the daily row of 17:00 (Wednesday 20:00) is stored, but `UpsertLatestQuote` does not let a daily row replace an
   intraday quote. This is deliberate and commented. So `LatestMarketQuotes` keeps the last intraday read until the next session.
3. Book: there is no other reader. The 172 snapshot and the 174 end-of-day judgement use the last read as "the last book of the session".
4. **Source, 2026-12-01 about 16:55, public site.** وبملت, اهرم and شستا have their last trade at 12:30:00 and their market record at
   12:30:02. Of 692 traded options 36 carry a time after 12:30:00 and 9 one after 12:31. The trades of those 9 that were
   looked at are all marked `canceled = 1`: cancelled trades, recorded between 12:35 and 16:52. The same holds for the ordinary
   shares looked at (فولاد، فزر، کچاد، پارسان). The site's book at 16:45 was still the book of the close.
5. Two groups trade later: symbols ending in 3 (12:45 to 13:00 in the sample) and commodity-exchange funds (عیار until the evening). The
   latter are flow 7, which intraday polling (flows 0–5) does not read; they are not part of this change.
6. The practice cannot judge in the session with a later read: `PracticeCalendar.IsInSession` ends at 12:30, and the check is called by
   the worker, not by the sync.
7. Not proven: that the owner's card was asked after the close. The measured difference (1,734 against 1,731) fits finding 1.

## 2. Proposed design

### D1. One more read after the close

On Saturday to Wednesday, from 12:35 Tehran (`TsetmcPolling:FinalReadTehran`), the worker reads intraday trades, intraday indices and,
when its switch is on, the option order book once. The existing sync methods are used; the practice session check is **not** called.

- Bounded: until 13:00; at most three attempts per dataset, 60 seconds apart; only the datasets that failed are repeated. After that a
  warning is logged and the day keeps what it has.
- State is in memory. A restart inside the window repeats the read, which writes the same rows. A restart after 13:00 does not read.
- A start-up value before 12:31 or after 12:59 is refused by options validation, so it can neither meet the session nor leave the window.
- Log: one line per dataset with attempt, rows and duration; one warning when the day is left without a final read.

### D2. The book cannot be erased after the close

The book sync removes stored levels that the provider no longer reports. After the close the provider may clear its book, which would
delete the whole day. The final read therefore refuses an answer with levels for fewer than half of the contracts that have stored levels
(nothing written, counted as a failed attempt). The reads in the session do not change.

### D3. Effects on readers

| Reader | Effect |
|---|---|
| 168 comparison, 170/171, market pages | after about 12:36 the price and book of the close; "time of the book" says 12:35 |
| 172 snapshot | the row of the day carries the closing book |
| 174 end-of-day judgement | judges against the closing book, as its rule says. Orders checked in the session are unaffected |
| 159 price before 19:00 | the last trade instead of one up to 90 seconds older |
| Alerts and insights | one more evaluation on the closing price, as after any poll; their own cooldowns apply |

### D4. What stays

The daily row still never replaces an intraday quote. Cancelled trades after 12:35 change neither the stored price nor the traded volume
until the daily row; that row is read by those who read daily rows, not by `LatestMarketQuotes`.

## 3. Out of scope

Intraday reading of commodity-exchange funds, the hours of symbols ending in 3, BUG-073, changes of the quote precedence, backfill of past days.

## 4. Alternatives considered

- **Extending the window to 12:31.** Same load, but the practice check and every reader would run on books after the close, and a
  failed last read still has no second attempt.
- **Letting the daily row win for the same date.** Changes the source label of every quote after 17:00 (`IntradayToday` becomes
  `LatestDailyFallback`), leaves 12:30–17:00 unsolved and does nothing for the book.
- **A second read at 17:00** to catch cancelled trades: every quote would look 17:00 fresh and start alerts and insights in the
  evening. Not proposed.

## 5. Risks

| Risk | Mitigation |
|---|---|
| The provider changes or clears its book before 12:35 | D2; AC-06 looks at the first days |
| Practice outcomes of the ten-day check (174 AC-14) move | announced here; the rule is the same, only the input is the closing book. Days before and after the release are not mixed in the judgement |
| Load | three more calls a day, up to nine |
| An official holiday | like every poll of that day: the provider's old rows are written again; freshness rules compare trading dates |

## 6. Acceptance criteria (draft)

- AC-01: one read per dataset at 12:35, none before, none for a dataset that succeeded, none on Thursday and Friday.
- AC-02: a failing dataset is tried at most three times, not after 13:00, and does not stop the others; a warning follows.
- AC-03: no practice session check is called; a pending order is judged by the end-of-day run against the closing book.
- AC-04: an empty or half-empty book answer writes and removes nothing.
- AC-05: with the switch off the worker behaves as today; a wrong time refuses to start.
- AC-06 (owner, production): on three days the comparison after 12:40 equals the source for five contracts (price, level 1).

## 7. Questions for the owner

| ID | Question | Agent's proposal |
|---|---|---|
| OQ-271 | Market fact: do ordinary shares and all options end at 12:30, and are the later records only cancelled trades, as the sample shows? | Yes to both; read at 12:35 |
| OQ-272 | Switch `TsetmcPolling:FinalReadEnabled` on or off by default? | On: it is a defect fix with three calls a day; the switch is there to stop it |
| OQ-273 | Release before or after the ten-day check of the practice (174 AC-14) ends? | Before: otherwise the ten days test a book that is about to change |

## 8. Delivery after Gate A

Worker and options → book guard → tests (worker with a fake clock, sync service, PostgreSQL) → docs, `CHANGELOG` (`Fixed`). No migration,
frontend, prompt or API change.
