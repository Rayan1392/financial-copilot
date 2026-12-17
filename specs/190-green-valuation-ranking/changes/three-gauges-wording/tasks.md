# Tasks: three-gauges wording + retired capabilities (BUG-170)

Status: Gate B: Approved by Kamran on 2026-12-17

## Feature Folder

`190-green-valuation-ranking/changes/three-gauges-wording`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] 190 is done (shipped v1.68.0+).

## Implementation Tasks

### 1. Retired capabilities out of the registry offer

- [x] `ConversationalCapabilityContracts`: `ps_gauge_visualization` `Enabled = false`. Deviation: `symbol_vs_industry_relative_valuation`
      stays enabled, because `EvaluateForV2` makes it available (peer comparison) under CyclicalWaves v2; filtering
      config-dependent unavailable capabilities out of the catalog is in `specs/backlog.md`.
- [x] `DeterministicCapabilityInterpreter`: already drops scores of disabled capabilities (`registry.Find(..).Enabled`), and the
      `hasGauge && hasPs` preference only reorders existing candidates, so no code change was needed.
- [x] `SemanticCapabilityDispatcher.Validate`: a disabled capability on a retired route still answers `capability_retired` (AC-6).
- [x] Tests/eval cases updated (`ConversationalCapabilityRegistryTests`, `SymbolTypoContract100Tests` covers enabled
      capabilities only, `SemanticDialogueGovernance` gauge-fa case removed, `SemanticDialogueDashboardEndpointTests`).

### 2. F190 wording

- [x] `GreenValuationRankingIntentRules`: show/introduce words and singular «سهمی/سهامی» count as a list request.

### 3. Docs

- [x] `specs/bugs.md` BUG-170 row; CHANGELOG [Unreleased] Fixed line (Persian).

## Tests

- [x] Unit: AC-1..AC-6 (rules, registry, deterministic interpreter, prompt allowed codes, retired safety net).

## Definition Of Done

- [ ] `dotnet test` (unit + architecture; integration as the cloud env allows) green outside `specs/test-baseline.md`.
