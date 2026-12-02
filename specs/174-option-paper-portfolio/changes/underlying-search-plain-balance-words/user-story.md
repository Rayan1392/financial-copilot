# User Story: Underlying search with company names, and plain balance words

## Feature Folder

`174-option-paper-portfolio/changes/underlying-search-plain-balance-words`

## Layers / Area

Layers: backend, frontend
Area: FinancialData, cross-cutting

## Priority

P2

## Complexity

S

## Depends On

174-option-paper-portfolio/changes/broker-style-terminal (implemented and pushed 2026-12-02, not released)

## References

- `specs/174-option-paper-portfolio/changes/broker-style-terminal/` (requirement 13: search by underlying or full
  contract symbol; D10 wording of 174)
- `docs/option-practice.md` ("The page", "Chain endpoints"); `docs/domain-glossary.md`: reserve, free cash
- Data model: `FinancialIngestionDbContext` `TradingInstruments` (`Symbol`, `Name`, `NormalizedCompanyId`) and
  `Companies` (`Name`, `TseSymbol`); no schema change
- Code: `IPracticeMarketReader.ListUnderlyingsAsync`, `EfCorePracticeMarketReader`, `OptionPracticeUnderlyingsResponse`,
  `components/app/option-practice/practice-chain.tsx`, `lib/option-practice/chain.ts`, `lib/option-practice/wording.ts`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a user of the option practice,
I want to find an underlying by typing part of its symbol or company name, and to read the balance in everyday words,
so that I reach the chain I want without scrolling a long list, and understand what money I can still trade with.

## Business Context

The owner's request of 2026-12-02: the underlying box should search on demand after two letters, only among underlyings
that have options, and suggest them with the company's name; «موجودی آزاد» and «کنار گذاشته» read heavy and should be
replaced with plainer words. The terminal imitates a broker's panel, whose users know «قدرت خرید».

## Scope

- One underlying box (a WAI-ARIA combobox with a list) in place of the underlying select and the search form.
- Company names in `GET /api/v1/option-practice/me/underlyings` (additive).
- Plainer balance words on the page, the order rows, the ticket and the refusals; glossary updated.

## Out Of Scope

- A server-side search per keystroke (the list is small and already read once; see Assumptions).
- Searching contracts by partial symbol; a contract is still found by its full symbol.
- Any change to how cash, reserves or orders are computed.

## Functional Requirements

1. The box shows the chosen underlying. Typing fewer than two letters (spaces and joiners do not count) shows no list.
2. From two letters, it lists at most eight listed underlyings (those with an unexpired listed option) whose symbol or
   company name holds the text, Arabic and Persian Yeh and Kaf alike: symbols starting with it first, then names starting
   with it, then symbols and names holding it; ties by symbol. Each line shows the symbol and the company name.
3. Arrow keys move through the list (wrapping), Enter chooses the marked line, Escape closes the list and gives the
   chosen underlying back, leaving the box without a choice does the same. A click chooses a line.
4. Enter or «جست‌وجو» on text that is not a listed underlying looks it up as a full contract symbol: its chain, expiry and
   ticket open, as before (broker-style terminal requirement 13). An unknown text says so.
5. When two letters or more match nothing, the box says no underlying with an option matched and how to look up a
   contract.
6. `GET …/me/underlyings` adds `names`: the company's name of each listed symbol, keyed by the symbol as listed; the
   company's name first, else the instrument's, trimmed; a symbol with neither is left out. `symbols` and `suggested`
   do not change.
7. Wording: «موجودی آزاد» → «قدرت خرید»; «کنار گذاشته» → «قفل‌شده در سفارش‌ها»; «کنار گذاشته برای این سفارش» →
   «قفل‌شده برای این سفارش»; «موجودی آزاد برای این سفارش کافی نیست.» → «قدرت خرید برای این سفارش کافی نیست.»; «از
   تعدادی که موجودی آزاد اجازه می‌دهد» → «از تعدادی که قدرت خرید اجازه می‌دهد»; «موجودی آزاد برای اعمال کافی نبود و
   قرارداد بی‌ارزش پایان یافت» → «پول کافی برای اعمال نبود و قرارداد بی‌ارزش پایان یافت». No practice text uses the
   banned words (بهترین، مناسب، پیشنهاد، فرصت).

## Data / Schema

Read only: `TradingInstruments` joined to `Companies` on `NormalizedCompanyId`, filtered by the listed symbols. No
migration.

## API (if any)

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| GET | `/api/v1/option-practice/me/underlyings` | — | `{ symbols, suggested, names: { [symbol]: name } }` | `names` added; frontend defaults it to `{}` |

## UI (if any)

`/option-practice` and `/m/option-practice`: the chain's controls start with the «نماد پایه» box and its «جست‌وجو»
button; the list opens under the box (full width on a phone). Balance strip: «قدرت خرید», «قفل‌شده در سفارش‌ها».

## Non-Functional Requirements

- No request per keystroke: suggestions come from the list read once per page (cached ten minutes, as before).
- The box is a labelled combobox (`aria-expanded`, `aria-controls`, `aria-activedescendant`); the list is a labelled
  listbox; focus stays in the box while a line is clicked.
- Nothing scrolls sideways from 320px.

## Acceptance Criteria

- [x] AC-01: one letter shows no list; two letters list matching underlyings with their company names (Vitest).
- [x] AC-02: a company name typed with Persian letters finds a name stored with Arabic ones (Vitest).
- [x] AC-03: arrows, Enter and Escape work as in requirement 3; the chosen underlying's chain opens (Vitest).
- [x] AC-04: a full contract symbol opens its chain and ticket; an unknown one says so (Vitest).
- [x] AC-05: ranking and the limit of eight (Vitest, `suggestUnderlyings`).
- [x] AC-06: the API answers `names` from stored companies and instruments, only for listed symbols (PostgreSQL and
  endpoint tests).
- [x] AC-07: the new words appear on the strip, the order rows and the refusals; the old ones nowhere in the practice
  (Vitest and a search of the code).
- [x] AC-08: in a browser at 320, 375, 768 and 1366px the list opens under the box, nothing scrolls sideways, axe finds
  no violation of the box.

## Assumptions

- The owner approved filtering in the browser over the list already read (design of 2026-12-02); a server search is
  needed only if the listed underlyings grow far beyond today's ~100.
- The list label avoids «پیشنهاد» (a banned word of D10): «نمادهای پایهٔ پیدا شده».
