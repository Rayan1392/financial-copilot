# C4.3 implementation evidence — 2026-12-19

Local branch codex/chart-c4-3-triangles based on 3838d7e7. Gates A and B approved. Public rollout remains blocked.

| Criteria | Local evidence | Outstanding checks |
| --- | --- | --- |
| AC01 | Three independent Compose switches, status and scan access. Isolated controller harness passed 18 audience cases. | Verify deployed configuration and disabled routes. |
| AC02–04 | 11 isolated domain cases with synthetic swings cover three classes, slope and contraction boundaries, rejection cases, prefix replay, both breakout directions, volume, retest, target and invalidation. | Test actual C3 swing extraction, both length limits, halt and warmup boundaries, expiry and long-series timing. |
| AC05 | Uses closed adjusted series and revision checks. | Run daily, weekly and Shamsi monthly integration fixtures for Close and Last, including gaps and incomplete periods. |
| AC06 | Shared operation key identity passed in isolation. | Verify PostgreSQL concurrency across detectors, retries, successful empty scans and no debit for rejected or insufficient series. |
| AC07–08 | Shared panel and native overlay implemented. Independent Node assertions passed for lifecycle filters, coordinate mapping, missing dates and clipping. | Run Vitest, typecheck, production builds and chart regressions. Inspect desktop, mobile and authenticated Telegram and Bale mini apps for contrast, crowding, historical paging, stale responses and viewport restoration. |
| AC09 | Synthetic examples only. No analyst-labelled holdout available for this run. | Reserve unseen examples per class and hard negatives. Report precision, recall and detection lag per class, with post-breakout outcomes separately. Obtain owner review. |

Full MSBuild, TypeScript and browser verification blocked by automated review of telemetry connections. Isolated checks do not establish end-to-end readiness.

## Rollout and rollback

Keep the chart and structure audience restrictions in effect. The API reads these independent Compose defaults.

```dotenv
TECHNICAL_CHART_ASCENDING_TRIANGLE_ENABLED=false
TECHNICAL_CHART_DESCENDING_TRIANGLE_ENABLED=false
TECHNICAL_CHART_SYMMETRICAL_TRIANGLE_ENABLED=false
```

After evidence and owner review, enable only the approved classes and recreate the API with the updated environment. To roll back, set affected switches to false, recreate the API and verify status and scan rejection for disabled classes. No database migration or changes to double-pattern flags are required.
