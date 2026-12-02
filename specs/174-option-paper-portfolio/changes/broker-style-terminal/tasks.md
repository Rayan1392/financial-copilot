# Tasks: Broker-style terminal for the option practice

Status: Gate A: Approved by the owner on 2026-12-01 («Gate A تأیید، با پیشنهادها موافقم»); Gate B: Approved by the owner on 2026-12-02 («گیت B ... مورد تایید هست»)

## Feature Folder

`174-option-paper-portfolio/changes/broker-style-terminal`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The owner accepts starting while 174 AC-12 (real phone, screen reader) and AC-14 (ten trading days) are open: the
  order, fill and valuation code they check is not changed here.
- [x] No open question blocks this spec (OQ-266 to OQ-270 answered with Gate A).
- [x] The owner accepts, with Gate B, the correction in design D5: the chain's figures do not read the analytics switch, as in
  the released quote form.
- [x] The tree carries Feature 176 and 077 work of other sessions, including `ServiceCollectionExtensions.cs`: edit and
  stage own hunks only, build and test in a clean worktree.

## Implementation Tasks

### 1. Tracer bullet: the chain, read-only

- [x] 1.1 Port `IPracticeMarketReader`: `ListUnderlyingsAsync`, `GetChainAsync`, `ListLatestPricesAsync`; implementation over
  the option snapshot reader, the stored session rows and the chain analytics of both sides (sequential, one DbContext).
  *`ListLatestPricesAsync` moves to task 2.1, its only user. The chain figures are a separate port method
  (`GetChainFiguresAsync`) so the use case can bound them. Session prices: the daily row of the latest quote's date, else the
  newest intraday row of that date, one query of scalar subqueries. Checked on test rows only: the local database has no
  option data (see 1.5).*
- [x] 1.2 Application: `GetPracticeUnderlyings`, `GetPracticeChain` (figures bounded by 5 seconds, duplicates of a strike), 15-second
  bounded cache with one computation per key; timeouts and limits in `OptionPracticeOptions`, validated at startup.
  *`PracticeChainBuilder` (scoped) and `CachedPracticeChainUseCase` (singleton); the shared computation runs in its own
  service scope (`ScopedPracticeChainComputer`, Infrastructure), which also logs the cost. A computation past the wait limit
  answers 503 `chain_unavailable`.*
- [x] 1.3 API: `underlyings`, `chain`, contracts, problem codes.
- [x] 1.4 Frontend: server functions with payload validation, query keys, a plain two-sided table on the page.
- [~] 1.5 Measure the largest underlying (contracts, milliseconds, queries) on the test database; record it here.
  *2026-12-02: the local database has no option contracts (newest intraday row 2026-11-18), so the measurement is on
  synthetic rows in the PostgreSQL test container (`Chain_OfALargeUnderlying_IsReadWithinASecond`): one expiry of 401
  contracts, 60 intraday and 20 daily rows each, after ANALYZE, pooled connections. Market part without figures: 10 queries,
  about 330 ms in the database; 289–438 ms warm end to end on a loaded machine (first read 5.9 s with query compilation).
  The Feature 168 snapshot reader is most of it; the session-price query took 61 ms. Not measured: the figures (two chain
  analytics) on real data. Open: one run against a database with current option data (owner).*
- Group 1 shown to the owner on 2026-12-02 in the browser, on temporary sample rows of the local database (removed after
  the screenshots); the owner asked to continue with group 2.

### 2. Account answer and history

- [x] 2.1 `LatestPrice` and `LatestTradingDate` per position; history kind `trades` in contract, use case, repository, cursor.
  *Port `ListLatestPricesAsync` (one query over `LatestMarketQuotes`, newest positive price, a quote without its session date
  left out) feeds `PracticeAccountView.LatestPrices`; only open positions are read. `trades` reuses the orders cursor and
  the (account, decided) index; the page is in `Orders`.*

### 3. Page frame

- [x] 3.1 Wide layout of this route in `_app.tsx` (route static data, no import of chat code), rail and hidden market column
  without touching the saved preferences.
  *`staticData.layout = "terminal"` read by `useTerminalLayout()` (`lib/route-layout.ts`); `useAppColumns` keeps a local
  history toggle that is forgotten when the route is left. Browser 2026-12-02: chat keeps both columns, the practice page
  shows only the rail, saved choices unchanged.*
- [x] 3.2 Balance strip, label, selectors, search, optional columns, legend, book time; device preferences survive an
  unavailable or broken storage.
  *Display (both, calls, puts) and optional columns (closing, depth, open interest, IV) stored per device; search opens an
  underlying, or a contract through the quote endpoint. In-the-money shading with legend and screen-reader words, and the
  rounded theoretical value, landed here ahead of 4.1. Chain title kept for screen readers only to leave room for rows.*
- [x] 3.3 Divider. `ui/resizable.tsx` has no user today and its classes belong to an older version of the package than the installed 4.x; check it
  first, else use the package's parts directly.
  *Checked: `ui/resizable.tsx` targets the older data attributes, so the page uses `Group`, `Panel` and `Separator` of
  react-resizable-panels 4.11 directly (chain 68% by default, keyboard and mouse verified in the browser).*

### 4. Chain and ticket

- [x] 4.1 Chain table: sides, mirroring, sticky header and strike, price line, shading, badges, held and pending marks,
  opening position, row and column headers. *The theoretical value is shown rounded to whole rial (owner, 2026-12-02).*
  *Column «عملیات» with «خرید» on every contract and «فروش» only for a held one with something to sell; otherwise
  `aria-disabled`, its reason by `aria-describedby`, and said in a status line when pressed. Badges «۲ قرارداد» and «سفارش
  باز» with spoken text. A line with the underlying's price between the strikes around it; rows 44px; the strike column
  stays in place sideways. A price of the book opens the buy ticket with it as the limit (`tabIndex=-1`; the keyboard way
  is the buy button, then the ticket's book). When both sides do not fit the measured width, one side is shown (the open
  ticket's, else calls) with a note, so the chain never scrolls sideways: this takes the "one side" of 6.1 ahead, decided
  by the width the two sides need instead of a fixed 1024px. Legend text shortened to keep the summary on one line.*
- [x] 4.2 Ticket: the slice 1 form's logic moved, not rewritten; prices as limit, steppers, shares of the balance, focus.
  *`orderRefusal`, `affordableContracts`, `shareOf`, `newDraft` (`lib/option-practice/order.ts`) and `buyCost`,
  `sellProceeds` (`cost.ts`) are now used by the slice 1 buy and sell forms and by `practice-ticket.tsx`; `QuoteFigures`
  takes `onPrice`. In the terminal the ticket is its own column beside the chain and the lower part (portal from the chain
  section), so it has the full height; the stacked page shows it above the table. Focus moves to its heading and back to
  the opener; Escape and «بستن» close it; a draft with a reason survives closing until another contract is chosen. The
  terminal no longer shows the slice 1 symbol form (search and ticket replace it); the stacked page keeps it until 6.2.*
- [x] 4.3 Refresh, stale and failed states; market hours helper from `PracticeCalendar`'s hours (one constant file in the frontend).
  *`lib/option-practice/market-hours.ts`; `useMarketRefresh` reads the chain and an open ticket's quote every 60 s while the
  tab is visible, Saturday to Wednesday 09:00–12:35 Tehran; no refresh on window focus. A refusal is thrown in the query, so
  a failed refresh keeps the last chain with «به‌روزرسانی زنجیره ناموفق بود…» and a retry.*
- Group 4 checked in the browser on 2026-12-02 with temporary sample rows (removed after): sale refused with its reason by
  keyboard, ticket focus and Escape, book price as limit, steppers and 25/50/100%, an order placed and its «سفارش باز»
  badge, axe without violations with and without the ticket, no sideways scroll at 1920, 1366 and 1280 in both themes.
  Chain rows in view: 7 at 1920×1080; 3 (ticket closed) and 2 (open) at 1366×768; 4 and 2 at 1280×800; the divider gives
  more. The chain panel's default size is now 72%. Seen once: the first chain read after about 18 idle minutes answered 503
  `chain_unavailable` (10 s); the next uncached read took 1.9 s; not reproduced.

### 5. Lower panel

- [x] 5.1 Tabs, positions table with sums and the estimate, orders with filters, ledger, trades, days, events, lazy loading.
  *`practice-lower-panel.tsx`: WAI-ARIA tabs (roving tabindex; ArrowLeft is the next tab in RTL, Home, End, wrapping); a
  tab's panel is made, and its history read, when first opened, then kept hidden, so going back reads nothing again.
  Positions (`practice-positions-table.tsx`, figures in `lib/option-practice/positions.ts`): symbol with side, underlying,
  strike and expiry; contracts; average price «(با کارمزد)»; last trade with its date; end-of-day value (with the price's
  date when older); profit or loss; «برآورد با آخرین معامله» with its date; sum row over known values with «N موقعیت
  بی‌قیمت در جمع نیست»; a note that the estimate is in no balance, total or record. **Deviation (additive, D5):** the
  estimate takes off a sale's fee, so `GET …/me` also carries `tradeFeeRate` (`PracticeAccountView.TradeFeeRate`, from
  the same `OptionAnswersOptions.Fees.Trade` as the quote); unit and PostgreSQL assertions added. Orders: filters «فعال»
  (pending orders with reserve, reason and cancel) and «نتیجه‌ها» (decided orders from the history, read when first asked
  for). Ledger, trades (`kind=trades`) and days are tables with row and column headers; events stay a list. The stacked
  page keeps the slice 1 sections until 6.2 (AC-13).*
- [x] 5.2 Exercise request, reminders, reasons, closing a position; settings and limits dialog.
  *Each position has a second row with the missing price, the older price, why nothing can be sold, the expiry reminder
  and the exercise request with its loss warning (`Exercise` reused). «بستن موقعیت» opens the same sell ticket as the
  chain, filled with the sellable quantity; nothing is sent until its button. The ticket's state moved to
  `practice-ticket-state.ts` (`useTicketController`), owned by the terminal and passed to the chain and the panel; the
  terminal shows the ticket in its own column directly (the portal is gone); a chain without a controller keeps its own.
  Pending orders show «کنار گذاشته برای این سفارش». Settings (reset, erase) and the limits are in a dialog behind
  «تنظیمات و محدودیت‌ها» on the balance strip (Radix dialog with a Persian «بستن», focus trapped and returned).*
- [x] 5.3 `Signed` with colour tokens of both themes (contrast measured); comment and test of D10 changed with OQ-266.
  *`.gain-text` and `.loss-text` (`styles.css`), used by `Signed` and by the chain's price changes (`toneClass`).
  Measured (WCAG ratio from the oklch tokens) on background, surface, card, muted and the chain's shaded cells
  (surface + emerald/10): dark gain = `--emerald` 7.29:1 or more, dark loss `oklch(0.7 0.17 22)` 5.85:1 (the theme's
  `--destructive` would be 4.18:1 on shaded cells); light gain `oklch(0.45 0.12 160)` 5.30:1, light loss
  `oklch(0.5 0.2 22)` 5.17:1. Same size and weight, no animation, nothing for zero; the sign stays. `Signed`'s comment
  says so; tests in `option-practice-panel.test.tsx` and `option-practice-chain.test.tsx` (there was no colour test of
  D10 to change). The D10 text of 174's design waits for group 7.*
- Group 5 checked in the browser on 2026-12-02 with temporary sample rows and three positions inserted into the local
  practice tables (all removed after): the table's figures match the hand calculation (e.g. 3 × 1,000 × 152 − fee 456 −
  cost 420,420 = +35,124), sums with «۱ موقعیت بی‌قیمت در جمع نیست», tabs by keyboard, «بستن موقعیت» opens the sell ticket
  with 3 contracts and returns the focus, an order placed and cancelled by keyboard with its reserve and reason shown,
  the results, ledger, trades, days and events tabs, the settings dialog (focus returned). axe: no violation, with and
  without the dialog, both themes. No sideways scroll of page, chain or panel at 1920, 1440, 1366 and 1280 in both themes,
  ticket open or closed; no console errors. The 503 `chain_unavailable` was seen once more after a reload while the full
  frontend suite ran on the same machine; the next reloads answered.

### 6. Phone and narrow widths

- [x] 6.1 One side below 1024px of content width, cards below 640px, tables of the panel as cards.
  *`practice-width.ts` (`useWidth`, `CARD_WIDTH` 640, `TERMINAL_WIDTH` 1024) measures the content width, not the window;
  a hidden tab or part keeps the width it had, so going back shows no flash of the other layout (the chain's own measure
  does the same). Below 1024px the desktop page is the narrow layout of 6.2. Below 640px: each strike of the chain is a
  two-line card of one side (symbol and marks, strike, last and change; buyer, seller and the buttons), with the
  underlying's price between the cards; each position is a card with the table's figures under the same names, then a
  card of the sums; ledger, trades and days are the slice 1 lists. From 640px up the tables stay.*
- [x] 6.2 `/m/option-practice`: tabs and bottom sheet (`mobile/bottom-sheet.tsx`).
  *`OptionPracticePage` has `layout="phone" | "terminal"`; the phone route is always the narrow layout: balance strip
  (with the settings dialog), four tabs زنجیره / موقعیت‌ها (n) / سفارش‌ها (n) / بیشتر in one even row kept in view
  (`NarrowTabs`, same WAI-ARIA tabs), «بیشتر» holding ledger, trades, days and events, each read when first chosen; the
  ticket in a bottom sheet (`TicketSheet`: title, «بستن», Escape and swipe close it as the ticket's «بستن» does).
  `BottomSheet` gained an optional `autoFocus` (vaul leaves the focus on the opener otherwise); only the ticket sets it.
  The ticket controller lives in the page's started state, so a window resized across 1024px keeps a half-written
  ticket (it moves from the column to the sheet). **The stacked page is gone:** the slice 1 symbol form
  (`OrderForm`), its position list with the inline sale (`Positions`, `Sell`) and the `PendingOrders`, `DecidedOrders`
  and `History` sections were removed; orders come from the chain (its search finds a full contract symbol), sales from
  «بستن موقعیت». The slice 1 page suite now runs on the phone layout at a phone's width with every behaviour kept
  (AC-13): the same 62 cases through the chain and the sheet, the tabs and the dialog.*
- Group 6 checked in the browser on 2026-12-02 with temporary sample rows and three positions (all removed after):
  `/m/option-practice` at 320, 375, 414 and 640 in both themes, no sideways scroll of page, chain or panel and nothing
  past the right edge; chain and position cards, an order placed from a card's «خرید» in the sheet (focus moves into the
  sheet, Escape closes it and returns the focus to «خرید ضخابر1004»), «بستن موقعیت» opens the sell sheet with 3
  contracts, the order cancelled on «سفارش‌ها», «بیشتر» shows lists (no table), the settings dialog. axe: no violation at
  375 with and without the sheet and at 320 in both themes. `/option-practice` at 768 and 1024 (content 696 and 768px)
  is the narrow layout with the sheet, at 1280 and 1366 the terminal with the ticket column. No console errors.

### 7. Documentation

- [x] 7.1 `docs/option-practice.md` (page, endpoints, cache), 174 `design-proposal.md` D10 amendment, `specs/README.md`; `CHANGELOG.md` under
  `## [Unreleased]`: a `Changed` line.
  *`docs/option-practice.md`: new section "The page" (terminal, chain, ticket, lower panel, colours, narrow widths,
  refresh), the chain endpoints with their failures, and the shared chain with its four `OptionPractice:Chain*` settings
  (validated at startup); the jsdom note on vaul under "Limits to know". D10 of 174 carries the OQ-266 amendment (colour
  with the sign, same size and weight, nothing for zero). `specs/README.md`: the change's state. `CHANGELOG.md`: one
  `Changed` line in Persian for users, without a switch note (the page is already open to every signed-in user).*

## Tests

- [x] Application with fakes: both sides, duplicate strike, missing price, missing yesterday's price, figures failing and slow, unknown
  underlying and expiry, suggested underlying. *(`OptionPracticeChainTests`; the suggested underlying is a query, tested on
  PostgreSQL.)*
- [x] Cache: one computation for 50 callers, a cancelled first caller, a failed computation, expiry after 15 seconds, the entry limit.
- [x] PostgreSQL: chain against stored rows with Arabic letter forms, trades page with its cursor, latest prices in one query.
  *(`Chain_ReadsBothSidesWithTheirSessionPrices_AndTheSuggestedUnderlying`, `Trades_PageOnlyFilledOrders_NewestFirst_WithTheOrdersCursor`,
  `Account_CarriesTheNewestTradePriceOfEachPosition_FromOneQuery`; over HTTP in `WholePath_OverHttp_FromTheStartToTheValuedPosition`.)*
- [x] API: authorization, API client refused, 503, 404, 400, no-store, no field of another user.
  *(`OptionPractice174EndpointTests`: `SwitchedOff_EveryUserRouteAnswers503`, `AnonymousAndApiClient_AreRefusedEverywhere`,
  `EveryRoute_ActsOnTheCallersOwnAccount_AndIsNeverCached`, `Chain_Failures_CarryTheirStatusAndCode`,
  `Chain_RefusesAnOverlongSymbolBeforeTheUseCase`, `InvalidRequests_AreRefusedBeforeTheUseCase`; the chain and the
  underlyings are among the routes of each.)*
- [x] Architecture: the practice reaches market data only through its port; no AI package.
  *(`OptionPractice174ArchitectureTests`, over every file under `OptionPractice`, the chain's included:
  `Application_UsesOnlyItsDomainAndTheFeeRates`, `NoPartOfTheFeature_ReferencesAnAiOrProviderPackage`; 41 of 41 on
  2026-12-02.)*
- [x] Vitest: the 802-line slice 1 suite keeps every behaviour (AC-13); chain, ticket, panel, sums, refresh, storage errors, wording.
  *(The slice 1 suite runs on the phone layout, 62 cases; `option-practice-chain`, `-ticket`, `-panel`, `-terminal`,
  `-entry-points` and `app-columns` tests; 135 practice tests green.)*
- [x] Browser: ten widths in both themes, sideways scroll of page, chain and panel, keyboard-only order, axe, cold server render of the page.
  *Partly: group 3 checked at 1440, 1366 and 1280 in both themes with sample rows (no sideways scroll, 5 to 7 chain rows
  in view, no console errors); sample rows removed afterwards. Group 4: 1920, 1440, 1366, 1280 in both themes, axe on the
  chain and the open ticket (no violation), keyboard: refused sale, ticket open and Escape. Group 6: 320, 375, 414, 640,
  768 and 1024 (see group 6). Ten widths in all: 320, 375, 414, 640, 768, 1024, 1280, 1366, 1440, 1920. Keyboard-only
  order placed and cancelled in group 5. Cold server render on 2026-12-02: a freshly started dev server answers
  `/option-practice` and `/m/option-practice` with 200, the page's title and no error.*
- [x] No live provider call and no live model call in any test.
  *(The architecture test forbids provider and AI packages in the feature; the API tests use the in-memory test server;
  the frontend tests mock `option-practice.functions`.)*

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release`: no failure outside `specs/test-baseline.md`;
  PostgreSQL tests run with Docker on.
  *2026-12-02 at `ab05fe73`, in a clean worktree, Docker on: architecture 41 of 41; unit 5,756 of 5,760; integration
  1,347 passed, 159 skipped, 2 failed. Of the failures, the two `Feature141DeveloperUatAuthorizationTests` are in the
  baseline; the other four (`TelegramChannelMonthlyReportHandlerTests.New_post_requests_one_gauge_refresh_and_a_replay_requests_none`,
  `TsetmcMarketWatch177WorkerTests.ProviderDateNotToday_IsRecordedEvenAfterTheWebServiceClose`,
  `TelegramFinancialStatement143EndToEndTests.Gateway_post_with_auto_backfill_disabled_is_claimed_without_provider_requests`,
  `OptionVolumeColumns168PostgreSqlTests.TheLargestUnderlying_IsReadFromTheIndex_InsideAWholeMarket`) belong to other
  features and pass alone 4 of 4: load-dependent, added to BUG-084.*
- [x] `dotnet ef migrations has-pending-model-changes --context OptionPracticeDbContext` reports none; no migration was added.
  *2026-12-02: "No changes have been made to the model since the last migration."; no migration file in 62397fc2,
  51daea71 or ab05fe73.*
- [x] In `src/frontend`: lint, test and build green; typecheck adds nothing beyond the baseline.
  *Lint of the changed files clean, build green, no type error in a file of this change. Full Vitest: 1,160 of 1,163 and
  three browser scripts collected as suites; all six fail the same way on `effe1a64` (before this change) and are
  recorded: BUG-040 (`markdown-message`, `monthly-product-trend-chart`), BUG-051 (`fa-terminology`, the scripts), BUG-027.*
- [~] Acceptance criteria checked; AC-14 by the owner.
  *AC-01 to AC-13 checked by tests and in the browser (ticked in `user-story.md`); AC-14 (a real phone and a 1366px
  laptop in the session) is the owner's.*
- [x] Reference docs and CHANGELOG updated; new questions, deferred work and defects recorded.
  *Group 7; no new question or deferred item; the load-dependent failures added to BUG-084.*

## Implementation Order

1 → 2 → 3 → 4 → 5 → 6 → 7, tests with each group. After 1 the result is shown to the owner in the browser before the
rest is built. Nothing is released before all groups are done.

## Expected Files

Backend: about 6 new (chain query, cache, contracts, tests aside) and about 8 changed (`OptionPracticeContracts.cs`,
`OptionPracticeUseCases.cs`, `EfCorePracticeMarketReader.cs`, `EfCorePracticeAccountRepository.cs`, controller, API contracts, options,
one registration file). Frontend: about 12 new components under `components/app/option-practice`, about 10 changed, `_app.tsx`
included. No migration, package, permission, switch or worker change.

## Risks

- **Real-trading look.** Label, «مجازی» and judging date on every view (AC-09); no broker name, logo or colours.
- **Load.** Cache and measured cost (1.5). If the largest underlying takes over 1 second, the figures come from the stored
  daily rows with their date, after asking the owner.
- **`_app.tsx` is shared by every page.** The change is limited to a route flag; the layout tests of the other pages run.
- **Cold render.** An import of `chat.functions` from this page breaks its first server render (found in slice 1); kept out by test.
- **A page users already have.** No switch separates old and new; rollback is the previous image, the data is untouched.

## Rollout (owner)

1. Release with the next version after the owner's word. No `.env` change, no migration.
2. AC-14 on a phone and a laptop in the session.
