# Feature 215 C3 validation — 2026-12-18

Base: develop 07e076bfae21ddd39cac7066af5d5ffdd7ca0417. Engine c3-daily-1. No algorithm, production settings or deployment changed. **Public rollout is not validated.**

## Reproduced checks

- 37 passing filtered Release unit cases in Structure215, Structure215Consumer, Structure215Validation and ChartBars215. No skips. Synthetic rows use deterministic daily prices, not real Tehran-market samples.
- 2 passing PostgreSQL 17 tests on a disposable local database for TechnicalStructure215 and ChartWallet215. These used existing Release binaries with unchanged C3 sources and tests against the selected branch. No skips.
- 19 passing controller and identity-key tests (ChartStructureAccess215). No skips. Simulated admin policy with a real controller, not an end-to-end authentication test.
- 80 passing frontend chart tests in nine suites. Chrome adapter smoke passed at 1366 and 390 CSS pixels. Used the isolated frontend dependency copy and real adapter with synthetic candles.
- Offline scoring tool compiled. Its synthetic self-test passed, including rejected hashes, calibration leakage, wrong boundary, wrong side, duplicates and early confirmation. No analyst quality score has been produced.

## Acceptance evidence and residual checks

| Criterion | Evidence | Still open |
|---|---|---|
| AC-01/02 | Marker-on image differs, removal restores baseline. UI tests and independent adapter outside paid activation. | Live refresh with blocked storage and cross-device WebView behavior. |
| AC-03 | 60 generated waves, each 100 sessions. All 6,000 prefixes reproduce the corresponding confirmed swings, shapes and event history. Existing two-anchor test passed. | Independent analyst confirmation dates. |
| AC-04 | 20 period/amplitude combinations per slope (-0.2, 0, +0.2). Verified slope, width, both sets of touches, monotonic controls and existing halt, plateau, missing OHLC, breakout and retest fixtures. | Natural market noise and quality review. |
| AC-05 | Concurrent publication, version matching and late adjustment history exercised with PostgreSQL. | Deliberate failure halfway through publication. |
| AC-06 | Independent rendering, shrinking selections and pixel-identical reset passed at both widths. Older-page slope test passed. | Authenticated pan/zoom and actual mobile clients. |
| AC-07 | All 18 combinations of chart audience, structure audience and admin status. Denied direct requests stop before billing. | Valid signed-in HTTP success paths and messenger audience. |
| AC-08 | Two-device reservation and settlement produced a single usage entry, balance 10 to 9 and zero remaining hold. Operation keys separate dates, users, tenants, symbols and retries. | Live Tehran midnight, unlimited accounts, empty/failure paths and messenger retries. |
| AC-09 | [Scoring protocol and runner](../../../tests/ChartStructureValidation/README.md) ready. | No independent frozen analyst labels. Precision and recall unknown for all three families. |
| AC-10 | Filtered consumer tests cover routing, distance, revision selection and flat OHLCV PNG. | End-to-end live comparisons and Telegram/Bale delivery. |

## Repeat

Run filtered Release tests using the repository PostgreSQL fixture with an isolated test server. Never supply production credentials.

```powershell
dotnet test tests/FinancialCopilot.UnitTests -c Release --filter "FullyQualifiedName~Structure215|FullyQualifiedName~ChartBars215"
dotnet test tests/FinancialCopilot.IntegrationTests -c Release --filter "FullyQualifiedName~ChartStructureAccess215|FullyQualifiedName~TechnicalStructure215|FullyQualifiedName~ChartWallet215"
Set-Location src/frontend
node node_modules/vitest/vitest.mjs run src/lib/chart src/components/chart --pool=threads --maxWorkers=1 --testTimeout=60000
node scripts/chart-structure-smoke.cjs
```

These focused results do not certify a full regression run. Keep quality approval and public activation separate from passing deterministic tests.
