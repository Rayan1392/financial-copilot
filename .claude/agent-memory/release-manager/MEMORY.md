# release-manager memory

Release log and open items. Policy: `docs/release/release-process.md`. Source of truth: `CHANGELOG.md`.
Older detail and the full version table: `release-history.md` (same folder).

## Release 1.63.0

- Released on 2026-12-05 (MINOR: one Fixed, one Changed). Change 181 «dated-daily-read» (PR #33): daily shareholder runs
  read the dated TSETMC list, count «منتظر انتشار», store under the session. Migration `Change181DatedDailyRead`
  (`Waiting` column). After deploy: one manual «دریافت برای همه نمادها» repairs 1405/09/14. Telegram `/ask` still held back.
- Release commit on develop `chore(release): v1.63.0`, then develop merged into prod. Tag `v1.63.0` pushed by the owner.

## Release 1.62.0

- Released on 2026-12-05 (MINOR: one Changed). Change 159 «equilibrium-band-green-red» (PR #31): the equilibrium price
  band uses the dials' green/red band tokens. The Telegram `/ask` line stays held back under `[Unreleased]`.
- No migration, no `.env` change, no Telegram gateway change.
- Release commit on develop `chore(release): v1.62.0`, then develop merged into prod. Tag `v1.62.0` pushed by the owner.

## Release 1.57.0

- Released on 2026-12-05 (MINOR: one Added). Change 183 «funds-experimental-mark» (PR #19): the funds topic of the
  question catalog shows «آزمایشی» and a note on web `/chat` and the phone sheet (`experimentalNote` added to the
  catalog API). The Telegram `/ask` line stays held back under `[Unreleased]`.
- No migration, no `.env` change, no Telegram gateway change.
- Release commit on develop `chore(release): v1.57.0`, then develop merged into prod. Tag `v1.57.0` on `origin/prod`,
  pushed by the owner (tag push refused from the cloud session).

## Release 1.56.1

- Released on 2026-12-04 (PATCH: one Fixed). BUG-105 (also BUG-054), change 077 «use-understood-company-on-trend-route»,
  PR #17: the monthly sales trend route uses the understood company («چارت روند فروش فولاد», «...نماد شرکت فرابورس...»).
  The Telegram `/ask` line stays held back under `[Unreleased]`.
- No migration, no `.env` change, no Telegram gateway change.
- Release commit on develop `chore(release): v1.56.1`, then develop merged into prod. Tag `v1.56.1` on `origin/prod`,
  pushed by the owner (tag push refused from the cloud session).

## Release 1.54.0

- Released on 2026-12-04 (MINOR: notable Changed item, two Fixed). Change 179 «funds-table-redesign» (funds table with
  count, search, sort, pages and live Codal progress, PR #13), BUG-104 Codal fetch keeps running on bad responses and backs
  off on Codal's throttle page (PR #14), BUG-103 change period named on the shareholders list view and picture (PR #12).
  The Telegram `/ask` line stays held back under `[Unreleased]`.
- One migration runs on API start: `Change179CodalRunProgress`. New appsettings defaults (no `.env` change needed):
  `CodalFundPortfolio` `DelayBetweenRequestsMilliseconds` 2000, `ThrottleCooldownSeconds` 60, `MaxThrottleRetries` 2.
- 1.53.1: the owner pushed tag `v1.53.1` (`c8cb0310`); deploy succeeded 2026-12-04.
- Release commit on develop `chore(release): v1.54.0`, then develop merged into prod. Tag `v1.54.0` on `origin/prod`
  (pushed by the owner if the cloud session is refused again).
- Owner standing instruction (2026-12-04): when asked to release, merge develop into prod without asking again.

## Release 1.53.1

- Released on 2026-12-04 (PATCH: one Fixed). Change 181 «latest-session-date» (BUG-102, PR #11): major shareholder lists
  dated by the latest confirmed session; 182 card schema version 2. The Telegram `/ask` line stays held back under
  `[Unreleased]`.
- One migration runs on API start: `Change181LatestSessionDate` (nullable `ConfirmedThrough` on `MajorShareholderSnapshots`).
- Owner steps after deploy: one manual all-symbols run on the admin page «سهامداران عمده» (fills `ConfirmedThrough`,
  OQ-356), then check «اخابر» on the admin page and in chat (AC-11).
- Release commit on develop `chore(release): v1.53.1`, then develop merged into prod. Tag `v1.53.1` on `origin/prod`.

## Release 1.53.0

- Released on 2026-12-04 (MINOR: two Added items, one Fixed). Change 179 «codal-fetch» (admin «دریافت از کدال», PR #9),
  «codal-fetch-schedule» (daily run on Jalali days 5-25 from 10:00 Tehran, PR #10), BUG-101 fund chosen by symbol on the
  portfolio import (PR #8). The Telegram `/ask` line stays held back under `[Unreleased]`.
- One migration runs on API start: `AddFundPortfolioCodalFetch` (two tables, `InvestmentFunds.CodalSymbol`).
- Switches, default off: `CodalFundPortfolio__Enabled`, `CodalFundPortfolio__Schedule__Enabled` (then
  `docker compose up -d api worker`). Then set «نماد کدال» = «رویین» on سورنافود.
- Release commit on develop `chore(release): v1.53.0`; prod merge `5de08282`. The cloud session could not push the tag
  (git tag push and the tag/release API are refused for that session type); the owner pushes the annotated tag `v1.53.0`
  on `origin/prod`.

## Release 1.52.0

- Released on 2026-12-04 (MINOR: notable Changed items). Feature 183 askable question catalog (chat home and mobile
  «چه بپرسم؟», help reply); BUG-098 one-line labels in the major shareholders pictures; BUG-099 Codal portfolio
  workbook variants (PR #6). The owner had merged develop into prod by PR #7 (`e735c453`) before the release commit.
- Held back under `[Unreleased]` (owner's choice): the Telegram `/ask` bot-menu line. The gateway change
  (`TelegramGateway__RegisterCommandsOnStart`, `setMyCommands` on start) runs on the separate gateway host, which
  `deploy-prod.yml` does not redeploy; release that line once the owner confirms the gateway runs the new code. The
  API-side Telegram changes of 183 (`/start`, `/help`, `/ask` replies) did deploy with this release.
- No migration. No new API `.env` key.
- Release commit `50a4ba8f`; prod merge `9cd8c6da`; annotated tag `v1.52.0`. Deploy run 47290855615 succeeded;
  `/releases` lists 1.52.0 first. prod and develop still differ only in the same four pre-existing files.
- Open: BUG-098 AC-04 (owner, the device that showed it); the held-back Telegram line; Feature 182 AC-15/AC-16.

## Release 1.51.0

- Released on 2026-12-04 (MINOR: three Added items, one Fixed). Feature 181 TSETMC major shareholders (admin page,
  scheduled and manual runs); Feature 181 change `history-backfill` (lists of earlier days, admin-started); Feature 182
  major shareholders answers in chat with four pictures; BUG-096 fund workbooks with external links (another session's
  commit `903831fe`, merged locally into develop as `64e83936`; owner approved shipping it).
- Two migrations ran on API start (owner acknowledged, no backup): `Feature181MajorShareholders`,
  `Feature181ShareholderBackfill`. No Telegram gateway change.
- Switches, all default off: `TsetmcShareholders__Enabled`, `TsetmcShareholders__ScheduleEnabled` (then
  `docker compose up -d api worker`), `MajorShareholdersAnswers__Enabled` (then `docker compose up -d api`).
- Release commit `597d2dca`; prod merge `5547beff`; annotated tag `v1.51.0`. Deploy run 47215659750 succeeded;
  `/releases` lists 1.51.0 first. prod and develop still differ only in the same four pre-existing files.
- Open: Feature 181 AC-10, backfill AC-12/AC-13, Feature 182 AC-15 and AC-16 (capital increases on production data,
  before `MajorShareholdersAnswers__Enabled`).

## Release 1.50.0

- Released on 2026-12-03 (MINOR: two Added items). Feature 180 fund holders answers («کدام صندوق‌ها X دارند/وارد/خارج
  شدند»); Feature 179 changes `delete-report` (admin «حذف» of a stored monthly report), `picture-top-part` (shorter card
  picture) and `unresolved-names` (BUG-095); Change 055 «عملیات داده» redesign; Change 037 users filters and BUG-094
  admin sidebar.
- One migration ran on API start (owner acknowledged, no backup): `AddFundHoldersIndexes`. No Telegram gateway change.
  New `.env` key: `FundHoldersAnswers__Enabled` (default false; owner turns it on with `docker compose up -d api`).
- Release commit `98052758`; prod merge `1c7af23c`; annotated tag `v1.50.0`. Deploy run 47056030083 succeeded;
  `/releases` lists 1.50.0 first. prod and develop still differ in four files that predate this release
  (`.deepcode/settings.json`, one SKILL.md, two docker-compose override files).
- Open: Feature 180 owner checks; BUG-095 AC-09 (re-import the second fund's month), delete-report AC-08 (delete and
  re-import on production), picture AC-04 (phone), OQ-326 (reactivate the replaced revision or not); Change 055 AC-08,
  Change 037 AC-07 and OQ-317.

## Release 1.49.0

- Released on 2026-12-03 (MINOR: notable Changed items). Feature 179 change `changes-board` (entries/exits board on the
  fund card, purchases and sales on one scale, details on click); Feature 174 underlying search and plain balance words;
  BUG-092 fund import name matching; BUG-093 admin mapping choices kept across an expired preview; Feature 178
  bare-symbol-typo hotfix (`018911a1`, owner's commit; its integration test and full test run were still open).
- First pushed 2026-12-02 (develop `bd550749`, prod `6873965a`) with the tag withheld by the owner; on 2026-12-03 the card
  redesign joined the same 1.49.0 section (never tagged, so no new number). Final: develop `51b29ced`, prod merge
  `c0433fcf`, annotated tag `v1.49.0`. Deploy run 46969570211 succeeded; `/releases` lists 1.49.0 first.
- No migrations, no Telegram gateway change, no new `.env` key.
- Open: BUG-092 AC-05 (new Ahrom preview count), BUG-093 AC-05 (mapping > 30 minutes), changes-board AC-07 (phone and
  desktop), Feature 178 hotfix integration test. Change 037 work in another worktree also used BUG-092 and OQ-317…320
  (uncommitted); it must renumber before merging.

## Release 1.48.0

- Released on 2026-12-02 (MINOR: one Added, one Fixed). Feature 179: fund portfolio card in chat, read from monthly
  reports a data admin imports at `/admin/fund-portfolio`; BUG-091: the admin sidebar «مدیریت داده» group (data overview,
  «پرتفوی صندوق‌ها», «دریافت تولید و فروش ماهانه»), lost in the admin redesign.
- Two migrations ran on API start (owner acknowledged, no backup): `FixFundPortfolioAnalyticsTables` (BUG-067) and
  `AddFundPortfolioAnswers`. No Telegram gateway change. New `.env` key: `FundPortfolioAnswers__Enabled` (default false;
  owner turns it on after the deploy with `docker compose up -d api`). `.env.example` carries it on.
- Develop pushed as a fast-forward from the feature branch (main worktree had another session's uncommitted files, so
  local `develop` there stayed at `ac6794a0`); release commit `37f2e196`; prod merge `bf52c5a4`; annotated tag `v1.48.0`.
  Release check and release-note tests 12/12. Deploy run 46930376144 succeeded (about 12.5 minutes; previous
  `IMAGE_TAG` `9d08ccc`); api Healthy, frontend 200, worker steady; `/releases` lists 1.48.0 first.
- Open: Feature 179 Checkpoint A (owner imports the Ahrom and Atlas workbooks, AC-01–AC-09), AC-08 keyboard/360 px,
  AC-14 device, AC-16 Telegram; BUG-091 owner check of the sidebar.

## Release 1.46.1

- Released on 2026-12-02 (PATCH: one Fixed item). BUG-081: the monthly alert is set on a new page «هشدارها» (`/alerts`,
  phone `/m/account/alerts`) from the account menu, without a Telegram link (175 change `alert-settings-entry`).
- No migration, no Telegram gateway change, no new `.env` key.
- Fix `d20192aa`; release commit `cdf43f1b`; prod merge `0ac7dbb8`; annotated tag `v1.46.1` (tag object `c2e374c3`).
  Release check and release-note tests 12/12. Deploy run 46817087712 succeeded (about 9 minutes); api Healthy, frontend
  200, worker steady; `/releases` lists 1.46.1 first; `/alerts` answers 200. Its log again said previous `IMAGE_TAG`
  `7a652bb`: the owner had replaced the whole server `.env` with an older copy while turning keys on (confirmed by the
  owner 2026-12-02). The deploy set it to `0ac7dbb` again.
- Open: BUG-081 AC-07 (owner: a user without Telegram turns the alert on from the menu).

## Release 1.46.0

- Released on 2026-12-02 (MINOR: one Added, one Changed). Quarterly report EPS on the TSETMC share count when it is
  larger than the newest statement's (Feature 144 change `market-share-count-eps-basis`); CHANGELOG line for monthly
  alerts in «پیام‌ها» (175 slice 2, shipped in 1.45.1 without a line). The owner switches on every released feature,
  so entries no longer say "not yet on"; that sentence was also removed from the 1.45.0 alert line.
- No migration of its own; it carries the three of 1.45.1 (see below). No Telegram gateway change. New `.env` keys:
  `QUARTERLY_MARKET_SHARE_BASIS_ENABLED`, `SHARE_NOMINAL_VALUE_RIALS` (1000); needs `TsetmcMarketWatch__Enabled` and
  `TsetmcMarketWatch__TotalSharesEnabled`. `.env.example` carries all released switches on (commit `6663c27b`).
- Release commit `5b0cca19`, CHANGELOG follow-up `6a9abafa`; prod merge `6a5d5cc8`; annotated tag `v1.46.0` (tag
  object `41e33e77`). Release check and release-note tests 12/12 passed. Deploy run 46810633897 succeeded in 11m21s;
  api Healthy, frontend 200, worker steady; `/releases` lists 1.46.0 first. The run logged previous `IMAGE_TAG`
  `7a652bb` (1.45.0), not 1.45.1, because the owner had replaced the server `.env` with an older copy (see 1.46.1).
- Done 2026-12-02 (owner, recorded in `d17e76de`): 144 AC-09 (market count applies to 72 companies) and 177 AC-10 (six share
  counts equal the source's page); 177 AC-09 day 1 of 3 at 99.993%. Market watch runs with `ShadowEnabled` on.
- Open: 144 AC-10 (the quarterly report itself for three companies, one with a recent capital increase); 177 AC-09 two more
  trading days plus a Thursday or Friday date check; OQ-283; `Notifications__Dispatcher__Enabled` state on the server unknown
  (count the queued intents before turning it on).

## Release 1.45.1

- Released on 2026-12-01 (PATCH, chosen without asking; the owner objected because 175 slice 2, 176 and 177 shipped in
  it, switched off and without CHANGELOG lines). Fixed: option comparison volume columns (BUG-078, 168 change), final
  read after the market close (BUG-079, 167 change).
- Migrations, additive: `Feature176NativeAndroidSessions`, `Feature175SystemMessageThreads` (Auth),
  `Feature177MarketWatch` (Ingestion). `/cut-release` was taken as the acknowledgement; no explicit owner ack; no backup.
- Release commit `b600c557`; prod merge `45c07a90`; annotated tag `v1.45.1` (tag object `7705bd13`). Develop, prod and
  the tag were pushed without first showing the commands.
- Deploy run 46727634009 FAILED: images built, `IMAGE_TAG` set to `45c07a9`, containers recreated, api Healthy,
  frontend 200, then the SSH session timed out ("server not responding") before the script finished, so 1.45.1 was
  running. Corrected 2026-12-02: the tag was not left at `7a652bb` by the failed run; the owner later replaced the whole
  server `.env` with an older copy (IMAGE_TAG `7a652bb`) while turning keys on, so any recreate after that ran 1.45.0
  images until 1.46.0 deployed. The migrations most likely ran at the 1.45.1 api start on 2026-12-01 (inferred: migrations run
  on start and the api reached Healthy; not checked in the database).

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
- A failed deploy run is not proof of nothing deployed, nor a green api of a finished deploy: read the
  `[deploy …]` lines and the next run's "previous IMAGE_TAG" (1.45.1: SSH timed out after api Healthy).
- The deploy writes `IMAGE_TAG` into the server `.env`. Replacing the whole `.env` with an older copy silently pins an
  older image for the next `docker compose up`. Tell the owner to edit only the needed lines and check
  `grep IMAGE_TAG .env` after each change (happened 2026-12-01/02).
- The owner switches on every feature it releases: write CHANGELOG lines as live, and list the exact `.env` keys
  (from `.env.example`) plus "recreate api and worker" in the release report.
- Show the exact push commands and wait for a yes before develop, prod and the tag, each separately (1.45.1 broke this).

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
