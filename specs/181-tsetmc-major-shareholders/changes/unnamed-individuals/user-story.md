# Change: Different «شخص حقیقی» holders are not merged into one (BUG-149)

## Feature Folder   `181-tsetmc-major-shareholders/changes/unnamed-individuals`
## Layers / Area    backend · frontend (keys only) · FinancialData
## Priority         P1
## Complexity       M
## Depends On       181-tsetmc-major-shareholders (history-backfill, partial-publication), 182-major-shareholders-answers, 184 green-valuation buyers
## References       `design-proposal.md` (this folder), `docs/tsetmc-webservice-datasource.md`, `specs/open-questions.md` OQ-328, `src/backend/FinancialCopilot.Domain/Financial/Shareholders/`

## Story

As a Sapio user reading the major-shareholders card, I want each natural person («شخص حقیقی») to be one row with their
own shares and changes, so that one person leaving the list is not shown as another person selling.

## Context

Owner report 2026-12-13: خزر showed «شخص حقیقی» 9.29% selling 167.54M shares against the list of 14 Azar, while TSETMC shows
that holder unchanged at 835,945,811 since 1405/08/17. TSETMC names every natural person «شخص حقیقی» with
`shareHolderID = 0`, and `ShareholderList.From` merged rows of one name key by summing (OQ-328). A second individual
(207.5M → 117.5M, then below 1%) was summed in. On 2026-12-13, 416 of 1,151 ordinary shares had two or more individuals.

## Scope

1. **Storage.** `ShareholderList.From` keeps every «شخص حقیقی» row as its own holding (named duplicates are still merged,
   OQ-328). Largest first; the fingerprint is the sorted «key|shares» lines (individuals give several lines).
2. **Upgrade in place.** When a new read equals the stored latest snapshot under the old merged rule (its legacy
   fingerprint equals the stored fingerprint) but not under the new one, the stored snapshot's holdings are rewritten with
   the separate rows, keeping its date; it is not stored as a new list and the outcome stays `Unchanged`.
3. **Matching.** `ShareholdingComparison.Compare` pairs named holders by key as today, and individuals of the two lists:
   first equal share counts, then the rest by nearest share count (minimum total difference); unpaired ones are
   `Entered` / `Left`. Each individual change carries a key unique in its list (`<key>#<n>`, n = rank among the current
   list's individuals; `<key>#p<n>` for one that left), and the card's holder row uses the same key.
4. **Readers.** Card builder, text composer, pictures, green-valuation buyers (Feature 184: one row per individual per
   share) and the frontend keys work with several «شخص حقیقی» rows; nothing groups them back by name key. The reverse
   question (holder → shares) keeps ignoring «شخص حقیقی».
5. **Repair of stored history.** A new admin repair `POST /api/v1/admin/tsetmc/shareholders/repair-individuals`
   `{dryRun}` (default true) queues a run that, for every stored snapshot holding a «شخص حقیقی» row, reads TSETMC's dated
   list of that snapshot's session and rewrites the snapshot's holdings in place with the separate rows, only when the
   per-key sums of the new rows equal the stored rows (else counted as `Mismatch`, not written). Dates, confirmed
   sessions and other snapshots stay as they are. Counts (snapshots checked, rewritten, mismatch, failed) are on the run.
   Same pacing, time limits and retries as the backfill; one run at a time (409 when another shareholder run is active).

## Out of Scope

- Finding days whose merged list did not change (one individual selling to another) and were therefore never stored.
- A holder identity from another source; matching named holders across name spellings.
- Changing OQ-328 for named holders.

## Acceptance Criteria

1. Given the خزر lists of 20261205 (A 835,945,811; B 197,537,674) and 20261213 (A 835,945,811; SFC مفید 103,864,193), the
   change set has A unchanged (not listed), B «خروج از فهرست», SFC «ورود به فهرست», and no «فروش».
2. Two individuals with equal counts in both lists are both unchanged; one with a changed count, when the other kept its
   count, is `Increased`/`Decreased` with the right delta.
3. Unequal numbers of individuals: equal counts first, nearest for the rest, extras entered/left.
4. A list with several «شخص حقیقی» rows is stored with one holding per row; named duplicates are still summed.
5. A read that equals the stored merged snapshot rewrites it in place (no new snapshot, outcome `Unchanged`).
6. The card shows one row per individual with unique keys; no React key warning; card and text agree.
7. Feature 184 shows one buyer row per individual per share, never a merged sum.
8. Repair dry-run writes nothing and reports counts; real run rewrites only snapshots whose per-key sums match; خزر's
   snapshot of 14 Azar holds two «شخص حقیقی» rows after it.
9. Build, unit and architecture tests green outside `specs/test-baseline.md`.

## Assumptions

- TSETMC keeps `shareHolderID = 0` for every row (checked on 1,151 shares, 2026-12-13).
- An individual who did not trade keeps the exact same share count between lists (true for all unchanged rows checked).
- The repair runs right after deploy, before the next 19:00 Tehran scheduled read; scope item 2 keeps the latest lists
  right even if it does not.
