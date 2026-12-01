# User Story: Final read of the session

## Feature Folder

`167-option-chain-data-and-exercise-ranking/changes/final-session-read`

## Layers / Area

Layers: backend (worker)
Area: FinancialData

## Priority

P2

## Complexity

S

## Depends On

054-stockmarketdb-to-tsetmc-direct-feed-migration, 167-option-chain-data-and-exercise-ranking (released)

## References

- `design-proposal.md` in this folder (approved at Gate A, OQ-271 to OQ-273); BUG-079
- 174 `design-proposal.md` D3; `docs/option-practice.md`
- Code: `TsetmcPollingWorker.cs`, `IOptionMarketSyncService`, `TsetmcOptionFeedSyncService.cs`, `OptionPractice174WorkerTests.cs`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a user who looks at prices and options after the market has closed,
I want the closing price and order book to be stored,
so that what I see agrees with the exchange's site.

## Business Context

Polling ends at 12:30:00 and nothing reads the close, so prices and books stay up to one interval older until the next session (BUG-079).

## Scope

One bounded read after the close of intraday trades, intraday indices and the option order book; a guard against an emptied book.

## Out Of Scope

Design sections 3 and D4.

## Functional Requirements

1. Saturday to Wednesday, from `TsetmcPolling:FinalReadTehran` (default 12:35) until 13:00 Tehran, each of the three datasets is read until it
   succeeded once that day, at most three attempts, at least 60 seconds apart. The book only with `OptionOrderBookEnabled`.
2. A dataset whose sync is not operational is not attempted and gives no warning.
3. `FinalReadEnabled` defaults to true (OQ-272). `FinalReadTehran` outside 12:31 to 12:59 fails options validation at startup.
4. The practice session check is not called after a final read.
5. The final book read writes and removes nothing when the valid answer has levels for fewer than half of the contracts that have stored
   levels; it counts as a failed attempt. With no stored levels the guard does not apply. Session reads are unchanged.
6. A failing dataset does not stop the others or the end-of-day block. At 13:00, or after the third attempt, one warning names the
   dataset that has no final read.
7. One information line per attempt: dataset, attempt, duration.

## Data / Schema

None.

## API (if any)

None.

## AI Query Path (if any)

None.

## UI (if any)

None.

## Non-Functional Requirements

No new wait without a limit: the existing client timeouts apply. State is in memory; a repeated read is idempotent.

## Acceptance Criteria

- [ ] AC-01: one read per dataset at 12:35; none at 12:34; none again after success; none on Thursday and Friday; again the next day.
- [ ] AC-02: a failing dataset is attempted three times at most, 60 seconds apart, not after 13:00; the others are read; one warning.
- [ ] AC-03: no practice session check follows; the session check during the session is unchanged.
- [ ] AC-04: a refused book answer changes no row and no watermark.
- [ ] AC-05: switched off, the worker calls what it calls today; a wrong time refuses to start.
- [ ] AC-06: after a final read the latest quote and the book are those of that read, and the daily row still does not replace the quote.
- [ ] AC-07 (owner, production): on three days after 12:40 the comparison equals the source for five contracts (price, level 1).

## Assumptions

- Ordinary shares and all options end at 12:30; later records are cancelled trades (OQ-271, agreed by the owner on 2026-12-01).
- The provider keeps the closing book until at least 13:00: on 2026-12-01 the public site still had it at 16:45.
