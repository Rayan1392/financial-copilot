# Tasks: Different «شخص حقیقی» holders are not merged into one (BUG-149)

Status: Gate A: Approved by Kamran on 2026-12-13 (card, option A: fix + repair history) — Gate B: Approved by Kamran on 2026-12-13 (card «Approve plan»)

## Feature Folder

`181-tsetmc-major-shareholders/changes/unnamed-individuals`

## Implementation Tasks

- [x] Domain: `ShareholderList.From` keeps «شخص حقیقی» rows apart; `LegacyFingerprint` (merged rule) for the upgrade check; unit tests (AC 4).
- [x] Domain: `UnnamedIndividualMatcher` (equal counts, then nearest by minimum total difference, extras entered/left) used by `ShareholdingComparison.Compare`; unique keys `<key>#<n>` / `<key>#p<n>`; unit tests with the خزر lists (AC 1–3).
- [x] Domain: `ShareholdingStorageRule` gives an `UpgradeInPlace` action when legacy fingerprint = stored ≠ new; store writes holdings of the same snapshot (AC 5).
- [x] Application: card builder / text composer / pictures use the per-row keys; holder rows and change rows agree (AC 6).
- [x] Application/Infrastructure: Feature 184 buyers keep one row per individual per share (AC 7).
- [x] Frontend: no code change needed; the card joins holder rows and changes by key, and the keys now match per row (`major-shareholders-card.tsx` `changes.get(holder.key)`).
- [x] Repair: `repair-individuals` admin endpoint, run trigger, use case (dry-run, per-key sum check, Mismatch count), admin run details; unit + endpoint tests (AC 8).
- [x] Docs: `specs/bugs.md` BUG-149, OQ-328 note (individuals excluded), `docs/tsetmc-webservice-datasource.md` (shareHolderID 0), CHANGELOG [Unreleased] Fixed line.
- [x] Build, shareholder + green buyers + architecture tests green (unit 8,386 passed; 2 Feature141 in baseline, 2 TelegramAssistantResponseRenderer089 font env-only failures as on develop; architecture 64; 29 shareholder integration incl. PostgreSQL); PR 148 into develop.
- [x] Follow-up (owner, 2026-12-14, after the repair): when one card shows more than one «شخص حقیقی», name them «شخص حقیقی ۱»، «۲»… (current list by rank, one that left continues after them), the same in the holder list and every window (`MajorShareholdersCardBuilder.NumberIndividuals`, `HolderRowKeys.NumberedIndividual`); a single individual keeps the plain name; unit tests in `MajorShareholders182Tests`.

## Rollout (after release, owner's OK at each step)

1. Deploy, then before 19:00 Tehran: `POST repair-individuals {dryRun:true}` → counts to the owner.
2. Owner OK → `{dryRun:false}`; check خزر card shows no «فروش» and two individuals on 14 Azar.

## Definition of Done

Build green, tests green outside `specs/test-baseline.md`, AC 1–9 met, docs updated, no new warnings.
