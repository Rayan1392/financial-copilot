# Tasks: Different «شخص حقیقی» holders are not merged into one (BUG-149)

Status: Gate A: Approved by Kamran on 2026-12-13 (card, option A: fix + repair history) — Gate B: Pending

## Feature Folder

`181-tsetmc-major-shareholders/changes/unnamed-individuals`

## Implementation Tasks

- [ ] Domain: `ShareholderList.From` keeps «شخص حقیقی» rows apart; `LegacyFingerprint` (merged rule) for the upgrade check; unit tests (AC 4).
- [ ] Domain: `UnnamedIndividualMatcher` (equal counts, then nearest by minimum total difference, extras entered/left) used by `ShareholdingComparison.Compare`; unique keys `<key>#<n>` / `<key>#p<n>`; unit tests with the خزر lists (AC 1–3).
- [ ] Domain: `ShareholdingStorageRule` gives an `UpgradeInPlace` action when legacy fingerprint = stored ≠ new; store writes holdings of the same snapshot (AC 5).
- [ ] Application: card builder / text composer / pictures use the per-row keys; holder rows and change rows agree (AC 6).
- [ ] Application/Infrastructure: Feature 184 buyers keep one row per individual per share (AC 7).
- [ ] Frontend: card, poster and pictures render several «شخص حقیقی» rows (keys unique), check on phone and desktop width.
- [ ] Repair: `repair-individuals` admin endpoint, run trigger, use case (dry-run, per-key sum check, Mismatch count), admin run details; unit + endpoint tests (AC 8).
- [ ] Docs: `specs/bugs.md` BUG-149, OQ-328 note (individuals excluded), `docs/tsetmc-webservice-datasource.md` (shareHolderID 0), CHANGELOG [Unreleased] Fixed line.
- [ ] Build, shareholder + green buyers + architecture tests green; PR into develop.

## Rollout (after release, owner's OK at each step)

1. Deploy, then before 19:00 Tehran: `POST repair-individuals {dryRun:true}` → counts to the owner.
2. Owner OK → `{dryRun:false}`; check خزر card shows no «فروش» and two individuals on 14 Azar.

## Definition of Done

Build green, tests green outside `specs/test-baseline.md`, AC 1–9 met, docs updated, no new warnings.
