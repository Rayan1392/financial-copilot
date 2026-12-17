# Tasks: three-gauges wording + retired capabilities (BUG-170)

Status: Gate A: Approved by Kamran on 2026-12-17 — plan proposed, Gate B not approved

## Feature Folder

`190-green-valuation-ranking/changes/three-gauges-wording`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [x] 190 is done (shipped v1.68.0+).

## Implementation Tasks

### 1. Retired capabilities out of the registry offer

- [ ] `ConversationalCapabilityContracts`: `ps_gauge_visualization` and `symbol_vs_industry_relative_valuation` definitions
      `Enabled = false`, with a comment tying them to `ChatCapabilityAvailability.RetiredRoutes`.
- [ ] `DeterministicCapabilityInterpreter`: the «گیج» keyword score, its P/S boost and `CapabilityInterpretationGovernance`'s
      `hasGauge && hasPs` preference only when the capability is enabled in the registry.
- [ ] Update tests/eval cases that expect the retired code (`ConversationalCapabilityRegistryTests`,
      `SymbolTypoContract100Tests`, `SemanticDialogueGovernance` gauge-fa case, guidance tests).

### 2. F190 wording

- [ ] `GreenValuationRankingIntentRules`: show/introduce words and singular «سهمی/سهامی» count as a list request.

### 3. Docs

- [ ] `specs/bugs.md` BUG-170 row; CHANGELOG [Unreleased] Fixed line (Persian).

## Tests

- [ ] Unit: AC-1..AC-6 (rules, registry, deterministic interpreter, prompt allowed codes, retired safety net).

## Definition Of Done

- [ ] `dotnet test` (unit + architecture; integration as the cloud env allows) green outside `specs/test-baseline.md`.
