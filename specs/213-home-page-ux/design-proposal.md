# Feature 213 — Home page UI/UX pass (three columns)

**Status: Approved at Gate A by the owner on 2026-12-16 (card «تأیید با پیشنهادهای پیش‌فرض»: OQ-576–579 as recommended).**
Layers: frontend, backend, database · Area: AI, FinancialData, Conversations, cross-cutting.
Source: owner's three screenshots (2026-12-16) and the senior fintech UI/UX critique posted in the project chat.
Mockups (sample data): `mockups/home-light.png`, `mockups/home-dark.png` (1440×900, no horizontal scroll).
PRs go to `develop` only; no release tag (owner, 2026-12-16).

## 1. What exists today (discovery)

| Critique point | What the code has now |
|---|---|
| Headline «الان به چه پرسش‌هایی پاسخ می‌دهم؟» | `QUESTION_HEADLINE` from Feature 183 (owner-approved). The headline button opens the catalog. |
| «تازه» on 7 of 8 chips | Backend `AskableQuestionCatalog.IsNew`: a topic is new when any question was added in the last 30 days (OQ-349, owner answer 2026-12-04). No cap on how many topics. |
| Fixed placeholder | `prompt-input.tsx` hard-codes «مثلاً: روند فروش ماهانه شاراک…», `rows={2}` plus padding = tall box. |
| Technical analysis icon is «?» | Bug: `TOPIC_ICONS` in `new-chat-home.tsx` has no `technical` entry, so it falls back to `CircleHelp`. |
| Version line in the footer | `PromptInput showVersion` → `ReleaseVersionLink` (added with PR 192). |
| Index has no absolute change, no chart | `MarketSummary` carries only value + change %. `DailyIndexSnapshots` holds daily history (F199 backfill), so a 20-session daily sparkline and the absolute change are computable. Intraday index history is **not** stored. |
| Market value traded | Not in the summary. `DailyInstrumentTrades.TotalCapital` per instrument per session exists; MarketPulse already sums it (`CalculateTransactionValue`) but Pulse is a plan-gated admin feature. |
| Market open/closed | Frontend guesses from quote freshness (`marketSessionStatus`). Backend has `MarketPulseCalculator.ResolveSession` (pre-open / open / intermission / closed / Thu-Fri holiday, F207 hours). Official holidays are not known; quote freshness covers them. |
| Movers all +3% | `MarketMoverRanking` sorts by change %; with a ±3% range many symbols tie at the limit. |
| Real-money flow, buy/sell queues | **No data** in the system (no TSETMC client-type or order-book ingestion for the whole market). `RealMoneyFlow` is a null placeholder. |
| Watchlist inner scroll | `context-panel.tsx` renders all rows in an `overflow-y-auto` box. Rows already open the symbol menu (starts a chat). |
| Brand green = gain green | `SignedChange`/`ChangePill` use `text-emerald` (the brand token). |
| Conversation titles | `BuildConversationTitle` = first message cut to 80 chars (duplicated in two classes). Greetings and «چی بپرسم» create normal conversations. No grouping, no search, no kind. |
| Credit card «۸۲۵ از ۲٬۶۰۰», yellow bar | `toneForPercentage`: warning below 50%, danger below 20%. No top-up button in the card. |
| Three equal columns | Market column is already collapsible (rail mode, remembered). |
| Icon-only top bar | Owner's own decision 2026-12-08 (PR 90): icon-only with hover hints. |

## 2. Proposal by slice (ordered by impact ÷ cost)

### Slice A — frontend quick wins (no backend, no migration)
1. **Technical icon**: candlestick (`ChartCandlestick`) for `technical`; a test that every catalog topic id has an icon.
2. **Composer**: one row that grows to 6 lines; send button always visible (outlined emerald when empty, filled when text); hint line under the box «Enter ارسال · Shift+Enter خط جدید». Placeholder rotates every 8 s through catalog examples with the user's watchlist symbols put in («روند فروش ماهانهٔ شگل»); stops while the box has focus; no rotation with reduced motion. `@` symbol autocomplete → backlog.
3. **Footer**: keep only the disclaimer; «نسخهٔ x.y.z · تاریخچهٔ نسخه‌ها» moves into the account menu (one row at its bottom).
4. **Watchlist**: no inner scroll; first 5 symbols, then «همهٔ N نماد ←» to `/followed-symbols`. Count in the title «دیده‌بان (۸)».
5. **Credit card**: «۸۲۵ اعتبار مانده» large, «از ۲٬۶۰۰ · تا تاریخ» small, an «افزایش» button (same target as today's top-up / TahlilApp plans link). Bar stays brand green above 20%, gold 10–20%, red below 10% (shared `credit-progress.ts`, so phone follows).
6. **Market colors**: new tokens `--market-up` / `--market-down` (+ soft tints) in light and dark, used by `SignedChange`, `ChangePill`, breadth bars and sparklines. Brand emerald stays for actions only. Direction keeps ▲/▼ besides color.
7. **Market column weight**: smaller index type (20/16 px instead of today's large figures), column title «بازار».

### Slice B — headline and «تازه» (small backend change)
8. **Headline**: «دربارهٔ هر سهم، صندوق یا کل بازار بپرس» as the h1; under it «۳۲ پرسش در ۸ موضوع · همهٔ پرسش‌ها ▾» opens the same catalog. Changes an F183 decision → **OQ** below.
9. **«تازه»**: a topic is new for **14 days** after its newest question, and at most **2** topics carry the mark (newest first). Catalog summary line follows. Changes OQ-349 → **OQ** below. Telegram/Bale menus use the same flag, so they follow automatically.

### Slice C — market status, value traded, better movers (backend, no migration)
10. **Session badge** in the column header: dot + «باز · ۱۱:۴۲», «پیش‌گشایش», «بسته · آخرین معامله چهارشنبه». Backend adds `Session { State, LastDataAtUtc, LastTradingDate }` to `MarketSummary`; state from `ResolveSession` (moved next to `TehranMarketHours` in Domain so Pulse and Summary share one owner), downgraded to «بسته» when no quote is from today (covers official holidays). Replaces «به‌روزرسانی ۶ ساعت پیش» + «داده‌های امروز با تأخیر…» with one line; if data lags in open hours: gold dot «باز · داده ۱۰:۵۰».
11. **Index rows**: absolute change «▲ ۱۸۶٬۵۶۰ (۱٫۸۳٪)» and a 20-session daily sparkline (from `DailyIndexSnapshots`). Named clearly as daily, not intraday.
12. **Two tiles**: «ارزش معاملات سهام» for the latest session (sum of `TotalCapital` over the same listed-company universe as movers) with «▲ ۱۸٪ از میانگین ۲۰ روز»; «مثبت / منفی» breadth with a bar (from latest quotes).
13. **Movers tabs**: «پرارزش‌ترین | بیشترین رشد | بیشترین افت». Value is the default tab. In gain/loss, ties at the range limit are ordered by value traded, with one line «۴۷ نماد در سقف دامنه».
14. Summary cache stays as today; all new fields nullable, the frontend hides a tile whose value is null.

### Slice D — conversation list (backend + migration)
15. **Grouping** «امروز / دیروز / هفتهٔ گذشته / قدیمی‌تر» (Tehran dates) and a **search** box over titles (client-side on the loaded list, limit raised to 100). `Ctrl K` focuses it.
16. **Short titles**: deterministic, from the answered intent and subject, e.g. «روند فروش ماهانه · فولاد», «تحلیل تکنیکال · تماوند», «فیلتر: …», «سهامداران عمده · شپنا»; falls back to the trimmed question. No LLM call (no cost, no latency). One `ConversationTitle` owner replaces the two copies of `BuildConversationTitle`.
17. **Kind icon** per row (symbol, fund, screener, market, statements, help) from a new `Kind` column.
18. **Empty conversations**: an exchange answered as greeting / capability help (`assistant_help`) marks the conversation `IsSubstantive = false`; the list hides it unless it is the open one. The first substantive question later sets the title and the flag. Existing rows: a migration marks as not substantive the conversations of ≤ 2 messages whose title is one of the F121 phrases («سلام»، «چی بپرسم؟»…); **dry-run count first** → OQ.
19. Phone history (`/m/history`) gets the same titles, hiding and grouping.

### Not proposed / deferred
- **Labels on the top icon bar**: conflicts with the owner's 2026-12-08 decision (icon-only + hover hints). Kept as is unless the owner reopens it.
- **Real-money flow, buy/sell queues**: need new market-wide data ingestion (TSETMC client type, order book). Backlog item with its own discovery.
- **Market column as a thin strip above the chat**: Slice A/C already lighten it and it collapses; revisit after use.
- **Intraday index chart**: needs intraday storage; daily sparkline instead.

## 3. Risks and assumptions
- `DailyInstrumentTrades` for today may arrive only after the close; then «ارزش معاملات» shows the last complete session with its date. Assumption to verify on prod data at Gate B.
- New color tokens touch every answer card that uses `SignedChange`; screenshots of the main cards in both themes are part of verification.
- Hiding conversations must never hide the one the user is in, or one with a real answer.

## 4. Open questions for the owner
- **OQ-A** Headline: switch to «دربارهٔ هر سهم، صندوق یا کل بازار بپرس» with a «همهٔ پرسش‌ها» link (recommended), or keep the F183 headline.
- **OQ-B** «تازه»: 14 days and at most 2 topics (recommended), or keep 30 days without a cap.
- **OQ-C** Old greeting-only conversations: hide by migration after a dry-run count (recommended), or hide only new ones.
- **OQ-D** Order: A → C → D → B (recommended; B is small and can ride with A once OQ-A/B are answered).

## 5. Delivery
Four PRs to `develop`, one per slice, each with tests (Vitest for UI logic, xUnit for title/kind rules, session state, value traded, mover ordering), screenshots light/dark at 1440 and 1024 widths. CHANGELOG lines under [Unreleased]; no tag.
