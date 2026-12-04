# Design Proposal: Holdings of a Major Shareholder («{سهامدار} سهامدار عمدهٔ چه سهم‌هایی است؟»)

Status: Gate A: Approved by Kamran on 2026-12-04, with OQ-357 – OQ-361 as proposed

## Feature Folder

`182-major-shareholders-answers/changes/holder-holdings` — slice 2 of Feature 182 (the reverse question, OQ-342).

## Layers / Area

Layers: backend · frontend · telegram-gateway (text answer only)
Area: AI · FinancialData · Conversations

## Priority / Complexity

P1 (owner to confirm) · M

## Depends On

- 181-tsetmc-major-shareholders (stored lists, `HolderName`, `HolderNameKey`) — done.
- 182-major-shareholders-answers slice 1 (switch, billing, card pipeline, price reader) — done.

## Owner's Request (2026-12-04)

A user asks which shares a holder is a major shareholder of, with the holder's full name or a part of it:
«سازمان توسعه ونوسازی معادن سهامدار چه سهم‌هایی است؟». The answer comes from the stored major-shareholder lists
alone: every list row already names the holder and belongs to one share. The holder is **not** linked to a symbol or a
catalog company («شستا» ↔ «سرمایه گذاری تامین اجتماعی»); many holders («سازمان توسعه ونوسازی معادن وصنایع معدنی
ایران») have no symbol at all. This replaces the earlier suggestion that name-to-catalog linking comes first.

## Discovery

- **Data.** `MajorShareholderHoldings` rows carry `HolderName` (display: Persian letters, single spaces) and
  `HolderNameKey` (`PersianSymbolNormalizer`: no spaces, punctuation or invisible marks, «ي/ك» → «ی/ک»; indexed). Each row
  belongs to a `MajorShareholderSnapshots` row (one instrument, one day, the whole list). The newest snapshot of an
  instrument is its current list (unique index `(InstrumentCode, ObservedOn)`).
- **Size.** About 700 active ordinary shares × about 10 holders ≈ 7,000 rows in the newest lists. Older snapshots are
  not needed for this answer.
- **Spacing is already folded by the key.** «توسعه و نوسازی» and TSETMC's «توسعه ونوسازی» have the same key, so a
  partial name typed with other spaces still matches. «آ/ا», «ة/ه», «أ/ا», «ؤ/و» are not folded by the key today.
- **Routing today.** 182's fixed rules need the leftover words to name one share exactly, so the reverse question does
  not match them; it goes to the model, which may choose `major_shareholders` with the holder as the "symbol", and the
  user gets «not a listed share» or a wrong clarification.
- **Precedent for a free-text slot.** Feature 179 (`fund_portfolio`) is gate-routed only and carries its fund in the
  `MetricSet` slot; the same works for a holder name.
- **Price.** 182's card builder already reads the newest daily closing price (`DailyPricePoint`, at most 7 days old) for
  approximate values.

## Proposed Design

### 1. Routing (fixed rules only, no model call)

New `ShareholderHoldingsIntentRules` + matcher, tried **before** 182's matcher (V2 only). A message matches when:

1. it has a **holder anchor**: «سهامدار», «سهامدار عمده»، «سهامدار عمدهٔ»، «سهام‌دار» (split forms), or «سهم دارد/داره/دارند»;
2. it has a **which word** (چه، کدام، کدوم، کدامین، چند) next to a **target noun** (سهم، سهم‌ها، سهم‌هایی، سهام، شرکت،
   شرکت‌ها، شرکت‌هایی، نماد، نمادها، نمادهایی; attached «است» as in «سهم‌هاست»، «شرکت‌هاست» included);
3. the **holder text** — the run of words before the anchor (pattern A) or before «در / تو» + which word (pattern B),
   without leading request words («بگو»، «بهم بگو»، «لطفا») — has 3 or more letters and at most 12 words;
4. no fund word (those stay with Features 179 / 180) and length ≤ 160.

| Accepted wording | Holder text |
|---|---|
| «سازمان توسعه ونوسازی معادن سهامدار چه سهم‌هایی است؟» | سازمان توسعه ونوسازی معادن |
| «سازمان توسعه سهامدار عمدهٔ کدام شرکت‌هاست» | سازمان توسعه |
| «تامین اجتماعی در کدام شرکت‌ها سهامدار عمده است؟» | تامین اجتماعی |
| «بانک ملی در چه سهم‌هایی سهم دارد» | بانک ملی |
| «فولاد مبارکه سهامدار چند شرکت است» | فولاد مبارکه |
| "which stocks does Iran Mineral hold" (English: «which stocks/companies does X hold», «X is a shareholder of which») | Iran Mineral |

| Left alone | Goes to | Why |
|---|---|---|
| «سهامداران عمده فولاد کیست؟» | 182 card | no which word + target noun |
| «کدام صندوق‌ها سهامدار فولاد هستند؟» | 180 | fund word |
| «سهامداران عمده کدام سهم بیشتر خریدند» | model | no holder text before the anchor |
| «سهم‌های بانکی» | today's route | no holder anchor |

Wordings the rules miss keep today's route. The model is not taught this capability in this change (see OQ-360).

### 2. Matching the holder (domain, pure)

`HolderNameQuery` (Value Object, `Domain/Financial/Shareholders/`):

- **Fold** both sides: the stored key plus «آ/أ/إ» → «ا», «ة» → «ه», «ؤ» → «و», Persian/Arabic digits → Latin. Same fold
  for the typed text.
- **Match**: every word of the typed text (folded, no spaces) is contained in the folded holder key, in any order.
  «سازمان معادن» therefore finds «سازمان توسعه ونوسازی معادن وصنایع معدنی ایران».
- **Rank** of a match: same key › key starts with the text › text is one contiguous piece of the key › all words found.
- At least 3 letters in total, else no search (one sentence).

### 3. What the answer reads

- Port `IShareholderHoldingsReader.LoadCurrentHoldersAsync()`: the distinct holders of the **newest list of every active
  ordinary share** — key, display name, and per holding: instrument code, symbol, company name, shares, percent, list
  day, confirmed-through day. One query, ~7,000 rows; cached in memory for 10 minutes (lists change once a day), so
  matching runs in memory against the domain rules above.
- Newest daily closing price of each matched share (existing price reader, ≤ 7 days old) for an approximate value.
- No outbound call, no migration, no new index.

### 4. Result and card `ShareholderHoldingsCard`

- **One holder matched** (or one clearly best: same key or the only "starts with"): the card of that holder.
- **Several holders matched**: up to **8** holders, best rank first, then by total value; chips at the top switch between
  them (free; the payload carries every holder). More than 8 → a line «n سهامدار دیگر هم با این نام پیدا شد؛ نام
  کامل‌تری بنویسید».
- **None**: one free sentence: «سهامداری با نام «…» در فهرست سهامداران عمدهٔ بورس پیدا نشد. نام را همان‌طور که در
  فهرست سهامداران آمده بنویسید.» When the text is also a known symbol («شستا»): «… اگر سهامداران عمدهٔ شستا را
  می‌خواهید، بپرسید «سهامداران عمده شستا».»

Card, top to bottom (same visual language as the 182 card):

1. **Header.** «سهامدار عمدهٔ کدام سهم‌ها؟», the holder's full name, «بر پایهٔ آخرین فهرست سهامداران عمدهٔ هر سهم (تا {date})».
2. **Tiles.** «تعداد سهم‌ها» n · «ارزش تقریبی» sum of shares × closing price, «میلیارد تومان»/«همت», marked «تقریبی»
   (shares with no recent price left out and counted in a note).
3. **Rows**, biggest approximate value first (no price → after them, by percent): symbol, company name, percent (large),
   share count, approximate value; the list date only when it differs from the header date. Tapping a row asks
   «سهامداران عمده {نماد}» (the 182 card).
4. **Footer.** Source: TSETMC lists of holders with 1% or more; holdings under 1% are not in these lists; the holder is
   found by name, so a similar name can be another holder. No advice wording.

Mobile first: two-line rows, full names wrap, no sideways scroll; ≥ 640 px a table. One picture through the existing
picture pipeline (copy / share), no Instagram formats in this change.

### 5. Text answer (Telegram, history, fallback)

`ShareholderHoldingsTextComposer`: holder name, count and total value, at most 15 rows «نماد — ۱۲٫۳۴٪ — ارزش تقریبی»,
source line.

### 6. Billing, switch, telemetry

- A card: **1 credit** (as 182). Every sentence without a card is free. Switching holder chips is free.
- Behind 182's switch `MajorShareholdersAnswers:Enabled` (same data and same feature family), so no new production
  setting is needed.
- One structured log line per answer: holder text length (not the text), matched holder count, rows, outcome, duration,
  correlation id.

### 7. Components

- **Domain**: `HolderNameQuery` (fold, match, rank).
- **Application** (`FinancialData/Shareholders/Answers/`): port `IShareholderHoldingsReader`,
  `GetShareholderHoldingsCardUseCase`, `ShareholderHoldingsCardBuilder`, `ShareholderHoldingsCard` (schema version 1),
  `ShareholderHoldingsTextComposer`. (`AI/Orchestration/MajorShareholders/`): `ShareholderHoldingsIntentRules`,
  matcher, executor, billing status; registry entry `shareholder_holdings` (gate-routed only, holder in `MetricSet`);
  one branch in `ConversationDialogueGate.PrepareAsync` before 182's matcher.
- **Infrastructure**: `EfCoreShareholderHoldingsReader` (+ memory cache), telemetry, DI; the card through
  `AiFacadeContracts`, `AiFacadeHttpMapper`, workflow messages, `MessagePersistenceFunction`,
  `EfCoreAdminChatHistoryQueries`, `AiFacadeBillingHook`.
- **Frontend**: `lib/chat/shareholder-holdings.ts`, `components/app/shareholder-holdings-card.tsx`,
  `assistant-block-mapper.ts`, `message-list.tsx`, picture file name.

## Alternatives Considered

- **Link holder names to catalog companies first** — rejected by the owner (2026-12-04): not needed, and many holders
  have no symbol.
- **Text-only answer (no card)** — about half the work, but no picture, no tappable rows, no chips; weaker than the
  other share answers. Not recommended.
- **SQL `LIKE '%…%'` on `HolderNameKey`** — no cache, but cannot fold «آ/ا» and similar without a migration and puts the
  matching rule in SQL. Not recommended.

## Out of Scope (backlog)

- A holder's changes over time («سازمان توسعه اخیرا چه خرید و فروشی کرده؟»).
- Holdings under 1%, funds' portfolio holdings (Feature 179 answers those).
- Aliases and acronyms («ایمیدرو»، «شستا» as a holder name).
- The model choosing this capability for free wordings (OQ-360).

## Open Questions (proposed answers)

- **OQ-357** Matching: all typed words in the holder's name, any order, letters folded, ≥ 3 letters. Alternative: one
  contiguous piece only (stricter, misses «سازمان معادن»).
- **OQ-358** Several holders: chips for up to 8, best match first; more → «نام کامل‌تری بنویسید». Alternative: ask
  «کدام یک؟» with the names before showing any card.
- **OQ-359** Row order and value: biggest approximate value first; value from the newest closing price ≤ 7 days old;
  total value tile. Alternative: order by percent, no value.
- **OQ-360** Routing: fixed rules only in this change; the model is not taught the capability. Alternative: register it
  for the model too (needs a holder slot the model fills; more risk of wrong routing).
- **OQ-361** Credits and switch: 1 credit per card, free otherwise; behind 182's switch.

## Tests (planned)

- Unit, domain: fold, every-word match, rank, ≥ 3 letters, the owner's example (all five shares of «سازمان توسعه
  ونوسازی معادن وصنایع معدنی ایران» found by a partial name).
- Unit, rules: every accepted wording and every "left alone" row; the gate order against 182, 180 and 179.
- Unit, builder / executor / composer: one, several, more than 8, none, none + symbol hint, value with and without price,
  billing status, text answer.
- PostgreSQL integration: the reader returns only the newest list of active ordinary shares.
- HTTP integration: the card in the chat response and stored history.
- Frontend (Vitest): rows, chips, wide table, no sideways scroll at 375 px, picture.
- No test calls TSETMC or a model.
