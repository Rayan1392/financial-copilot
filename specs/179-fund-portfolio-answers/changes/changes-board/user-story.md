# User Story: Changes Board On The Fund Portfolio Card

## Feature Folder

`179-fund-portfolio-answers/changes/changes-board`

## Layers / Area

Layers: frontend
Area: FinancialData · Conversations

## Priority

P2

## Complexity

S

## Depends On

179-fund-portfolio-answers (released in v1.48.0)

## References

- `specs/179-fund-portfolio-answers/user-story.md` — section «UI», chat card item 4 (changes), which this change replaces.
- Mockup reviewed at Gate A: https://claude.ai/artifact/ACZAmtSdZXzNg1WNxrz3Sj
- Code: `src/frontend/src/components/app/fund-portfolio-card.tsx`, `src/frontend/src/lib/chat/fund-portfolio.ts`.
- Payload: unchanged (requirement 18 of Feature 179). No backend change.

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a user reading a fund's monthly portfolio card,
I want to see at a glance which shares the fund entered and which it left, with large symbols, and to open the details of a symbol with a click,
so that I understand the fund's moves without reading rows of identical text chips.

## Business Context

The owner reviewed the released card (2026-12-02): the changes section is four rows of identical text chips, symbols are 12 px and as light as the amounts next to them, «میلیارد تومان» repeats in every chip, and entries look exactly like exits.

## Scope

The changes section of the chat card only: the four counters, the default view under them, the filtered view, and a details panel. The header, summary tiles, asset mix, top holdings and footer stay as they are.

## Out Of Scope

- Payload, API, backend, Telegram text answer.
- Cross-fund questions («کدام صندوق‌ها فولاد خریدند؟», `specs/backlog.md` rows 3 and 5).

## Functional Requirements

1. **Counters.** The four counters stay filters. Each carries its colour (emerald for «ورود» and «افزایش», rose for «خروج» and «کاهش») and an icon beside its word.
2. **Entries and exits board.** With no filter, two columns side by side: «ورود به پرتفوی» (emerald, sign-in icon, count) and «خروج کامل» (rose, sign-out icon, count).
   - Each symbol is a large, bold button (17 px).
   - Next to it: the month-end weight for an entry, the sale amount for an exit. The exit column header names the unit once («فروش · میلیارد تومان»).
   - Under it, a thin bar sized against the largest value of its column.
   - A column shows at most six symbols; «همه (n)» turns on that column's filter. A column with no symbol says so in one line.
3. **Purchases and sales.** «بیشترین خرید و فروش ماه» with the unit once in its header: the purchases group (emerald) then the sales group (rose), one row per symbol with the symbol, a horizontal bar and the amount. All bars use one scale, the largest amount of both groups.
4. **Filtered view.** One column in the filter's colour, with the same symbol buttons. The figure is the weight for entries, the sale amount for exits and the signed change in share count for increases and decreases.
5. **Details.** A click on a symbol opens a panel under its section; one panel at a time. The panel shows:
   - the symbol (or report name), the change word with the signed change in share count, and the «سهام جایزه» and «نام گزارش» tags when they apply;
   - the report name when a symbol is shown;
   - share count at the beginning → end of the month;
   - month-end weight and value, the month's purchases and sales.

   A second click on the symbol, the close button or Esc closes it. Changing the filter or the month closes it.
6. **Answer picture.** The shared image draws the board and the bars without buttons, without the details panel and without the six-symbol limit.
7. **Accessibility.** Colour is never alone: every column and group has an icon and a word; each symbol button's accessible name carries the symbol, the change word and the figure; buttons expose `aria-expanded`; touch targets are at least 44 px; nothing scrolls sideways at 360 px.

## Acceptance Criteria

- [x] AC-01: With no filter, the card shows the entries and exits columns with their counts, large symbol buttons and one bar each.
- [x] AC-02: The purchases and sales rows share one scale: the largest amount has the full bar.
- [x] AC-03: A click on a symbol opens its details (share counts, weight, value, purchases, sales); a second click, the close button or Esc closes it.
- [x] AC-04: A column with more than six symbols shows six and «همه (n)», which turns on its filter.
- [x] AC-05: The answer picture has no buttons and no details panel, and lists every entry and exit.
- [x] AC-06: No sideways scroll at 360 px; each symbol button is at least 44 px high.
- [ ] AC-07: The owner checks the card on a phone and on desktop (owner's check).

## Assumptions

- Amounts and weights come from the payload as today (rial, fractions); the card keeps formatting them with the existing helpers.
