# User Story: Read the dated major-shareholders list and store it under its trading session

## Feature Folder

`181-tsetmc-major-shareholders/changes/dated-daily-read`

## Layers / Area

Layers: backend | database | frontend
Area: FinancialData

## Priority

P1

## Complexity

M

## Depends On

181-tsetmc-major-shareholders (schedule-retry, latest-session-date)

## References

- `specs/181-tsetmc-major-shareholders/changes/dated-daily-read/design-proposal.md` (approved at Gate A and B on 2026-12-05)
- `docs/tsetmc-webservice-datasource.md` → «Major shareholders»
- Code: `MajorShareholdersSyncUseCase`, `ShareholderWorkerCycle`, `IShareholderDatedListSource`, `EfCoreShareholderSyncRunStore`,
  `EfCoreShareholderStores`, admin page `major-shareholders-page.tsx`

## Story

As the owner, I want the daily major-shareholders run to store the list TSETMC published for the new session, dated by that
session, so that a change from an earlier session is never shown again as the new session's change (خزامیا, 1405/09/14).

## Scope

- An all-symbols run with a publication reads `Shareholder/{insCode}/{PublishedFor}` and uses only rows dated `PublishedFor`.
- A share without such a list is «منتظر انتشار» (Waiting): not stored, not confirmed, counted on the run.
- Follow-ups of the evening re-read only the waiting shares while the last run has any; a run with none stops them.
- Lists of a run with a publication are stored under `AfterSession`.

## Out of scope

- Repair button (replaced by one manual all-symbols run), gap backfill of missed sessions.

## Acceptance Criteria

- AC-01: A run with a publication reads the dated service for `PublishedFor`; a share whose list for that date is missing is
  counted Waiting and gets no snapshot and no confirmation.
- AC-02: A dated answer with no list at all is an Empty read, not Waiting.
- AC-03: While the evening's last completed run has Waiting > 0 and the publication is unchanged, each follow-up re-reads only
  the shares not held through the session; once no share waits, follow-ups stop until the next slot; they end at 24:00.
- AC-04: Lists of a run with a publication are stored under its `AfterSession`, whatever the Tehran day of the read.
- AC-05: The run table stores `Waiting`; the admin API returns it and the page shows «منتظر انتشار N» when N > 0.

## Assumptions

- A halted share stays Waiting until the last follow-up; its last list stays as it is (not confirmed for that session).
