# Feature 178 — test baseline before the change (task 0.1)

Date: 2026-12-02. Tree: `develop` at `3d363327`, plus another session's uncommitted work (option practice,
option answer refresh, and routing test repairs under BUG-001 in the same orchestration files).

## The five classes of AC-11, before any Feature 178 code

Command:

```
dotnet test tests/FinancialCopilot.UnitTests -c Release --filter "FullyQualifiedName~CanonicalQueryEntityResolverTests|FullyQualifiedName~Feature128SemanticRoutingTests|FullyQualifiedName~Feature150SharedChatRoutingTests|FullyQualifiedName~MonthlyProductTrendRoutingGateTests|FullyQualifiedName~CapabilityGuidanceServiceTests"
```

Result: 120 total, 116 passed, 4 failed. The four were rows of `specs/test-baseline.md` at that moment:

| Test class | Test method |
|---|---|
| `Feature128SemanticRoutingTests` | `DefaultRoutingMode_IsSafeShadowAndRollbackIsLegacyOnly` |
| `Feature128SemanticRoutingTests` | `DeterministicCandidateWinsTieOverModelConfidence` |
| `Feature128SemanticRoutingTests` | `ProductMentionVetoesCompanyWideMixEvenWhenModelConfidenceIsHigher` |
| `Feature150SharedChatRoutingTests` | `NetProfitMetricWords_AreNotExtractedAsCompanyEntities` |

The other session repaired these four during the same day (its edit of `specs/test-baseline.md` removes them);
the later runs in `ImplementationReport.md` show them passing. They were not changed by Feature 178.

## Not captured

Integration tests have no recorded baseline (`specs/test-baseline.md`: "Integration tests are not in this
baseline yet"). The tree could not be returned to its state before Feature 178 without disturbing the other
session's uncommitted files, so there is no before/after pair for the integration suite; see
`ImplementationReport.md` for how its failures were attributed.
