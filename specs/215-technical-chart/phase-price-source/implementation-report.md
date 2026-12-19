# Historical price source — verification, 2026-12-19

Base e7b3cc87, branch codex/chart-price-source. Both gates approved by Kamran. Scope excludes live candles, deployment and backfill.

| Criteria | Implementation and evidence |
| --- | --- |
| AC01–03 | ChartBars215Tests exercises both adjustments, both sources, daily, weekly and Shamsi monthly pages, correction versions, null and nonpositive Last, missing constituents and final-session fallback. TechnicalSeries.Group already preserved Basis. |
| AC04 | Browser server functions forward priceSource to all four endpoints. Late initial responses are ignored, paging checks revision. Tests cover a delayed Close reply after Last and backward paging. The input cache remains source-neutral. |
| AC05–06 | C3 uses the published revision for Close and computes Last from adjusted history on explicit request. C4 excludes incomplete groups as before. Conservatively block Last analysis for any gap in the input series used by the detector. Tests cover stale requests and no charge on missing data in all three paths. The shared daily key is unchanged. No new paid call on switching. Real concurrent cross-source scans were not load-tested. |
| AC07 | Browser-local account preference, separate correction maps for a shared drawing session and preserved layout context. Tests cover drawing retention, account isolation and stale replies. Chrome fixture checked date, horizontal offset and spacing after a zoom and switch in both resolutions. |
| AC08 | No schema, new refresh timer, live candle or provider changes. Other chart users default to Close. |

## Validation scope

- .NET 10 build and 56 focused unit tests passed. 30 integration tests passed with isolated PostgreSQL 17 on loopback, including shared wallet, access, layout and structure tests. Initial database skips were resolved by keeping the test server alive for the test process.
- Used a separate frontend working copy with local dependencies. Chrome exercised the desktop and mobile routes at 1280 and 390 px with mocked auth, router and API. Verified price changes, warning, persistence and switch back. Separate real KLineChart adapter smoke checked viewport restoration. No real user tokens or paid calls.
- Open evidence: no production coverage statistics for Last or RawLast and no signed-in Telegram/Bale session. Verify actual symbol coverage, adjusted joins and both messenger clients before claiming production validation.
- Vite client and SSR built. Final targeted Vitest run passed 112 tests across 14 files with a 25 second timeout after a 5 second bundle guard timeout during concurrent builds. TypeScript still reports the same 39 diagnostics as the saved C4.2 baseline, byte-for-byte identical. Final route checks and tests include the follow-up paging notice and stale layer changes.
