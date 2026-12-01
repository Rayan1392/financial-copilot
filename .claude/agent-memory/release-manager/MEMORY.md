# release-manager memory

Release log and open items. Policy: `docs/release/release-process.md`. Source of truth: `CHANGELOG.md`.
Older detail and the full version table: `release-history.md` (same folder).

## Release 1.45.0

- Released on 2026-12-01 (MINOR: two Added items, one Fixed item). Option practice with virtual money (Feature 174)
  opens to every signed-in user: the owner keeps the three `OPTION_PRACTICE_*` keys on. Monthly production and sales
  alerts (Feature 175) shipped off; its line says so. Subscription-ended message without the free-credit promise, with
  a link to the plans (BUG-076, 139 change `replace-free-credit-cooldown-promise`).
- Migrations, both additive, both acknowledged by the owner before the tag; the deploy took no backup:
  `20261201075935_Feature174OptionPractice` (seven tables, own context) and
  `20261201100521_Feature175MonthlyActivityAlerts` (four tables). No Telegram gateway change. New `.env` keys, default
  false: `OPTION_PRACTICE_ENABLED`, `OPTION_PRACTICE_END_OF_DAY_ENABLED`, `OPTION_PRACTICE_SESSION_FILL_ENABLED`,
  `MONTHLY_ACTIVITY_ALERTS_ENABLED`, `MONTHLY_ACTIVITY_ALERTS_DELIVERY_ENABLED` (and optional `..._APP_URL`).
- Release commit `5b4a13f9`; prod merge `7a652bb3`; annotated tag `v1.45.0`. Deploy run 46637447481 succeeded in
  11m54s (api, worker and frontend image `7a652bb`); api Healthy; `/releases` lists 1.45.0 first; `/option-practice`
  answers 200 and its API 401 without a sign-in.
- Open: 174 AC-14 (ten trading days), AC-12 (real phone and screen reader), second coverage query; 175 AC-20, production
  backtest, HTTP and concurrency tests. `MONTHLY_ACTIVITY_ALERTS_*` stay off until the owner's checks. The local full
  integration suite was not run on the combined commit.

## Release 1.44.1

- Released on 2026-12-01 (PATCH: one Fixed item, BUG-070 hotfix `04603f1a`): a theoretical option value below 1 rial
  (OQ-240) is no longer used as a price, so the daily option analytics snapshot and contract analysis do not overflow.
  Feature 172 change `fix-near-zero-theoretical-price-overflow`.
- No migration. No Telegram gateway change. No new `.env` key.
- Release commit `4c30133f`; prod merge `c9fdb348` (built with merge-tree/commit-tree); annotated tag `v1.44.1` (tag
  object `fbcfe20a`). Release check and release-note tests 12/12 passed. Deploy run 46571319723 succeeded in 9m35s;
  API `/health` returned `Healthy`; `/releases` lists 1.44.1 first.
- Open: AC-05 of that change (owner reruns the snapshot POST and asks the اخابر screen).

## Release 1.44.0

- Released on 2026-11-30 (MINOR: four Added items). Live at once: options learning guide (Feature 173), exercise and
  settlement wording (OQ-237), previous-year bars of the sales chart (BUG-060). Shipped off, but announced at the
  owner's request: option screens and IV history (Feature 172) and the production and sales quantity chart (077
  change `production-sales-quantity-chart`); their lines say they become active gradually or need 60 days of data.
- Migration `20261129205003_Feature172OptionDailyAnalytics` (new table `OptionDailyAnalytics`, additive); the owner
  acknowledged it before the tag; the deploy took no backup. No Telegram gateway change. New optional `.env` keys:
  `TSETMC_OPTION_ANALYTICS_SNAPSHOT_ENABLED`, `OPTION_ANALYTICS_SCREEN_ENABLED`, `PRODUCTION_SALES_TREND_ENABLED`
  (default false), `OPTION_GUIDE_URL` (default empty).
- Release commit `c332442d`; prod merge `c01f5e73`; annotated tag `v1.44.0`. Release check and release-note tests 12/12
  passed. Deploy run 46500396319 succeeded in about 14m15s; api Healthy; `/releases` lists 1.44.0 first;
  `/options-guide` opens.
- Open: 172 task 2.7 (production backfill dry run), AC-13 and its two switches; 077 change AC-13 (real device; its
  switch is on and AC-16 confirmed by the owner on 2026-11-30); `OPTION_GUIDE_URL` for the Telegram line; BUG-067; a tracked tool settings file on develop
  (`.deepcode/settings.json`, since 2026-06-09, not on prod) needs its credential revoked.

## Release 1.43.0

- Released on 2026-11-29 (MINOR: six Added items). The owner chose to announce the option features with this release
  and turn their switches on in the server `.env` right after the deploy: option comparison answers, starter card and
  symbol-menu item (Features 167/168), contract analysis and volatility (170), P&L scenarios (171) with change
  `scenario-direct-answer-and-feasibility` (`3a8f1c00`; `OptionAnalytics` payload now version 3).
- No migration. No Telegram gateway change. No new `.env` key.
- Release commit `be2c05d1`; prod merge `a4a81e19`; annotated tag `v1.43.0`. Release check and release-note tests
  passed. Deploy run 46287136011 succeeded in about 12 minutes; `/releases` lists 1.43.0 first.
- Open: the owner turns the switches on (order: TSETMC option contracts, order book, AdjPrice, instrument state →
  `OPTION_ANSWERS_ENABLED`, starter card → after one session of state data, the three `OPTION_ANALYTICS_*`); until
  then the 1.43.0 lines describe features that are still off. Owner checks: 167 AC-13, 168 AC-23, 170 AC-12,
  171 AC-11, change AC-12. TSETMC host 403 on one of two addresses still unverified from production.

## Release 1.42.1

- Released on 2026-11-29 (PATCH: one small Changed item). Feature 171 (option scenario P&L grid, `7a3367a2`)
  shipped dark: switch `OPTION_ANALYTICS_SCENARIO_ENABLED` default false; the Changed line says nothing changes in
  the app yet. The `OptionAnalytics` answer payload is now version 2 (Feature 170 answers too).
- No migration. No Telegram gateway change. One new optional `.env` key (default false).
- Release commit `b4503e49`; prod merge `d931afdf`; annotated tag `v1.42.1`. Release check and release-note tests
  passed. Deploy run 46264714631 succeeded in about 14m20s;
  `/releases` lists 1.42.1 first.
- Open: Feature 171 AC-11 (owner's production check after the switch is on) and its CHANGELOG line (171 task 6.4);
  Feature 170 rollout still open (instrument-state sync, then its two switches).

## Release 1.42.0

- Released on 2026-11-29 (MINOR: one Added item). Login-page live-session banner (`0d202bd9`, another session's
  work); Changed line for the option comparison label «اهرم» → «اهرم ساده» (option answers are still off on
  production). Feature 170 (option contract analytics and volatility, `0ce2e998`) shipped dark: switches
  `OPTION_ANALYTICS_CONTRACT_ANALYSIS_ENABLED` and `OPTION_ANALYTICS_VOLATILITY_ENABLED` default false, no
  CHANGELOG line until one is turned on (170 task 6.4).
- No migration. No Telegram gateway change. Two new optional `.env` keys (both default false).
- Release commit `3aeac353`; prod merge `fb90a4b4`; annotated tag `v1.42.0` (tag object `f5a93c37`). Release
  check and release-note tests 12/12 passed. Deploy run 46248101238 succeeded in about 13m; `/health` returned
  `Healthy`; `/releases` lists 1.42.0 first.
- Open: Feature 170 rollout (instrument-state sync for one session, then the two switches) and AC-12 (owner).

## Release 1.41.6

- Released on 2026-11-29 (PATCH: one Fixed item). BUG-058: the TSETMC daily trades and daily index syncs refetch
  the latest three stored trading dates (`TsetmcWebService:DailyRefetchTradingDays`, default 3), so a day stored
  incompletely (2026-11-28 for part of the market) is completed by the next run (`2dfc1da6`).
- No migration. No Telegram gateway change. No new required `.env` key.
- Release commit `8c68f056`; prod merge `51f7f754`; annotated tag `v1.41.6`. Release check and release-note tests
  12/12 passed. Deploy run 46235716471 succeeded in about 12m30s;
  `/health` returned `Healthy`; `/releases` lists 1.41.6 first.
- Open: owner runs `POST /api/v1/admin/tsetmc/dailytrades/sync` (or waits for the 17:00 run) and checks the Feature
  169 coverage: the 13 underlyings should show `lastTradingDate` 2026-11-28 or later.

## Release 1.41.5

- Released on 2026-11-29 (PATCH: one honest Changed line, same reason as 1.41.4). Feature 169 stage 2 shipped
  dark (`44a91950`): AdjPrice event evaluation (H3 rule) after each sync and on the admin evaluate endpoint,
  shared adjusted-price service, 168 HV on adjusted closes (option answers still off).
- No migration. No Telegram gateway change.
- Release commit `ddc3be20`; prod merge `f32f0e5b`; annotated tag `v1.41.5`. Release check and release-note
  tests 12/12 passed. Deploy run 46230594897 succeeded in about 11m;
  `/health` returned `Healthy`; `/releases` lists 1.41.5 first.
- Open: owner runs `POST …/price-adjustments/evaluate` and checks status counts; task 2.5 fixtures wait for the
  owner's tsetmc.com adjusted history (کاشانه, وصنعت, شستا, تجلی, اهرم).

## Release 1.41.4

- Released on 2026-11-29 (PATCH: one honest Changed line; owner chose it because a deploy needs a CHANGELOG
  version and nothing was user-visible). Feature 169 P0 stages 1, 3, 4 shipped dark (`7471b963`): AdjPrice
  events, pricing kernel (168 uses it; option answers still off), price band/status, risk-free rate history.
  All worker switches off (`TSETMC_ADJPRICE_ENABLED`, `TSETMC_INSTRUMENT_STATE_ENABLED`).
- **Migration ran:** `20261128221928_Feature169OptionsAnalyticsFoundation` (additive: 3 nullable columns on
  `DailyInstrumentTrades`, tables `PriceAdjustmentEvents`, `InstrumentTradingStates`, `OptionContractTermChanges`,
  `RiskFreeRates` + seed row). Owner acknowledged no DB backup before tagging. No Telegram gateway change.
- Release commit `980f4bcf`; prod merge `e829ee6f`; annotated tag `v1.41.4` (tag object `05b240d4`).
  Release check and release-note tests 12/12 passed. Deploy run 46223625752 succeeded; `/releases` lists 1.41.4.
- Open: owner's checkpoint 1.7 on production (adjprice sync, boundary check, coverage, instrument-state sync).

## Release 1.41.3

- Released on 2026-11-29 (PATCH: one Fixed item). The option comparison card no longer scrolls sideways on phones:
  table at a card width ≥ 40rem, one card per contract below that and in `/m`; stale-book view keeps its
  four-column table (change 168 `option-card-no-sideways-scroll`, `0567c54a`). Option answers are still off on
  production. Release commit `49378504`; prod merge `4efb3df1`; annotated tag `v1.41.3` (tag object `87603fc6`).
  No migration, no Telegram gateway change.
- Release check passed (Git Bash; WSL `bash` from PowerShell fails on CRLF with "no '## [Unreleased]' section");
  release-note tests 12/12. Card Vitest 17/17 and the browser check 28/28 passed before the release.
- Deploy run 46189408257 succeeded in about 5m. `https://api.sapioai.ir/health` returned `Healthy`;
  `https://sapioai.ir/releases` shows 1.41.3 first.

## Lessons and repository quirks

- Git Bash `sed -i` strips CRLF from `CHANGELOG.md`; convert it back before committing, or edit with Python.
- Check `git log v<last>..origin/prod` before a release; prod may carry untagged merges (1.14.0, 1.15.0, 1.16.0).
- Do the prod merge in a temporary worktree under the scratchpad. If the path is too long, build the merge with
  `git merge-tree --write-tree` + `git commit-tree` and push `<sha>:refs/heads/prod`.
- The owner runs git from Windows PowerShell 5.1: one command per line, no `&&`, explicit absolute paths (an empty
  `$TMP` once put a worktree at `C:/prod-release`).
- prod tracks files develop lacks (`docker-compose.override.yml`, its `.bak-20261103`); develop tracks files prod lacks
  (`.deepcode/settings.json`, `.roo/skills/implementing-domain-driven-design/SKILL.md`). Merges stay clean; releases
  do not touch them. Checked on 2026-12-01: `git diff --name-status develop <merge>` lists exactly these four.
- prod carries owner commit `1e68bd6` with an older copy of this file; a develop->prod merge may conflict on it
  (take the newer content).
- `src/frontend/node_modules` exists only in the main worktree; junction it temporarily to run the changelog
  vitest elsewhere.
- `git rev-parse --short A B` fails with several revisions in this repo's shell; query one revision per call.

## Open items

- **Tag renumbering not pushed yet.** On GitHub: `v1.1.0`, `v1.2.0`, `v1.4.0`–`v1.10.0` (correct) plus the old
  `v1.2.3`–`v1.3.6`; `v0.2.3`–`v0.3.5` and `v1.0.0` do not exist. Renumbering must run with the "Deploy prod
  tag" workflow disabled (each v* push deploys); the owner runs it by hand. Mapping table:
  `docs/release/release-process.md`. Until then the `[1.0.0]`, `[1.1.0]` and `[0.x]` compare links 404.
- The historical `v1.3.0` remains on `19b207a` (mapping table: `v0.3.0`). Do not move or delete published tags
  without the owner's explicit authorization and the documented workflow disable/enable sequence.
- Options were announced in 1.43.0 (Added lines for 167/168/170/171); the owner turns the switches on after that
  deploy. Feature 172 shipped in 1.44.0. Older open items per release: `release-history.md`.
- "Which version is live" must use the CHANGELOG / latest successful deploy run, not the highest-sorting tag.
- Telegram gateway items (link-failure messages, `/unlink`) were released in 1.8.0; the gateway is deployed
  separately from `deploy-prod.yml`.
- Feature flags not verified in prod `.env`: `SymbolGroundedFallback__Enabled` (owner's key was misspelled on
  2026-11-17) and `ReportDiscussion:Enabled`.
