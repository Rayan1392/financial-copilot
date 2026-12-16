# User Story: Home page UI/UX pass (conversations, chat start, market column)

## Feature Folder

`213-home-page-ux`

## Layers / Area

Layers: frontend | backend | database
Area: Conversations | FinancialData | AI | cross-cutting

## Priority

P1

## Complexity

L (four slices, each S–M)

## Depends On

None (builds on 183 question catalog, 121 assistant help, 207 Tehran market hours, 199 daily index history)

## References

- `specs/213-home-page-ux/design-proposal.md` (approved at Gate A 2026-12-16; OQ-576–579)
- Mockups: `specs/213-home-page-ux/mockups/home-light.png`, `home-dark.png` (sample data)
- Frontend: `src/frontend/src/components/app/new-chat-home.tsx`, `prompt-input.tsx`, `sidebar.tsx`, `context-panel.tsx`,
  `account-menu.tsx`, `components/mobile/signed-change.tsx`, `rail-hover-card.tsx` (`ChangePill`), `lib/credit-progress.ts`,
  `lib/chat/question-catalog.ts`, `lib/market/market-session.ts`, `routes/m.history.tsx`, `styles.css`
- Backend: `Application/AI/Orchestration/AskableQuestions/AskableQuestionCatalog.cs` (`IsNew`),
  `Application/FinancialData/MarketViews/MarketViewContracts.cs` (`MarketSummary`),
  `Infrastructure/Financial/MarketViews/MarketViewServices.cs` (`MarketSummaryService`, `MarketMoverRanking`),
  `Infrastructure/Financial/MarketViews/MarketPulseCalculator.cs` (`ResolveSession`, `CalculateTransactionValue`),
  `Domain/Financial/MarketCalendar/TehranMarketHours`,
  `Infrastructure/Conversations/Persistence/*` (`ConversationRow`, repository),
  `Infrastructure/AI/OrchestrationV2/Functions/MessagePersistenceFunction.cs` and
  `Application/AI/Orchestration/AiQueryOrchestrationService.cs` (`BuildConversationTitle` ×2)
- Data model: `FinancialIngestionDbContext` (`DailyIndexSnapshots`, `DailyInstrumentTrades.TotalCapital`, `LatestMarketQuotes`),
  conversation DbContext (`Conversations`)
- Related specs: 183 (question catalog, OQ-349), 121 change capability-questions, 207 (trading hours), header-icons (PR 90)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user opening the home page,
I want the page to tell me plainly what I can ask, show the market's real state at a glance, and keep my past
conversations findable,
so that I start a useful question faster and trust the numbers I see.

## Business Context

The owner's senior UI/UX review (2026-12-16) found the home page noisy («تازه» on almost every topic, fixed example,
oversized composer), the market column untrustworthy («۶ ساعت پیش» during trading hours, movers all at +3%), and the
conversation list cluttered with raw titles and «سلام» / «چی بپرسم» threads.

## Scope

Slice A (frontend only), B (headline + «تازه»), C (market summary data), D (conversation list), as in the design proposal §2.

## Out Of Scope

- Labels on the top icon bar (owner's icon-only decision 2026-12-08).
- Real-money (حقیقی) flow and buy/sell queues: no market-wide data ingested → `specs/backlog.md`.
- Intraday index chart (daily sparkline only); market column as a strip above the chat.
- `@` symbol autocomplete in the composer → backlog.
- Telegram/Bale UI (they only follow the shared «تازه» flag).

## Functional Requirements

### Slice A — frontend
1. Topic `technical` shows a candlestick icon; every topic id the backend can send has an icon (test).
2. Composer starts one row high and grows to 6 rows; the send button is always visible (outlined when empty, filled
   with text, disabled while sending). A hint under it reads «Enter ارسال · Shift+Enter خط جدید» (desktop only).
3. The placeholder rotates every 8 s through catalog example questions; when the user follows symbols, the slot is
   filled with a watchlist symbol. Rotation pauses while the composer has focus or text and is off with
   `prefers-reduced-motion`. The hint line names «نمونه از دیده‌بان شما» only when a watchlist symbol is used.
4. The home footer keeps only the disclaimer; «نسخهٔ x.y.z · تاریخچهٔ نسخه‌ها» moves to the bottom of the account menu
   (desktop and phone).
5. Watchlist in the market column: title «دیده‌بان (N)», at most 5 rows, no inner scroll, then «همهٔ N نماد ←» linking to
   `/followed-symbols` when N > 5. Rows keep the symbol actions menu.
6. Credit card (desktop sidebar and phone credit summary): large «N اعتبار مانده», small «از L · تا تاریخ» (date when the
   plan has an expiry), and an «افزایش» link to the existing top-up target. Tone: healthy ≥ 20%, warning 10–20%, danger
   < 10%. Unlimited plans keep «نامحدود».
7. New CSS tokens `--market-up`, `--market-down` and soft tints for light and dark, distinct from `--emerald`. All price
   change displays (`SignedChange`, `ChangePill`, watchlist breadth bars, new sparklines) use them; ▲/▼ glyphs stay.
   Contrast ≥ 4.5:1 for text on background in both themes.
8. Market column title «بازار»; index value 20 px (second index 16 px).

### Slice B — headline and «تازه»
9. Desktop home headline «دربارهٔ هر سهم، صندوق یا کل بازار بپرس»; under it «K پرسش در M موضوع · همهٔ پرسش‌ها ▾»; the link
   opens the catalog exactly as the old headline button did (focus, Escape, «همهٔ پرسش‌ها» from help answers). Phone
   home keeps its layout but uses the same headline text.
10. `AskableQuestionCatalog`: a question is new for 14 days from `AddedOn`; at most 2 topics are marked new, chosen by
    newest question date (ties by catalog order); questions of unmarked topics are not new either. The summary line
    reads «K پرسش تازه در ۱۴ روز اخیر».

### Slice C — market summary
11. `MarketSummary` gains `Session` (`State`: PreOpen | Open | Intermission | Closed | Holiday, `LastDataAtUtc`,
    `LastTradingDate`, `IsLagging`). State comes from one shared resolver (moved from `MarketPulseCalculator` next to
    `TehranMarketHours`); a weekday with no quote from today is reported Holiday/Closed. `IsLagging` = open session and
    newest quote older than the stale threshold.
12. Header badge: green dot «باز · HH:mm» (time of the newest data, Tehran), gold dot «باز · داده HH:mm» when lagging,
    «پیش‌گشایش», «بعد از معاملات», «بسته · آخرین معامله ‹روز›». Replaces the «به‌روزرسانی … پیش» and «داده‌های امروز با
    تأخیر…» lines in the expanded column; the collapsed rail tooltip uses the same text.
13. Each index carries `ChangeValue` (value minus previous session's value) and `History` (last 20 session closes from
    `DailyIndexSnapshots`). UI: «▲ ۱۸۶٬۵۶۰ (۱٫۸۳٪)» and a 96×32 sparkline (no axes, aria-hidden, text alternative in the
    change line). Missing history → no sparkline.
14. `MarketSummary` gains `TradeValue` (sum of `TotalCapital` of the latest session over the mover universe, in rials;
    shown in billion tomans), `TradeValueAverage20` and `Breadth` (advancing, declining, unchanged among latest-session
    quotes). Two tiles: «ارزش معاملات سهام» with «▲/▼ X٪ از میانگین ۲۰ روز», and «مثبت / منفی» with a bar.
15. Movers: new list `TopByValue`; gainers and losers ordered by change % then by trade value, plus `GainersAtLimit` /
    `LosersAtLimit` counts (quotes at the day's range limit). Tabs «پرارزش‌ترین | بیشترین رشد | بیشترین افت», value tab
    first; a limit line «N نماد در سقف/کف دامنه» when N > 3.
16. All new fields are nullable/optional; the frontend hides a tile or line whose data is missing. Contract stays
    backwards compatible (phone `/m/market` uses the same endpoint).

### Slice D — conversation list
17. One `ConversationTitle` rule (Application) replaces both `BuildConversationTitle` copies. Title from the answered
    intent and subject: «‹موضوع› · ‹نماد/صندوق›» for symbol/fund answers, «فیلتر: ‹خلاصه›» for screeners, else the
    question trimmed to 60 characters on a word boundary with «…».
18. `Conversations` table gains `Kind` (string, nullable: Symbol, Fund, Screener, Statements, Options, Market, Help, General)
    and `IsSubstantive` (bool, default true). A conversation whose exchanges are all greeting/capability help answers
    has `IsSubstantive = false`; the first substantive exchange sets title, kind and the flag (title and kind are then
    fixed).
19. `GET /api/ai/v1/conversations` returns `kind` and omits non-substantive conversations except the one named by an
    optional `includeId` query (the open conversation). Limit range unchanged (1–100).
20. Migration: add the two columns; data step marks as not substantive the conversations with `MessageCount ≤ 2` whose
    title equals an F121 phrase (normalized). A read-only admin dry-run count (log line or admin endpoint) is run and
    reported before the deploy that applies it.
21. Desktop sidebar: search box («جستجو در گفتگوها», `Ctrl K` focuses it) filtering loaded titles; groups «امروز»،
    «دیروز»، «هفتهٔ گذشته»، «قدیمی‌تر» by Tehran date of `updatedAt`; icon per kind. Desktop loads 50 conversations.
    Phone `/m/history` gets the same grouping and icons (search there too).

## Data / Schema

- Conversation DbContext: `Conversations.Kind varchar(24) null`, `Conversations.IsSubstantive boolean not null default true`;
  index unchanged (list query filters by tenant/actor, ordered by `UpdatedAt`). Migration `Feature213ConversationKind`
  with the data step of FR-20.
- No schema change for Slices A–C.

## API

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| GET | `/api/v1/market/summary` (existing) | — | `MarketSummary` + `session`, `tradeValue`, `tradeValueAverage20`, `breadth`, `topByValue`, `gainersAtLimit`, `losersAtLimit`; index `changeValue`, `history[]` | additive |
| GET | `/api/ai/v1/conversations` (existing) | `limit`, `includeId?` | adds `kind` | hides non-substantive |
| GET | `/api/ai/v1/questions/catalog` (existing) | — | `isNew` semantics change | — |

## UI

As in the mockups. RTL, Persian digits, no horizontal scroll at 1024–1920 px desktop widths and phone 360 px; light and
dark themes.

## Non-Functional Requirements

- Summary query cost: the added queries (previous index value, 20-session history, latest-session trade sums, 20-day
  average) run once per cache fill, use the existing `(TradingInstrumentId, TradingDate)` indexes, and keep the summary
  build under 500 ms on prod-size data (measured on the local prod restore).
- Conversation list stays one query; no LLM call for titles.
- Rotation timer cleaned up on unmount; no layout shift when the placeholder changes.

## Acceptance Criteria

- [ ] AC-1 Technical topic chip shows a candlestick icon; a test fails if a catalog topic lacks an icon.
- [ ] AC-2 Empty composer is one row (≤ 64 px tall incl. padding) with a visible send button; Enter sends, Shift+Enter adds a line.
- [ ] AC-3 Placeholder rotates with watchlist symbols, pauses on focus, off with reduced motion.
- [ ] AC-4 Version link is in the account menu, not under the home composer.
- [ ] AC-5 Watchlist shows ≤ 5 rows without a scrollbar and a «همهٔ N نماد» link when N > 5.
- [ ] AC-6 Credit card reads «N اعتبار مانده» with «افزایش»; tone thresholds 20%/10% (unit tests).
- [ ] AC-7 Price changes use market tokens, not `--emerald`, in both themes (component tests + screenshots).
- [ ] AC-8 New headline and «همهٔ پرسش‌ها» link open the catalog; keyboard behaviour as before.
- [ ] AC-9 At most 2 topics are «تازه», only within 14 days (backend unit tests with fixed dates).
- [ ] AC-10 Session badge shows the right state for pre-open, open, lagging, after close, Thu/Fri and a weekday holiday (unit tests on the resolver and on the UI text).
- [ ] AC-11 Index rows show absolute change and sparkline from stored history; absent when history is missing.
- [ ] AC-12 Trade value tile and breadth tile match a SQL check on the local prod restore for one session.
- [ ] AC-13 «پرارزش‌ترین» tab lists the top 3 by trade value; ties at the limit are ordered by value and counted.
- [ ] AC-14 New conversations get short titles and a kind; greeting-only ones are hidden from the list except while open.
- [ ] AC-15 Dry-run count of old greeting-only conversations reported to the owner before the migration ships.
- [ ] AC-16 Sidebar groups by Tehran date, search filters titles, `Ctrl K` focuses search; phone history grouped.
- [ ] AC-17 Screenshots light/dark at 1440 and 1024 px (and phone 390 px where touched) show no horizontal scroll.

## Assumptions

- `DailyInstrumentTrades` rows for the current session are written intraday by the TSETMC direct feed; if not, the tile
  shows the last complete session with its date (verified on prod data during Slice C).
- The top-up target in the credit card is the same link the account menu uses today.
- Range-limit detection uses the instrument's daily price band where stored (F199 price bands); otherwise the max
  change % of the session.
