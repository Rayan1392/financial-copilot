# User Story: Major Shareholders Answers («سهامداران عمدهٔ {نماد}»)

## Feature Folder

`182-major-shareholders-answers`

## Layers / Area

Layers: backend · frontend · telegram-gateway (text answer only)
Area: AI · FinancialData · Conversations

## Priority

P1

## Complexity

L

## Depends On

- 181-tsetmc-major-shareholders (stored lists and domain types; implemented on `develop` before 182 starts)
- 178-chat-question-understanding (released)
- 180-fund-holders-answers (released; its fixed rules and its card plumbing are the pattern, and its routing must stay unchanged)

## References

- `specs/182-major-shareholders-answers/design-proposal.md` (approved at Gate A on 2026-12-03) and `mockup.html` (the approved look, sample data)
- `specs/181-tsetmc-major-shareholders/user-story.md` — requirement 5 (dating of a snapshot), the tables
- `specs/180-fund-holders-answers/user-story.md` — the same chat path for another card
- `specs/POLICY-V1-FREEZE.md` — V2 path only
- `docs/domain-glossary.md` — terms: major shareholder, shareholding snapshot, holder change (Feature 181); new: change set, entry to the list, exit from the list
- `docs/ui-copy-glossary-fa.md` — Persian wording
- Data model: `FinancialIngestionDbContext` — `MajorShareholderSnapshotRow`, `MajorShareholderHoldingRow`, `MajorShareholderSyncRunRow`, `TradingInstrumentRow`
- Domain (Feature 181): `ShareholderName`, `MajorShareholding`, `ShareholdingComparison.Compare`, `HolderChange`, `HolderChangeKind`, `OrdinaryShareIsin`
- Chat path: `ConversationDialogueGate.PrepareAsync` (`ConversationTaskStateContracts.cs`), `InitialConversationalCapabilityCatalog`, `CapabilityExecutionRoutes` (`ConversationalCapabilityContracts.cs`), `ChatCapabilityAvailability`, `FundHoldersIntentRules`, `FundHoldersMatcher`, `FundHoldersCapabilityExecutor`, `FundHoldersBillingPolicy`, `PersianRequestWords`, `OptionComparisonIntentRules.Tokens`
- Prices: `IRawDailyPriceReader`, `DailyPricePoint.ClosingPrice` (rial)
- Frontend: `fund-holders-card.tsx`, `message-list.tsx`, `answer-actions.tsx`, `use-answer-image.tsx`, `answer-share-frame.tsx`, `answer-image.ts`, `symbol-prompts.ts`, `use-capability-availability.ts`
- `specs/181-tsetmc-major-shareholders/changes/history-backfill/user-story.md` — requirement 19 (the `ProviderDate` case of requirement 10 here; approved with that change's Gate A on 2026-12-03)
- Open questions: OQ-333 – OQ-343 (answered at Gate A, as proposed)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user,
I want to ask for the major shareholders of a share in my own words and see the latest list with who bought, who sold and how many shares,
so that I can follow the large holders of a company and share what changed as a picture.

## Business Context

Feature 181 stores the list of holders with 1% or more of every listed share after each trading day. Traders follow these lists every day («سهامداران درصدی»). This feature makes the stored data an answer in the chat, on the web and in Telegram, and a picture sized for Instagram, which also carries Sapio's name to new readers.

## Scope

- Routing of shareholder questions about one share: fixed rules first, then the Feature 178 model.
- A card with the latest list and the changes (latest change, 7, 30 and 90 days), for phones and wide screens.
- Pictures: changes only, the whole card, an Instagram post (4:5) and an Instagram story (9:16).
- A text answer for Telegram and history.
- Switch, credits, log line, a symbol menu shortcut.

## Out Of Scope

- The reverse question, holder → companies (OQ-342 → `specs/backlog.md`).
- A threshold other than 1% (OQ-343 → backlog).
- Several picture pages (carousel), pictures in Telegram, a history chart per holder, alerts (→ backlog).
- Reading TSETMC at answer time; backfill of earlier lists (a change of Feature 181, OQ-339).
- Funds, rights and options as the asked symbol.
- A starter card (OQ-341).

## Functional Requirements

### Routing

1. **Fixed rules** (`MajorShareholdersIntentRules.TryMatch`, V2 only). A message matches when all of these hold:
   - it is at most 120 characters and has at least one **anchor** word;
   - it has no fund word («صندوق», «صندوقها», «صندوقهای», «صندوقهایی», fund, funds);
   - after removing the anchor, qualifier, change, question, request, filler and window words, the words left are either none, or 1 – 4 neighbouring words with no «و» / «یا» / and / or among them;
   - it has no digit outside the 1% phrase and a window phrase.
2. **Word lists** (normalized tokens; one owner, `MajorShareholdersIntentRules`):
   - Anchor: سهامدار، سهامداران، سهامدارها، سهامدارا، سهامدارای، سهامدارن، سهامدارانش، سهامداراش؛ the pairs «سهام دار»، «سهام داران»، «سهام دارها»؛ مالک، مالکان، مالکین، مالکیت؛ «ترکیب سهامداری»، «ترکیب سهامداران»، «ساختار سهامداری»، «ساختار مالکیت»؛ درصدیها، and «درصدی» followed by «ها» / «های»؛ shareholder, shareholders, holders, owners, ownership.
   - Qualifier: عمده، اصلی، بزرگ، بزرگترین، کلان، درصدی، حقوقی، حقیقی، major, main, top, largest؛ the 1% phrase: an optional «بالای / بالاتر از / بیش از / بیشتر از / حداقل» + «یک / ۱ / 1» + «درصد / درصدی / ٪ / %».
   - Change: تغییر، تغییرات، تغییری، جابجایی، خرید، فروش، خریدند، خریده، خریدن، خریدار، خریداران، فروختند، فروخته، فروختن، فروشنده، فروشندگان، ورود، وارد، خروج، خارج، افزایش، کاهش، اضافه، کم، زیاد، بیشتر، کمتر، جدید، تازه.
   - Question: کیست، کیه، کیا، کیان، کی، کسی، کسانی، کدام، کدوم، کدامها، کدوما، کدامند، چیست، چیه، چی، چه، چند، چندتا، چقدر، who, which, what.
   - Request: `PersianRequestWords`, and نشان، نمایش، فهرست، لیست، بده، بنویس، کن، کنید، هستند، هستن، هست، است، اند، دارد، داره، دارند، دارن، بوده، شده، شدند، کرده، کردند، لطفا، list, show.
   - Filler: سهم، سهام، نماد، شرکت، از، به، در، را، ی، ها، های، این، آن، برای، مال، آخرین، اخیر، فعلی، امروز، دیروز، یا، و (the last two only between words of these lists, never next to a share word).
   - Window: «۷ روز»، «هفت روز»، «هفته»، «یک هفته» → 7; «۳۰ روز»، «سی روز»، «یک ماه»، «ماه» → 30; «۹۰ روز»، «نود روز»، «سه ماه» → 90; each may be followed by «اخیر» / «گذشته».
3. **The share of a fixed match** (`MajorShareholdersMatcher`). With share words: the entity resolver must match them **exactly** to one company, or to several exact candidates (the existing clarification then asks which one); otherwise there is no match. A share word that is the alias of a fund in the fund alias catalog is no match. With no share words («سهامداران عمده», «سهامدارانش»): the match carries no entity, and the symbol is filled as for any capability with a required symbol (the conversation's active symbol, else the existing clarification question).
4. **Place in the gate.** The matcher runs in `ConversationDialogueGate.PrepareAsync` after the fund portfolio matcher and before the peer comparison and sales-report rules, only on V2, only when no earlier matcher matched, the message is not an insight explanation, and the switch (requirement 21) is on. A match builds the interpretation with no model call.
5. **The model.** Registry capability `major_shareholders` (route `major_shareholders`, enabled, not `GateRoutedOnly`): required slot `symbol`; optional `period` and `metricSet`; `PromptOperations` `list`, `changes`, `buyers`, `sellers`, `entries`, `exits`. Its aliases and examples name the TSETMC list of holders with 1% or more and at least: «فولاد دست کیه؟», «بزرگ‌ترین مالک فملی کیست؟», «کی داره فولاد می‌فروشه؟». The alias of `fund_holders` is not changed.
6. **The request.** `MajorShareholdersRequest(View, Window)` travels in `metricSet`. View: `changes` when the operations name `changes`, `buyers`, `sellers`, `entries` or `exits`, or the message has a change word; otherwise `list`. Window: the named window, else `latest`. An unknown operation is ignored.
7. **Unchanged routes.** Every message in the collision table of the design proposal keeps the route named there.

### Data

8. **Instrument.** The company of the resolved entity → its active instruments whose ISIN satisfies `OrdinaryShareIsin.Matches` → the one with the newest snapshot (ties: the lowest instrument code). No such instrument → outcome `NotAListedShare`. Instruments without any snapshot → outcome `NoSnapshot`.
9. **Latest list.** The newest snapshot of that instrument: holders in stored order (largest first) with display name, key, shares and percent; totals `holderCount`, `totalPercent` and `othersPercent` = max(0, 100 − total).
10. **Dates.** *(Changed by change 181 `latest-session-date`, BUG-102: the answer is dated by the as-of day, the later of this display date and the snapshot's `ConfirmedThrough`.)* A snapshot's date for window arithmetic is `ObservedOn`. Its display date is the `AfterSession` of its sync run when present («پس از معاملات …»), otherwise `ObservedOn` («دریافت‌شده در …»). A snapshot with a `ProviderDate` (stored by Feature 181's change `history-backfill`, where `ObservedOn` is the session the list follows) is shown as «پس از معاملات {ObservedOn}»; until that change is on `develop` the column does not exist and this case is left out. `trackedSince` is the `ObservedOn` of the oldest snapshot of the instrument.
11. **Change sets** *(Changed by change 181 `latest-session-date`, BUG-102: window bases count back from the as-of day; `latest` compares with the newest list itself, empty, when the latest session confirmed it unchanged; card schema version 2 adds `lastChange`.)* (`ShareholdingChangeSet`, built with `ShareholdingComparison.Compare(base, current)`; `Unchanged` rows are left out):
    - `latest`: base = the snapshot before the newest. Absent when the instrument has one snapshot.
    - `d7`, `d30`, `d90`: base = the newest snapshot with `ObservedOn` ≤ newest `ObservedOn` − N days. When there is none and an older snapshot than the newest exists, base = the oldest snapshot and the set is `partial`. Absent when the instrument has one snapshot.
    - Each item: key, name, kind, previous and current shares and percent, `sharesDelta`, `percentDelta`. For `Entered` and `Left` the deltas are null (the earlier or later holding below 1% is unknown).
    - Totals: `bought` and `sold` (holders, shares, value) over `Increased` and `Decreased`; counts of `Entered` and `Left`.
    - Order: `Increased` and `Entered` first, then `Decreased` and `Left`; inside each group by |`sharesDelta`| (for entries and exits by the shares held), largest first.
12. **Capital change guard** (`CapitalChangeGuard`). Implied share count of a list = sum of shares ÷ sum of percent × 100. When the two lists of a change set differ by more than 0.5% (1% when either list has fewer than three holders, where rounding of the percent weighs more), the set is `capitalChanged`: items carry `percentDelta` only (kinds from the sign of `percentDelta`, rows with |`percentDelta`| < 0.01 left out), no `sharesDelta`, no value, no bought and sold share totals.
13. **Approximate value.** *(Changed by change 181 `latest-session-date`, BUG-102: the price is taken on or before the as-of day.)* For each `Increased` / `Decreased` item of a set that is not `capitalChanged`: |`sharesDelta`| × `ClosingPrice` ÷ 10 (Toman), where the price is the newest stored daily row of the instrument on or before the newest snapshot's display date, not older than 7 days before it. No such row → no value in that set.
14. **Bounds.** At most four snapshots with their holdings are read per answer (newest, previous, and the bases of the windows that differ). No outbound call.

### Answer

15. **Card payload** `MajorShareholdersCard` (schema version 1): symbol, company name, view, window, the dates of requirement 10 (ISO and Jalali text), totals, holders, change sets, and for each change set its base and current dates, `partial`, `capitalChanged` and the price date used. A window asked for but absent falls back to `latest`, and the card opens on what exists.
16. **Outcomes without a card** (one sentence each, free):
    - `NotAListedShare`: «این پاسخ فعلاً برای سهم‌های بورس و فرابورس داده می‌شود.»
    - `NoSnapshot`: «برای {نماد} هنوز فهرست سهامداران عمده ثبت نشده است.»
    - Symbol missing: the existing clarification question.
17. **Text answer** (`MajorShareholdersTextComposer`, for Telegram, history and copy): the title and date line; the five largest holders with percent and «و n سهامدار دیگر»; the changes of the asked window, at most six, as «خرید / فروش / ورود به فهرست / خروج از فهرست» with share counts (percentage points when `capitalChanged`); «تغییری ثبت نشده است» when there is none; the source line. No advice wording.
18. **Card on screen** — as in `mockup.html`:
    - header (title, company name, date line); ownership bar with its legend; four tiles («خرید», «فروش», «ورود به فهرست», «خروج از فهرست») for the window on screen;
    - a two-segment switch «تغییرها (n)» / «همهٔ سهامداران (n)», opened on the payload's view;
    - «تغییرها»: window chips for the sets the payload has («آخرین تغییر», «۷ روز», «۳۰ روز», «۹۰ روز»), two groups «خرید و ورود» and «فروش و خروج», each row with icon, full name, word and «قبل ← بعد» percent, signed share count and value; the base date line («نسبت به فهرست …»; for a `partial` set «از … که پایش این نماد شروع شد»);
    - «همهٔ سهامداران»: rank, name, percent, share count, bar relative to the largest holder, a change pill from the window on screen; holders that left listed last, muted;
    - states: one snapshot only («فهرست این نماد از … پایش می‌شود و تا امروز تغییری نداشته است»), a window with no change, `capitalChanged` («تعداد سهام شرکت در این فاصله تغییر کرده است؛ تغییرها بر پایهٔ درصد مالکیت نشان داده می‌شود»);
    - footer: source, the entry / exit note, the value note when a value is shown.
    - Narrow card (< 640 px, container query): two-line rows, names wrap in full, no sideways scroll, tiles 2 × 2, touch targets ≥ 44 px. Wide card: the list is a table (# · سهامدار · درصد · تعداد سهم · تغییر تعداد · ارزش تقریبی), tiles in one row.
    - Units: share counts as «میلیون سهم» / «میلیارد سهم» with at most two decimals (full count in the title attribute), percent with two decimals, value in «میلیارد تومان» with one decimal («میلیون تومان» below one billion), Persian digits, tabular figures.
19. **Pictures.** The answer offers four formats; with more than one format the «کپی تصویر» and share buttons open a menu to choose:
    - «فقط تغییرها» (default; 560 CSS px wide): header, tiles and the «تغییرها» view of the window on screen, footer;
    - «کل کارت» (560 wide): header, bar, tiles, the full list with pills, footer;
    - «پست اینستاگرام» (540 × 675 CSS px, drawn at 2× → 1080 × 1350) and «استوری اینستاگرام» (540 × 960 → 1080 × 1920): the poster (`MajorShareholdersPoster`) — Sapio's name and the date, «تغییر سهامداران عمده», the symbol, total «خرید» and «فروش» boxes, at most 6 (post) or 8 (story) change rows in the order of requirement 11 with names on at most two lines, «و n تغییر دیگر در ساپیو» when rows are left out, and the line «منبع: TSETMC · توصیهٔ خرید یا فروش نیست» with the site host. In the story the top and bottom 13% hold no text.
    - No controls in any picture. With no change in the window on screen the three change formats are disabled with «تغییری برای تصویر نیست». The picture follows the theme on screen. File names: `سهامداران-عمده-{نماد}-{تاریخ}[-تغییرها|-پست|-استوری].png`.
    - Other answers keep their single picture and their buttons unchanged.
20. **Shortcut.** The symbol menu offers «سهامداران عمده {نماد}» when the availability endpoint reports `majorShareholders`.

### Switch, credits, log

21. **Switch.** `MajorShareholdersAnswers:Enabled` (default false). Off → the fixed rules match nothing, the capability is unavailable with reason `major_shareholders_unavailable` («پاسخ سهامداران عمده در حال حاضر فعال نیست.»), and the availability endpoint reports `majorShareholders: false`.
22. **Credits.** A card with at least one holder settles at 1 credit (completion status `MajorShareholdersAnswered`) in every usage-based mode. Outcomes without a card are free. Changing view, window or picture format makes no request.
23. **Log.** One structured line per answer: symbol, view, window, outcome, holder count, change count, `capitalChanged`, duration, correlation id. No user text.

## Data / Schema

No new table and no migration. Read-only use of `MajorShareholderSnapshots` (unique index `(InstrumentCode, ObservedOn)`), `MajorShareholderHoldings` (index `SnapshotId`), `MajorShareholderSyncRuns` (by id, for `AfterSession`) and `TradingInstruments` in `FinancialIngestionDbContext`.

## API

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| POST | `/api/ai/v1/query` (existing) | unchanged | adds `majorShareholdersCard` (null when absent) | also in stored assistant content and the admin chat history |
| GET | `/api/ai/v1/capabilities/availability` (existing) | — | adds `majorShareholders: boolean` | requirement 21 |

## AI Query Path

V2 only. Capability `major_shareholders`, route `major_shareholders`, executor `MajorShareholdersCapabilityExecutor` (no model, no provider call). Data requirements: `canonical_company_identity`, `tsetmc_major_shareholder_snapshots`. Missing data → the sentences of requirement 16. Unsupported wording → the route the message has today.

## UI

- `components/app/major-shareholders-card.tsx`, `major-shareholders-poster.tsx`; types and wording in `lib/chat/major-shareholders.ts`; no server function imported by the card.
- Telegram: the text answer of requirement 17.
- RTL; colour never the only signal (icon and word); the switch is a tab list reachable by keyboard; the ownership bar has a text label; `prefers-reduced-motion` respected; AA contrast in both themes.

## Non-Functional Requirements

- The answer reads stored data only: two bounded steps (instruments of the company; at most four snapshots with holdings and their runs' `AfterSession`), plus one daily price row. Cancellation honoured.
- The matcher never throws into the gate: a catalog failure means no match.
- Domain and application code free of EF, HTTP and API types; the reader and the price adapter in Infrastructure.
- Tests use fakes; no live model or TSETMC call.

## Acceptance Criteria

- [ ] AC-01 Every example of the design proposal's "Examples tier 1 accepts" list matches the fixed rules with the expected view and window, including the half-space, Arabic-letter and digit variants (unit tests).
- [ ] AC-02 Every row of the collision table keeps its route: fund word, no anchor, unknown word, two shares, reverse question, bare symbol, typo (unit tests on the rules and on the gate with the earlier and later matchers).
- [ ] AC-03 With the switch off, no message matches, the capability is unavailable with `major_shareholders_unavailable`, and the availability endpoint reports false (unit + HTTP tests).
- [ ] AC-04 A model proposal of `major_shareholders` with and without operations produces the card with the expected view; a message without a share asks the existing clarification question (unit tests with a fake proposal provider).
- [ ] AC-05 Change sets: `latest` and each window choose the base of requirement 11, mark `partial`, leave out unchanged holders, order and total as specified; one snapshot gives no set (unit tests).
- [ ] AC-06 The capital change guard marks a set whose implied share counts differ by more than 0.5% and the set then carries percentage points only; a set with ordinary trades is not marked (unit tests, including a holder near 1%).
- [ ] AC-07 Values use the closing price on or before the display date and are absent without a price or for a `capitalChanged` set (unit tests).
- [ ] AC-08 The reader returns the newest, previous and window-base snapshots of the right instrument for a company with two ordinary-share instruments, with `AfterSession` from the run (PostgreSQL integration test).
- [ ] AC-09 `/api/ai/v1/query` returns the card for a fixed-rule question, charges 1 credit, charges nothing for `NoSnapshot` and `NotAListedShare`, and stores the card in history (HTTP integration tests).
- [ ] AC-10 The text answer lists the five largest holders and the changes as specified, and uses percentage points for a `capitalChanged` set (unit tests).
- [ ] AC-11 The card shows both views, the window chips the payload has, every state of requirement 18, the table on a wide container, and no sideways scroll at 375 px (frontend tests).
- [ ] AC-12 The four picture formats draw what requirement 19 says: sizes 560 wide, 540 × 675 and 540 × 960, row limits with «و n تغییر دیگر در ساپیو», disabled formats without changes; answers of other kinds still have one picture and no menu (frontend tests).
- [ ] AC-13 The symbol menu shows «سهامداران عمده {نماد}» only when the endpoint reports the answer available (frontend test).
- [ ] AC-14 Architecture tests stay green.
- [ ] AC-15 Owner check after release: on a phone, the post and story pictures of a real symbol open in Instagram's share sheet, are 1080 × 1350 and 1080 × 1920, and read well; ten free wordings of the owner's choice reach the card through the model.
- [ ] AC-16 Owner check on production data before the switch is turned on: the symbols with a `capitalChanged` set and three symbols with a known recent capital increase show no «خرید / فروش» for it (OQ-335).

## Assumptions

- Feature 181 keeps the names and tables it has on `develop` on 2026-12-03 (`ShareholdingComparison.Compare`, `MajorShareholding`, `ObservedOn`, `AfterSession` on the run); checked again when 182 starts.
- TSETMC percents have two decimals, so the thresholds of requirement 12 (0.5%, and 1% for short lists) are above the rounding error of the sums; confirmed on production data with AC-16.
- The gate fills a required symbol from the conversation's active symbol for a gate-built interpretation without an entity, as it does for other capabilities; if it does not, such messages get the clarification question (still correct, less convenient), recorded as a backlog row.
- The daily price rows of `IRawDailyPriceReader` are present for the listed shares on production (they feed the option analytics and the gauge card).
- Until Feature 181 has a backfill (OQ-339), most shares have one snapshot at release and show the «از … پایش می‌شود» state.
