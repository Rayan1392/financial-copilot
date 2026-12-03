# Design Proposal: Major Shareholders Answers («سهامداران عمدهٔ {نماد}»)

Status: Gate A: Approved by Kamran on 2026-12-03, with the proposals of OQ-333 – OQ-343

## Gate A Record (2026-12-03)

- Approved as proposed, with OQ-333 – OQ-343 as proposed.
- Planning refinements recorded in `user-story.md` (no change to the approved scope):
  - The capital change guard compares the sum of shares ÷ the sum of percent of each list, not the median per holder: one holder near 1% carries a rounding error of up to 0.5% by itself, the sums do not.
  - Feature 181 was implemented with other type names than this proposal used (`ShareholderList`, `MajorShareholding`, `ShareholdingComparison.Compare`, `HolderChange`, `OrdinaryShareIsin`); the story uses the real names.
  - A message with a shareholder word and no share («سهامداران عمده», «سهامدارانش») is matched by the fixed rules too, so the symbol comes from the conversation or the existing clarification question.

## Feature Folder

`182-major-shareholders-answers`

## Layers / Area

Layers: backend · frontend · telegram-gateway (text answer only)
Area: AI · FinancialData · Conversations

## Priority / Complexity

P1 (owner to confirm, OQ-333) · L

## Depends On

- 181-tsetmc-major-shareholders — the stored snapshots (`MajorShareholderSnapshots`, `MajorShareholderHoldings`, `MajorShareholderSyncRuns`) and the domain types `ShareholdingSnapshot`, `ShareholdingComparison`. Gate B approved on 2026-12-03, not implemented yet. 182 can be planned now; it cannot be implemented before 181 is done.
- 178-chat-question-understanding — the model's interpretation and the capability registry.
- The answer picture pipeline (`useAnswerImage`, `AnswerShareFrame`, `answer-actions.tsx`) of the 159 / 125 / 179 / 180 picture changes.

## Goal

A user asks in their own words for the major shareholders (1% or more) of one share and gets a card with:

- the latest list (holder, percent, share count);
- what changed: who bought, who sold, how many shares, who entered the list and who left it;
- a picture of the changes only, and pictures sized for Instagram (post and story).

The mockup of the proposed card is in `specs/182-major-shareholders-answers/mockup.html` (sample data), published for review at https://claude.ai/artifact/GNdz8M11Jb3fDnqDyX9gLK.

## Discovery

- **Data (Feature 181).** One snapshot per instrument and day, stored only when the list changed, holding the whole list of that day. A snapshot is dated with the Tehran date of the read (`ObservedOn`); the session it follows (`AfterSession`) is on its sync run. The holder is identified by a normalized name key; TSETMC gives no holder id. 181 covers active ordinary shares (ISIN `IRO…`), one per ISIN. No history before the first run (backfill is in 181's backlog).
- **No conflict in today's rules.** In the backend the word «سهامدار» appears in one place only: `FundHoldersIntentRules.HoldWords` (Feature 180), where it counts only next to a fund word. No capability answers a shareholder question today; the frontend has no such text.
- **Gate order** (`ConversationDialogueGate.PrepareAsync`): valuation gauges → option analytics → option comparison → production/sales → fund portfolio → peer comparison → explicit sales report → bare symbol → technical analysis → unavailable topic → help → mistyped bare symbol → the model (Feature 178) → Feature 180 fallback rules.
- **Words that other rules own.** «فروش» and «خرید» start the sales-report and option rules; «تغییرات» is a filler of the fund portfolio rules. A shareholder question that contains them must be matched before the sales-report rules.
- **Half-space.** `QueryNormalization` turns a half-space into a space, so «سهام‌داران» arrives as «سهام» + «داران».
- **Closest precedent.** Feature 180 (`fund_holders`): a registry capability the model can choose, fixed rules as a fallback, an executor that builds a typed card with no model call, a text composer for Telegram, a switch in `ChatCapabilityAvailability`, one credit per card (`FundHoldersBillingPolicy`), and the card passed through the same contracts (`AiFacadeContracts`, workflow messages, `MessagePersistenceFunction`, `EfCoreAdminChatHistoryQueries`).
- **Pictures today.** One picture per answer: the card rendered again off-screen at a fixed width (560 or 800 CSS px, drawn at 2×), height by content, with Sapio's name line under it. `variant` redraws for another view. There is no fixed-ratio picture and no choice between pictures.

## Proposed Design

### 1. Routing: three tiers

| Tier | When | Cost |
|---|---|---|
| 1. Fixed rules (new gate matcher, V2 only) | The message has a shareholder word, names exactly one share, and every other word is in the lists below. | No model call. |
| 2. The model (Feature 178) | Any other wording. New registry capability `major_shareholders`, not `GateRoutedOnly`, with Persian examples and operations. | The one interpretation call every 178 question has. |
| 3. Neither | The message keeps the route it has today. | — |

The matcher runs after the fund portfolio matcher and before peer comparison and the sales-report rules. It returns nothing when the switch is off, so nothing changes until the owner turns the feature on.

**Rule of tier 1.** All of these hold:

1. at least one **anchor**;
2. no fund word («صندوق», «صندوق‌ها», fund) — those questions stay with Feature 180;
3. the words left after removing the lists below are 1 – 4 neighbouring words that the entity resolver matches **exactly** to one company (two exact candidates → the existing «کدام یک؟» clarification);
4. no «و» / «یا» between two names, no number except the 1% phrase and a window, message length ≤ 120.

An unknown word («سود», «مجمع», «بخرم», «حقوق») makes the rule fail, so the message goes to tier 2 or keeps its route. This is what keeps «حقوق مالکانه فولاد» with the balance sheet and «سهامداران عمده فولاد را بخرم؟» with the advice refusal.

**Word lists** (normalized form; each list is one owner in `MajorShareholdersIntentRules`):

| List | Words |
|---|---|
| Anchor | سهامدار، سهامداران، سهامدارها، سهامدارا، سهامدارای، سهامدارن؛ split forms سهام دار / سهام داران / سهام دارها؛ مالک، مالکان، مالکین، مالکیت؛ «ترکیب سهامداری»، «ترکیب سهامداران»، «ساختار سهامداری»، «ساختار مالکیت»؛ درصدی‌ها / درصدیها / «درصدی های»؛ shareholder, shareholders, holders, owners, ownership |
| Qualifier | عمده، عمدهٔ، اصلی، بزرگ، بزرگترین، کلان، درصدی، «یک درصدی»، حقوقی، حقیقی؛ «بالای / بالاتر از / بیش از / بیشتر از / حداقل» + «یک / ۱ / 1» + «درصد / ٪ / %»؛ major, main, top, largest |
| Change (opens the card on «تغییرها») | تغییر، تغییرات، تغییری، جابجایی، جابه‌جایی، خرید، فروش، خریدند، خریده، خریدن، خریدار، خریداران، فروختند، فروخته، فروختن، فروشنده، فروشندگان، ورود، وارد، خروج، خارج، افزایش، کاهش، اضافه، کم، زیاد، بیشتر، کمتر، جدید، تازه |
| Question | کیست، کیه، کیا، کیان، کی، «چه کسی»، «چه کسانی»، کدام، کدوم، کدامها، کدوما، کدامند، چیست، چیه، چی، چند، چندتا، چقدر؛ who, which, what |
| Request and verb | نشان، نشون، نشونم، نمایش، فهرست، لیست، بده، بدین، بدهید، بنویس، بگو، بهم، میخوام، میخواهم، ببینم، بیار، بفرست، کن، کنید، هستند، هستن، هست، است، اند، دارد، داره، دارند، دارن، بوده، شده، شدند، کرده، کردند، لطفا، and `PersianRequestWords` (already shared) |
| Filler | سهم، سهام، نماد، شرکت، از، به، در، را، رو، ی، که، این، آن، برای، مال، آخرین، اخیر، فعلی، الان، امروز، دیروز |
| Window | «۷ روز»، «هفته»، «یک هفته»، «هفته اخیر» → 7 days؛ «۳۰ روز»، «یک ماه»، «ماه اخیر» → 30 days؛ «۹۰ روز»، «سه ماه» → 90 days |

**Examples tier 1 accepts** (فولاد stands for any listed share):

- List: «سهامداران فولاد» · «سهامداران عمده فولاد» · «سهامداران عمدهٔ فولاد کیست؟» · «سهامداران درصدی فولاد» · «سهامداران بالای یک درصد فولاد» · «سهامداران بالای ۱٪ فولاد را لیست کن» · «درصدی‌های فولاد» · «مالکان فولاد» · «ترکیب سهامداران فولاد» · «ساختار مالکیت فولاد چیه» · «سهام‌داران عمده فولاد»
- Verbs: «سهامداران عمده فولاد رو نشونم بده» · «… را نشان بده» · «… را فهرست کن» · «لیست سهامداران فولاد» · «سهامداران فولاد رو بده» · «… بنویس» · «… رو می‌خوام» · «بهم بگو سهامداران عمده فولاد کیا هستن» · «سهامداران فولاد کدام‌ها هستند» · «سهامدارای فولاد کدوما هستن» · «سهامدار عمده فولاد کیه» · «فولاد چند سهامدار عمده دارد»
- Changes: «تغییرات سهامداران عمده فولاد» · «خرید و فروش سهامداران عمده فولاد» · «سهامداران عمده فولاد خریدند یا فروختند؟» · «کدام سهامدار عمده فولاد فروخته» · «سهامدار جدید فولاد» · «ورود و خروج سهامداران درصدی فولاد» · «تغییر سهامداران فولاد در ۳۰ روز اخیر»
- English: "shareholders of فولاد" · "major shareholders فولاد"

**What tier 1 leaves alone** (collision table; each row is a routing test):

| Message | Goes to | Why |
|---|---|---|
| «کدام صندوق‌ها سهامدار فولاد هستند؟» | `fund_holders` (180) | fund word |
| «پرتفوی صندوق اهرم»، «اهرم» | `fund_portfolio` (179) | no anchor |
| «فروش فولاد»، «روند فروش فولاد» | sales trend | no anchor |
| «اختیار خرید فولاد» | option comparison | no anchor |
| «حقوق مالکانه فولاد»، «حقوق صاحبان سهام فولاد» | statement routes / model | unknown word «حقوق» |
| «سود سهامداران فولاد»، «مجمع سهامداران فولاد» | model | unknown word |
| «سهامداران عمده فولاد را بخرم؟» | advice refusal | unknown word |
| «حقیقی حقوقی فولاد» | today's route | no anchor |
| «سهامداران فولاد و فملی» | model (clarification) | two shares |
| «شستا سهامدار عمده کدام شرکت‌هاست؟» | model → slice 2 (OQ-342) | reverse question |
| «فولاد»، «سهم فولاد» | symbol snapshot | no anchor |
| «سهامداران عمده» (no share) | asks «سهامداران عمدهٔ کدام نماد؟» | required symbol missing (existing clarification) |
| «سهامداران فولد» (typo) | model + 178 symbol correction | no exact match |

**Tier 2.** Registry entry `major_shareholders`: required slot `symbol`; optional `period`; `PromptOperations` = `list`, `changes`, `buyers`, `sellers`, `entries`, `exits`. Aliases and examples say what separates it from `fund_holders` (funds' monthly reports) — «فولاد دست کیه؟», «بزرگ‌ترین مالک فملی کیست؟», «کی داره فولاد می‌فروشه؟». The executor reads the view from the operations, else from the words, else `list`.

### 2. What the answer means

- **Instrument.** The company from the resolver → its ordinary-share instruments (ISIN `IRO…`) → the one with the newest snapshot. A fund, a right or an option gets one sentence (free).
- **Latest list.** The newest snapshot. Its date line is «پس از معاملات {AfterSession of its run}»; when the run has no `AfterSession`, «دریافت‌شده در {ObservedOn}».
- **Change sets.**
  - `latest`: the newest snapshot against the one before it. Because 181 stores a snapshot only when the list changed, this is the last change event of the share, whatever its age. The card says the two dates.
  - `d7`, `d30`, `d90`: the newest snapshot against the snapshot that was in force at the start of the window (net change per holder). When tracking began inside the window, the base is the first snapshot and the label says «از {date}».
  - Computed with 181's `ShareholdingComparison.Compare`; kinds `Entered`, `Left`, `Increased`, `Decreased`.
- **Honest words for entry and exit.** The list holds only holders of 1% or more. `Entered` is shown as «ورود به فهرست» (rose above 1%), `Left` as «خروج از فهرست» (fell below 1%), with a footer line that the holder may still own shares. The words «خرید» and «فروش» are used only for `Increased` and `Decreased`, where the share count is known (OQ-336).
- **Capital change guard.** The implied share count of the company (shares ÷ percent, median over holders) is computed for both snapshots. When it differs by more than 0.5%, share counts changed without trading (capital increase); the change set is marked `capitalChanged`, and the card shows changes in percentage points with no «خرید / فروش» and no value. The owner confirms how TSETMC publishes the list around a capital increase (OQ-335).
- **Approximate value.** |change in shares| × the closing price of the newer snapshot's session, in «میلیارد تومان», marked «تقریبی». No price → no value. Needs a small price port; proposed for slice 1 (OQ-337).
- **Names.** Shown with Persian letters and single spaces (display form of 181's raw name); matched by 181's key.

### 3. Card `MajorShareholdersCard`

Same visual language as the 179 / 180 cards (surface, hairline, emerald / rose with icon and word, `font-fanum` tabular digits). Top to bottom:

1. **Header.** «سهامداران عمدهٔ فولاد», company name, date line.
2. **Ownership bar.** One 100% bar: a slice per major holder (one hue, fading by rank) and the rest as «سایر». Legend: «۱۲ سهامدار بالای ۱٪ · ۶۷٫۱٪» and «سایر ۳۲٫۹٪». It is the one visual that shows how concentrated the ownership is.
3. **Four tiles.** «خرید» and «فروش» (sum of shares, number of holders, approximate value), «ورود به فهرست», «خروج از فهرست».
4. **View switch** (two segments, 44 px high): «تغییرها (n)» and «همهٔ سهامداران (n)». A change question opens on the first, a list question on the second.
5. **«تغییرها».** Window chips «آخرین تغییر · ۷ روز · ۳۰ روز · ۹۰ روز» (only windows that have a base snapshot). Two groups, «خرید و ورود» and «فروش و خروج», biggest first. Each row: icon chip, full holder name, the word and «۸٫۲۹٪ ← ۸٫۳۱٪», and at the end the signed share count with its approximate value.
6. **«همهٔ سهامداران».** Rank, name, percent (large), share count, a thin bar relative to the largest holder, and a change pill on rows that changed. Holders that left are listed last, muted.
7. **Footer.** Source (TSETMC, 1% list), which two lists were compared, the entry / exit note, the value note. No advice wording.

**Mobile (card narrower than 640 px).** Two-line rows as above; names wrap in full and are never cut in the middle; no sideways scroll; tiles 2 × 2; touch targets ≥ 44 px.
**Wide (card ≥ 640 px, container query).** «همهٔ سهامداران» becomes a table — # · سهامدار · درصد · تعداد سهم · تغییر تعداد · ارزش تقریبی — and the tiles sit in one row.

**States.** No change recorded yet («فهرست این نماد از … پایش می‌شود و تا امروز تغییری نداشته است»); capital change (percentage points only); no snapshot for the share (one sentence, free); not a listed share (one sentence, free); a window with no change («در ۷ روز اخیر تغییری ثبت نشده است»).

**Accessibility.** Colour never alone (icon + word); AA contrast in both themes; the switch is a tab list with keyboard support; the ownership bar has a text label; `prefers-reduced-motion` respected; Persian digits and thousands separators.

### 4. Pictures

Tapping «کپی تصویر» or «اشتراک‌گذاری» on this answer asks for the format (a small menu; other answers keep one picture as today):

| Format | Content | Size |
|---|---|---|
| «فقط تغییرها» (default) | header, tiles, the «تغییرها» view of the chosen window, footer; no buttons | 560 CSS px wide, height by content (as today) |
| «کل کارت» | header, bar, tiles, the full list with change pills, footer | 560 wide, height by content |
| «پست اینستاگرام» | changes only, poster layout | 4:5 — 540 × 675 CSS px at 2× = 1080 × 1350 |
| «استوری اینستاگرام» | changes only, poster layout | 9:16 — 540 × 960 CSS px at 2× = 1080 × 1920 |

Poster layout (`MajorShareholdersPoster`, its own component, not the card squeezed): Sapio's name and the date, «تغییر سهامداران عمده», the symbol in very large type, two boxes for total «خرید» and «فروش», then the change rows (icon, name on at most two lines, word and percent before → after, signed share count), and a last line «منبع: TSETMC · توصیهٔ خرید یا فروش نیست» with `sapioai.ir`.

- Fixed height, so a row limit: 6 rows in the post, 8 in the story, biggest changes first; more → a last line «و ۳ تغییر دیگر در ساپیو». Several pages (carousel) are slice 2.
- Story: the top and bottom 13% hold no text (Instagram's own bars).
- The poster follows the theme on screen, like every picture today.
- With no change in the chosen window, the three change formats are disabled with the reason; «کل کارت» stays.
- Sharing uses the existing Web Share path (`canShareFile`), so on a phone the picture goes straight to Instagram's share sheet; elsewhere it is copied or downloaded as today.
- `useAnswerImage` gains nothing but more `variant` values and a per-variant size; `AnswerSharePicture` gains a fixed-height mode without its own name line (the poster draws it).

### 5. Text answer (Telegram, history, fallback)

One short text from `MajorShareholdersTextComposer`: date line, the five largest holders with percent, then the changes (at most six, «خرید / فروش / ورود به فهرست / خروج از فهرست» with share counts), then the source line. Pictures in Telegram are not in slice 1.

### 6. No data, billing, switch, telemetry

- A card with at least one holder: **1 credit** (as 179 / 180). Every no-data sentence is free. Switching view or window inside the card is free (the payload carries every window). Open to every signed-in user (OQ-338).
- Switch `MajorShareholdersAnswers:Enabled`, off by default; environment key `MajorShareholdersAnswers__Enabled`. Off → the matcher matches nothing and the capability is unavailable to the model path («پاسخ سهامداران عمده در حال حاضر فعال نیست»).
- One structured log line per answer (symbol, view, window, outcome, holders, changes, duration, correlation id); no user text.
- No outbound call at answer time: the answer reads stored snapshots only. Two bounded queries (instruments of the company; the newest snapshot and at most three base snapshots with their holdings — a few dozen rows).

### 7. Components

- **Domain** (`Domain/Financial/Shareholders/`, next to 181): `ShareholdingChangeSet` (window, base and current dates, changes, totals), `CapitalChangeGuard`.
- **Application** (`Application/FinancialData/Shareholders/Answers/`): port `IMajorShareholdersReader`, `GetMajorShareholdersCardUseCase`, `MajorShareholdersCardBuilder`, `MajorShareholdersCard` (plain contract, schema version 1), `MajorShareholdersTextComposer`, `MajorShareholdersAnswersOptions`; optional port `ISessionClosePriceReader`.
- **Application** (`Application/AI/Orchestration/MajorShareholders/`): `MajorShareholdersIntentRules`, `MajorShareholdersMatcher`, `MajorShareholdersCapabilityExecutor`, `MajorShareholdersBillingPolicy`; route and registry entry in `ConversationalCapabilityContracts`; the switch in `ChatCapabilityAvailability`; one branch in `ConversationDialogueGate.PrepareAsync`.
- **Infrastructure**: `EfCoreMajorShareholdersReader` (`FinancialIngestionDbContext`, read-only, no migration), price reader adapter, telemetry, DI; the card field through `AiFacadeContracts`, `AiFacadeHttpMapper`, the workflow messages, `MessagePersistenceFunction`, `EfCoreAdminChatHistoryQueries`, `AiFacadeBillingHook`.
- **Frontend**: `lib/chat/major-shareholders.ts` (types, formatting), `components/app/major-shareholders-card.tsx`, `major-shareholders-poster.tsx`, the picture-format menu in `answer-actions.tsx`, `assistant-block-mapper.ts`, `message-list.tsx`, file names in `answer-image.ts`; the symbol menu item «سهامداران عمده {نماد}» in `symbol-prompts.ts`, shown only when the API says the answer is available (OQ-341).
- **Database**: none. If the read is slow on production, an index `(InstrumentCode, ObservedOn DESC)` is added through 181.

### 8. Slices

- **Slice 1** (this proposal): routing tiers 1 and 2, the card with both views and the windows, the four picture formats, the text answer, switch and billing.
- **Slice 2** (own plan): the reverse question («شستا در کدام شرکت‌ها سهامدار عمده است؟», uses 181's `HolderNameKey` index), Instagram carousel pages, holder history chart, a threshold other than 1% (OQ-343), pictures in Telegram, alerts on a holder entering or leaving.

## Tests (planned)

- Unit, rules: every accepted example above and every row of the collision table; half-space and Arabic-letter forms; the 1% phrase in Persian, Arabic-Indic and Latin digits; window words; switch off.
- Unit, gate: the new matcher against each earlier matcher with the shared words («خرید», «فروش», «تغییرات») and against the sales-report rules after it.
- Unit, domain and builder: change sets per window, base snapshot choice, tracking began inside the window, entry / exit, capital change guard, value with and without a price, ordering, totals.
- Unit, executor and composer: outcomes (card, no snapshot, not a share, missing symbol), billing status, text answer.
- PostgreSQL integration: the reader on 181's tables (newest and base snapshots, several instruments of one company).
- HTTP integration: the card in the chat response and in stored history.
- Architecture tests stay green (Domain and Application free of EF and HTTP types).
- Frontend (Vitest): both views, window chips, wide table, every state, picture variants (changes only, whole card, post and story with the row limit and the «و n تغییر دیگر» line), disabled formats, no sideways scroll at 375 px.
- No test calls a live model or TSETMC. Tier 2 (the model's own choice) is checked by the owner on a list of sample questions after release.

## Alternatives Considered

1. **Fixed rules only** (like `fund_portfolio`). Predictable and free of model cost, but misses free wordings («فولاد دست کیه؟»). Kept as tier 1.
2. **Model only, rules as fallback** (exactly like 180). Every «سهامداران فولاد» would pay the model's latency, and words like «فروش» could reach the sales rules first. Rejected for the common phrases.
3. **Two capabilities** (list and changes). One card answers both; the question only chooses the view that opens.
4. **Instagram picture = the card at another width.** A card with small type and long rows reads badly in a feed. A poster layout with its own type scale is worth one extra component.
5. **Recomputing changes in the browser.** Would copy the comparison rule; the server sends the change sets.

## Risks

- **Little history at launch.** 181 starts with one snapshot per share; change sets fill up over days and the windows over weeks. The card says since when the share is tracked. A short backfill from TSETMC's dated endpoint (181's backlog) would give a full first day (OQ-339).
- **Spelling changes of a holder name** look like one exit and one entry (181's known risk). Not solved here; visible in 181's admin page.
- **Capital increases and other share-count changes** could be shown as trades. The guard above; real cases checked on production data before the switch is turned on.
- **Reading "left the list" as "sold everything".** Fixed wording and the footer note.
- **The model sends a fund question here or a shareholder question to 180.** Separated by examples in the registry; watched in the admin AI conversation logs after release.
- **Dependency.** 181's plan may still change names or dates; 182's plan is checked against 181's final code before Gate B.
- **Fixed-size picture overflow** with long holder names. Two-line clamp in the poster only (the card never cuts names), covered by a test with the longest stored name.

## Out of Scope

- Reading TSETMC at answer time, backfill, funds / rights / options as the asked symbol, holder identity across companies, advice or interpretation of a holder's intent, the native Android app.

## Open Questions (in `specs/open-questions.md`)

| Id | Question | Proposal |
|---|---|---|
| OQ-333 | Priority and number of the feature. | 182, P1. |
| OQ-334 | Which change does the card show? | «آخرین تغییر» by default, plus net change over 7, 30 and 90 days as chips. |
| OQ-335 | How does TSETMC's list behave around a capital increase, and is the 0.5% guard right? | Guard as described; the owner confirms the market convention, then it is checked on stored data. |
| OQ-336 | Words and colours. | «خرید / فروش» (green / red) only for a known share-count change; «ورود به فهرست / خروج از فهرست» for crossing 1%. |
| OQ-337 | Approximate value of a change in Toman. | Yes in slice 1, with the session's closing price, marked «تقریبی». |
| OQ-338 | Credits and audience. | 1 credit per card, no-data free, every signed-in user. |
| OQ-339 | History at launch. | Ask the 181 session for a 30-trading-day backfill before 182 is switched on; otherwise release with the «از … پایش می‌شود» line. |
| OQ-340 | Instagram formats and limits. | Post 4:5 and story 9:16, 6 and 8 rows, «و n تغییر دیگر», the line «توصیهٔ خرید یا فروش نیست». |
| OQ-341 | Shortcuts. | Symbol menu item «سهامداران عمده {نماد}»; no starter card in slice 1. |
| OQ-342 | Reverse question (holder → companies). | Slice 2; until then one sentence saying it is not answered yet. |
| OQ-343 | A threshold other than 1% («بالای ۵ درصد»). | Slice 2; in slice 1 such a message goes to the model and gets the full list. |
