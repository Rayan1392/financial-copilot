# User Story: Holdings of a Major Shareholder («{سهامدار} سهامدار عمدهٔ چه سهم‌هایی است؟»)

## Feature Folder

`182-major-shareholders-answers/changes/holder-holdings`

## Layers / Area

Layers: backend · frontend · telegram-gateway (text answer only)
Area: AI · FinancialData · Conversations

## Priority

P1

## Complexity

M

## Depends On

- 181-tsetmc-major-shareholders (released)
- 182-major-shareholders-answers (released)

## References

- `specs/182-major-shareholders-answers/changes/holder-holdings/design-proposal.md` (approved at Gate A on 2026-12-04)
- `specs/182-major-shareholders-answers/user-story.md` — routing, card pipeline, billing and switch this change reuses
- `specs/179-*` fund portfolio — a gate-routed capability whose free text travels in the `MetricSet` slot
- `docs/domain-glossary.md` — terms: major shareholder, shareholding snapshot; new: holder name query, holdings of a holder
- `docs/ui-copy-glossary-fa.md` — Persian wording
- Data model: `FinancialIngestionDbContext` — `MajorShareholderSnapshotRow`, `MajorShareholderHoldingRow`, `TradingInstrumentRow`, daily prices
- Domain: `ShareholderName`, `PersianSymbolNormalizer`, `OrdinaryShareIsin`
- Chat path: `ConversationDialogueGate.PrepareAsync`, `InitialConversationalCapabilityCatalog`, `CapabilityExecutionRoutes`, `ChatCapabilityAvailability`, `MajorShareholdersIntentRules`, `MajorShareholdersMatcher`, `MajorShareholdersBillingPolicy`
- Open questions: OQ-357 – OQ-361 (answered at Gate A, as proposed); OQ-342 (this is its slice 2)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user,
I want to type a holder's name, whole or in part, and ask which shares it is a major shareholder of,
so that I can see the listed holdings of an organization such as «سازمان توسعه ونوسازی معادن وصنایع معدنی ایران», which has no symbol of its own.

## Business Context

The stored major-shareholder lists (Feature 181) already name each holder and the share it holds. Traders ask about the
big holders' portfolios («تامین اجتماعی در کدام شرکت‌ها سهامدار است؟»). The owner decided (2026-12-04) that the answer
matches holder names in these lists directly, with no link from holder names to symbols or catalog companies.

## Scope

- Fixed routing rules for the reverse question (no model call).
- Matching a typed name, whole or partial, against the holders of the newest list of each active ordinary share.
- A card (one or several holders, rows of shares with percent, shares, approximate value), a picture, a text answer.
- Credits, switch, log line.

## Out Of Scope

- Linking holder names to symbols or catalog companies; aliases and acronyms («ایمیدرو»، «شستا» as a holder).
- A holder's changes over time; holdings under 1%; fund portfolios (Feature 179).
- Teaching the model this capability (OQ-360); Instagram formats; pictures in Telegram.

## Functional Requirements

### Routing

1. **Fixed rules** (`ShareholderHoldingsIntentRules.TryMatch`, V2 only, tried before 182's matcher). A message matches when all hold:
   - at most 160 characters, no fund word (the list of `MajorShareholdersIntentRules`);
   - a **holder anchor**: «سهامدار», «سهامداران»، «سهام دار» (split form), optionally followed by «عمده / عمدهٔ / عمده‌ی / اصلی / درصدی»; or «سهم» followed by «دارد / داره / دارند / دارن / داشته»;
   - a **which word** («چه», «کدام», «کدوم», «کدامین», «چند») immediately followed by a **target noun**: «سهم», «سهام», «شرکت», «نماد», with optional plural tails «ها / های / هایی», and the attached «است» forms («سهمهاست», «شرکتهاست», «نمادهاست»), or English "stocks / shares / companies / symbols";
   - the **holder text**: in pattern A, the words before the anchor; in pattern B, the words before «در / تو» that precede the which word. Leading request words («بگو», «بهم بگو», «لطفا», `PersianRequestWords`) are dropped. It has at least 3 letters and at most 12 words, and it is not only filler words.
   - English: "which stocks/companies/shares does {holder} hold" and "{holder} is a (major) shareholder of which stocks/companies".
2. A message that fails the rules keeps the route it has today. Messages without a which word + target noun («سهامداران عمده فولاد کیست؟»), with a fund word, or with no holder text («سهامداران عمده کدام سهم بیشتر خریدند») do not match.
3. A match yields capability `shareholder_holdings` (gate-routed only, not offered to the model), with the holder text in the `MetricSet` slot. When the switch is off, the rules match nothing.

### Matching (domain, `HolderNameQuery`)

4. **Fold**: `PersianSymbolNormalizer.Normalize`, then «آ/أ/إ» → «ا», «ة» → «ه», «ؤ» → «و», «ئ» → «ی», Persian and Arabic-Indic digits → Latin, «ـ» removed. The stored key is folded the same way before comparing.
5. **Words**: the typed text is split on spaces and half-spaces; each word is folded. Words of one letter are dropped. Fewer than 3 letters in total → the query is invalid.
6. **Match**: a holder matches when every typed word is contained in its folded key.
7. **Rank** (best first): same key (0) › key starts with the folded whole text (1) › the folded whole text is contained (2) › all words contained (3).

### Data

8. Port `IShareholderHoldingsReader.LoadCurrentAsync`: for each active ordinary-share instrument (`OrdinaryShareIsin`), its newest snapshot, and every holding of it: holder key, holder display name, instrument code, symbol (Persian letters), company name, shares, percent, list date (`ConfirmedThrough ?? ObservedOn`). Bounded: one row per holding of the newest lists.
9. The loaded list is cached in memory for 10 minutes (one shared copy; concurrent misses load once).
10. Port method `LoadClosingPricesAsync(codes)`: the newest stored closing price (rial) of each instrument, with its trading day, in one query.

### Answer

11. **Holders shown**: matched holders ordered by rank, then total approximate value, then name; at most 8. When more match, the card carries `moreHolders` = the count left out.
12. **Rows of one holder**: one per share; approximate value = shares × closing price ÷ 10 (toman) when the price is at most 7 days older than the row's list date and positive; rows with a value first, biggest value first; then rows without a value by percent; then symbol.
13. **Totals of one holder**: share count, sum of the values, count of rows without a value.
14. **Date line**: the newest list date among the rows of the holder; a row whose list date differs carries its own date.
15. **No holder**: a free sentence: «سهامداری با نام «{text}» در فهرست سهامداران عمدهٔ بورس و فرابورس پیدا نشد. نام را همان‌طور که در فهرست سهامداران عمده آمده بنویسید.» When the text is exactly a symbol of an active ordinary share, add: «اگر سهامداران عمدهٔ {نماد} را می‌خواهید، بپرسید «سهامداران عمده {نماد}».»
16. **Too short** (requirement 5): a free sentence asking for at least three letters of the name.
17. **No lists stored**: a free sentence that the lists are not available yet.

### Card `ShareholderHoldingsCard` (schema version 1)

18. Fields: `schemaVersion`, `query` (typed text), `holders[]` (`key`, `name`, `asOf` {date, jalali}, `shareCount`, `totalValueToman?`, `rowsWithoutValue`, `rows[]` {`symbol`, `companyName`, `percent`, `shares`, `valueToman?`, `listDate?`}), `moreHolders`, `priceNote`.
19. Web card: header «سهامدار عمدهٔ کدام سهم‌ها؟», the holder name, date line; chips when 2+ holders (free switching, keyboard tab list); tiles «تعداد سهم‌ها» and «ارزش تقریبی» (marked «تقریبی»; note when some rows have no price); rows (two-line on phones, table at ≥ 640 px); tapping a row sends «سهامداران عمده {نماد}»; footer (source TSETMC, 1% or more, under 1% not listed, found by name). No sideways scroll at 375 px; touch targets ≥ 44 px; Persian digits.
20. «و n سهامدار دیگر هم با این نام پیدا شد؛ نام کامل‌تری بنویسید» when `moreHolders` > 0.
21. Picture: the existing single-picture copy / share of an answer works for this card (the selected holder).

### Text answer

22. `ShareholderHoldingsTextComposer`: the first holder's name and date, «سهامدار عمدهٔ n سهم · ارزش تقریبی …», up to 15 rows «نماد — درصد — ارزش تقریبی», «و n سهم دیگر», other matched holder names (at most 3), and the source line. Used for Telegram, history and fallback text.

### Credits, switch, telemetry

23. A card: 1 credit in every usage-based mode (completion status `ShareholderHoldingsAnswered`). Every sentence without a card is free.
24. Behind `MajorShareholdersAnswers:Enabled`; off → the rules match nothing.
25. One structured log line per answer: query length, matched holders, rows of the first holder, outcome, duration, correlation id. No user text.

## Acceptance Criteria

- [ ] AC-1: «سازمان توسعه ونوسازی معادن سهامدار چه سهم‌هایی است؟» with stored lists where «سازمان توسعه ونوسازی معادن وصنایع معدنی ایران» holds فولاد, فملی, احیا, نی ریز and آلومینا returns a card with that holder and those five shares (unit and HTTP tests).
- [ ] AC-2: «سازمان معادن» and «سازمان توسعه و نوسازی معادن» (other spacing) find the same holder.
- [ ] AC-3: every accepted wording of requirement 1 routes to `shareholder_holdings` without a model call; every row of requirement 2 keeps its route (182, 180, 179 and model tests stay green).
- [ ] AC-4: several holders → chips, best rank first, at most 8, `moreHolders` line.
- [ ] AC-5: no holder → free sentence; «شستا» adds the symbol hint; too short → free sentence.
- [ ] AC-6: values with and without a recent price; order of rows; totals.
- [ ] AC-7: a card bills 1 credit; sentences bill nothing.
- [ ] AC-8: switch off → no match.
- [ ] AC-9: the card is in the chat response and in stored history; the text answer is used where no card is shown.
- [ ] AC-10: web card on a 375 px screen has no sideways scroll; table at ≥ 640 px; row tap sends «سهامداران عمده {نماد}».
- [ ] AC-11: the reader returns only the newest list of active ordinary shares (PostgreSQL test).
- [ ] AC-12 (owner, production): the owner's example and three free wordings answered after release.

## Assumptions

- Holder names are TSETMC's free text; two holders with the same folded key are one holder.
- The newest snapshot of an instrument is its current list, however old; inactive instruments are left out.
