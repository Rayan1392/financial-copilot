# Feature 172 — Frontend Delivery Report

Status: frontend implemented and checked in a local browser on 2026-11-30. Not released. Real-device
and live-app checks are still open (section 9).

This report traces to `ux-requirements.md` (sections 1–11) and to the UI section and AC-08..AC-12 of `user-story.md`.
Section 1 is the component plan, written before any component code (task 6.1). Sections 2–9 cover the items of UX
section 11.

## 1. Component plan (task 6.1, written before coding)

### What exists and is reused

| Piece | Where | Reuse |
|---|---|---|
| Card shell (`section @container rounded-2xl border bg-card p-4 sm:p-5`, `aria-labelledby`) | `option-analytics-card.tsx`, `option-scenario-card.tsx` | The screen card uses the same shell. |
| `FigureText`: «—» plus the server's reason (`data-testid="figure-reason"`) | `option-analytics-card.tsx` | Moved to a shared module. Its output is unchanged. The screen rows use it. |
| `Flags`: text plus an icon, `role=status` | `option-analytics-card.tsx` | Moved to the shared module. Its output is unchanged. It is used in the expanded screen row. |
| `Tile` (`rounded-md bg-muted/50`) | `option-analytics-card.tsx` | The phone contract cards follow the same pattern. |
| Popover (Radix) | `components/ui/popover.tsx` | Term help. It opens on tap or click, and from the keyboard with Enter or Space. |
| `AnswerDensityContext` (`compact` in `/m`) | `answer-density.ts` | Compact density always uses the phone cards. |
| Formatters (`formatOptionMoney`, `formatOptionPercent`, `formatOptionDate`, `formatOptionDateTime`, `toPersianNumerals`) | `option-comparison.ts`, `format/persian.ts` | Used for all numbers and dates. No new money or date formatter. |
| Toggle button style (`rounded-full border …`) | `option-scenario-card.tsx` | Used for show more and the sort reset. These are `min-h-11` (44px) wherever the card is narrow. |
| HTML bars (`bg-muted` track, `aria-hidden`, plus a text sentence) | Volatility chart | Used for the IV rank range bar and the percentile bar. |
| Browser check harness (vite on port 0, fixture HTML, `minContrast`, `sidewaysProblems`) | `scripts/option-analytics-card.browser.mjs` | Pattern reused by `scripts/option-screen-card.browser.mjs`. The axe-core call follows `scripts/mobile-workspace.browser.mjs`. |

`chart.tsx` (Recharts) is not used. The IV history is two one-value bars, and plain HTML draws them more legibly at
320px than a chart would. The Feature 170 volatility bars already work this way.

### Files

- `src/lib/chat/option-analytics.ts`:
  - payload types for version 4 (`screen`, `impliedVolatilityHistory`);
  - the `close` price basis text;
  - `hasOptionAnalyticsCard` for `Screen`, true when there are rows, as in the server's `HasCard`;
  - the IV-history wording `OPTION_IV_HISTORY`, which mirrors `OptionAnalyticsWording.History*`.
- `src/lib/chat/option-screen.ts` (new):
  - the screen's Persian wording, which mirrors `OptionAnalyticsWording.Screen*`;
  - the filter chip text, which mirrors the server's `FilterText`;
  - the term-help texts;
  - the client reorder of the rows already in the answer. It uses the server's rule: values in the chosen direction, missing values last, contract symbol (ordinal) as the tie-breaker, and the absolute value of effective leverage. It computes no figure;
  - text helpers.
- `src/lib/chat.functions.ts`: `optionScreen?: boolean` on `ChatCapabilityAvailability`.
- `src/components/app/option-analytics-parts.tsx` (new): `Flags`, `FigureText` and `TermHelp`, shared by the analytics cards and the screen card.
- `src/components/app/option-screen-card.tsx` (new): `OptionScreenCard`.
- `src/components/app/option-analytics-card.tsx`:
  - dispatches `Screen`;
  - adds the volatility card's IV-history section;
  - imports `Flags` and `FigureText` from the shared module.
- Fixtures, tests and the browser script. The full list is in section 7.

`message-list.tsx` and `assistant-block-mapper.ts` need no change. They already pass `optionAnalytics` through and draw
`OptionAnalyticsCard` behind `hasOptionAnalyticsCard`.

## 2. Frontend architecture and component decisions

- **The server owns every figure.** The card formats and lays out values. The only client logic is reordering the rows
  already in the payload, with the server's rule (UX 8: no calculation logic is duplicated).
- **One wording owner per card**:
  - `option-screen.ts` holds the screen wording;
  - `option-analytics.ts` holds the IV-history wording.
  - Both are part of the wording list that the test scans for «بهترین», «مناسب», «پیشنهاد» and «فرصت».
  - Strings the text answer also uses are copied verbatim from the server constants, and a test checks several of them.
- **Layout follows the card's own width, never the viewport.**
  - The table is drawn at a container width of at least 40rem; below that, contract cards.
  - The phone workspace (compact density) always uses cards.
  - The card therefore behaves the same in the web chat, the `/m` workspace and any narrower host.
- **Shared pieces**: `Flags`, `FigureText` and `TermHelp` moved into `option-analytics-parts.tsx`, because both cards use
  them (task 7.2). `Flags` and `FigureText` render exactly as before; the Feature 170 browser check re-confirms this
  (section 6).
- **Sorting vocabulary**: the seven server sort keys only, so the order the card shows can always be asked of the
  server with the same words. Effective leverage and theta-to-price have no table column. A wide card can still show
  the server's order for them (the order line names it), but its headers cannot pick them; the narrow sort control can.
- **Empty result**: the chat shows the server's text answer, because `hasOptionAnalyticsCard` follows the server's
  `HasCard` (rows > 0). The card also has a designed empty panel for a payload drawn directly. That panel is covered
  by a test and a screenshot.
- **Loading and request errors**: the card renders a stored answer and fetches nothing. These states are the chat's
  existing progress and error notice, unchanged (user story, UI).
- **No new dependency.**

## 3. Desktop UX (wide card)

- **Header**:
  - title and scope («غربال اختیار معامله — همهٔ بازار» or the underlying);
  - the counts sentence;
  - the order line, with «(پیش‌فرض)» when the server chose the order. The line follows the user's reordering.
- **Filter chips**: a read-only list (`ul`/`li`, no buttons). «بدون فیلتر» appears when there are none. Signed
  difference bounds are written in words («۲۵٫۰٪ پایین‌تر تا ۲۵٫۰٪ بالاتر»).
- **Data times**: three labelled lines.
  - The snapshot line covers price, theoretical value, volatility and Greeks: end of day plus the computation time.
  - The current-book line covers bid/ask, spread and depth.
  - The open-interest line.
  - A book that is not current gets its own line text plus a notice with an icon (AC-08).
- **Table**: nine columns, as fixed in the user story.
  - Cells have two lines:
    - contract: symbol, side and underlying, strike;
    - market price: the basis;
    - difference: the words;
    - IV: the ratio to HV90;
    - spread: the depth on both sides.
  - `table-fixed` with fixed column shares, so nothing scrolls sideways.
  - Numbers use tabular figures and start alignment (right in RTL), so their units digits line up.
  - Signed figures (delta, Greeks) are wrapped in an LTR isolate, so the minus sign stays with its number.
- **Sorting**:
  - sortable headers: difference, IV÷HV90 (on the IV column's second line), spread, open interest and days to expiry;
  - each is a `button` inside a `th[aria-sort]`;
  - the active column is bold and has an arrow icon (not colour alone);
  - a reorder that leaves more matching contracts out says so: «ترتیب تازه فقط ۵۰ ردیفِ همین پاسخ را جابه‌جا می‌کند؛ ۱۳۷ قرارداد با فیلترها جور بود…»;
  - «ترتیب پاسخ» restores the server order.
- **Row expansion**: a chevron button in the contract cell (`aria-expanded`, `aria-controls`) opens a full-width row
  with the rest of the figures:
  - underlying price, moneyness, expiry, contract size, the full basis text;
  - HV90 and IV÷HV90, effective leverage, theta-to-price;
  - gamma, theta, vega and rho;
  - bid/ask and their depths, volume, trade value;
  - the flags.
- **Show more**: the first 20 rows, a «۲۰ ردیف از ۵۰ ردیف این پاسخ» line, then «نمایش ۳۰ ردیف دیگر». Once open,
  the button reverts to the first 20.
- **Neutral difference**: an unsigned amount plus «بالاتر از بازار» or «پایین‌تر از بازار», in the foreground colour.
  The test asserts that no gain or loss colour class is used.
- **Term help**: a `?` popover on the theoretical value, difference, IV, delta, spread and open-interest headers, and in
  the expanded row for effective leverage and theta-to-price.

## 4. Mobile UX (narrow card and `/m`)

- **Contract cards** show the nine items of UX section 3, always in the same place:
  - symbol plus a side chip;
  - underlying and strike;
  - days to expiry, at the end of the header;
  - a fixed grid of market price (basis), theoretical value, difference, IV (with ÷HV90), delta and spread (with depth).
- The grid has 2 columns below about 304px of card width (the 320px phone) and 3 columns above it.
- Open interest and the remaining figures sit behind a full-width «جزئیات» toggle (44px).
- **Sorting**: a labelled native `select` «ترتیب ردیف‌ها» (44px) plus a direction toggle that shows its direction in
  text (44px), then a «معنی اصطلاحات» popover that lists every term.
- Every control is at least 44 × 44px at phone widths; the browser check asserts this, including after show more.
  Term-help buttons keep their 44px target with negative margins, so the line height does not change.
- Nothing scrolls sideways at 320px. Long Persian names joined with a ZWNJ, 8-digit prices and 7-digit depths wrap
  inside their cell.

## 5. IV history (volatility card)

- The section appears per side, calls then puts, after the at-the-money list:
  - the latest value with its date and contract;
  - **rank**: a min–latest–max range bar (track plus marker; minimum at the start, maximum at the end in RTL) with the server's sentence;
  - **percentile**: a separate fill bar from 0 to 100%, with the plain sentence;
  - each measure has its own term help explaining the difference: rank depends on the minimum and maximum only, percentile on every day;
  - the window line (observations, dates, maximum trading days), a backfill note with an icon when closing prices were used, and once, the basis sentence plus «بالا یا پایین بودن این دو عدد به‌تنهایی نشانهٔ خرید یا فروش نیست.» (UX 4).
- **Insufficient history** (fewer than 60 observations) gets the «تنها ۳۷ روز داده هست…» note and no bars.
- **No history** gets «هنوز تاریخچه‌ای…».
- **A flat range** gets the flat-range sentence instead of a rank bar.
- Nothing missing is drawn as 0. A real percentile of 0% is drawn, because it is a value.
- Both bars use neutral foreground tints, not the brand green; see finding F8.
- Payload versions 1–3 (no `impliedVolatilityHistory`) and `null` or `[]` render exactly as before (test).

## 6. RTL and theme compatibility

- The fixture page is `lang="fa" dir="rtl"`.
  - Latin and Persian-digit symbols are shown with `toPersianDigits`, like the other option cards.
  - Jalali dates and Tehran times use the existing formatters.
  - Money uses «٬» and decimals use «٫».
- Only semantic tokens are used: `foreground`, `muted-foreground`, `muted`, `border`, `card` and `popover`. There are
  no hard-coded colours.
- The lowest text contrast found in either theme at any width is **4.98:1** (dark, muted text on the card). The check
  requires ≥ 4.5:1.

## 7. Automated and browser-based test results

| Check | Result |
|---|---|
| `npx vitest run` on the new and touched card tests (`option-screen-card`, `option-analytics-card`, `message-list`) | 3 files, 47 tests passed |
| `npm run test` (whole suite, final run) | 858 passed, 3 failed (101 files: 95 passed, 6 failed); all failures pre-existing and outside this change. See below. |
| `npm run typecheck` | 37 errors in 17 files, the same as `specs/test-baseline.md`; none in a changed file |
| `npm run lint` with `endOfLine: auto` | 0 problems in changed or new files. The rest of the tree has pre-existing formatting problems in files this change does not touch. |
| `npm run build` | Passed |
| `npm run test:option-screen-browser` | **210 of 210 cases passed**. See the scope below. |
| `npm run test:option-analytics-browser` (Feature 170, rerun for task 8.3) | 42 of 42 cases passed (exit 0); `Flags`/`FigureText` moved without visual change |
| `npm run test:option-scenario-browser` (Feature 171, rerun for task 8.3) | 84 of 84 cases passed (exit 0) |

**Whole-suite failures** (the first run had 6 failed tests; the final run has 3):

- The three `option-screen-card` failures were the 5-second default timeout in the loaded full run, while the browser
  check was also running. They now have a 30-second describe timeout and pass.
- The three other failures are pre-existing and are in files this change does not touch:
  - `fa-terminology`, on `profile-editor.tsx` and a grounded-answer fixture;
  - a `markdown-message` quarterly-table digit expectation;
  - a `monthly-product-trend-chart` message.
- Three `scripts/*.browser.test.mjs` files also failed, with an esbuild "TextEncoder invariant" environment error.

**Browser check scope** (`scripts/option-screen-card.browser.mjs`, Chrome headless, playwright-core):

- **Fixtures**: seven.
  - `full`: 50 rows, whole market. It includes long symbols, a 9,876,543-rial price, 12,345,678 open interest, a
    987,654,321,000-rial trade value, one-sided, empty and not-current books, solver failures, and missing HV and Greeks.
  - `stale`: one underlying, book not current.
  - `partial`: six rows, each missing some figures.
  - `empty`.
  - `iv-full`, `iv-backfilled` (with a flat range) and `iv-insufficient` (37 days, and none).
- **Matrix**: 320, 375, 390, 414, 430, 768, 1024, 1280, 1440 and 1920px, in dark and light, plus compact density at
  the five phone widths. 7 × 2 × 15 = 210 cases.
- **Assertions per case**:
  - no page or in-card sideways scroll, before and after expansion, sorting and show more;
  - the table when wide and the cards when narrow;
  - the three data times, the stale-book notice and the chips;
  - missing figures show a reason, and the rows contain no bare zero;
  - 20 rows, then all rows after show more;
  - keyboard expansion (Enter) and collapse (Space);
  - keyboard sorting: Enter on a header twice switches `aria-sort` between ascending and descending; on a narrow card,
    ArrowDown on the sort select and Space on the direction toggle;
  - the reorder note and reset;
  - text contrast ≥ 4.5:1;
  - 44px targets at phone widths;
  - axe-core (`wcag2a/aa`, `wcag21a/aa`, `wcag22aa`), scoped to the card, with no serious or critical finding (at 1280
    and 390px, and compact 320px);
  - IV: the bars, notes and sides per fixture, and that term help opens from the keyboard.
- The result is written to `evidence/browser/browser-check.txt`.

**Vitest coverage** (`option-screen-card.test.tsx`, 23 tests): every UX section 7 state that the card itself draws:

- empty, insufficient IV history, missing figures, stale book, backfilled history and partial data;
- expanded and collapsed rows, and show more;
- header sorting with `aria-sort`, the note and reset, and the narrow select and direction toggle;
- the client sort rule (direction, missing last, tie-breaker, absolute leverage);
- filter text, the difference words and neutral colour;
- term popovers;
- `hasOptionAnalyticsCard` and the mapper for `Screen`;
- the version 1–3 volatility payloads.

## 8. Responsive screenshots and review rounds

Screenshots are in `evidence/browser/`. All are full page.

- `full-{dark,light}-{320…1920}.png`: all ten widths.
- `*-1280-expanded.png` and `*-390-expanded.png`: an expanded row.
- `*-390-compact.png`: the `/m` density.
- `stale-*`, `partial-*`, `empty-*` and `iv-*`.

**Review round 1** (first capture plus measurements). Each finding was fixed and then recaptured:

- **F1** The wide table stuck out by 5px at a 680px card. The expiry dates under days-to-expiry and the 8-digit values
  did not fit their columns.
  - Fix: the expiry date moved to the expanded row, column shares were rebalanced, cell padding is now `px-1`, and
    `overflow-wrap:anywhere` is a fallback for the largest values only.
- **F2** Header term-help icons wrapped onto their own line and pushed the header text unevenly.
  - Fix: the label block wraps and the icon sits in a fixed corner.
- **F3** Header text could not wrap (a flex row) and overflowed.
  - Fix: header labels and sort buttons wrap as text.
- **F4** A long underlying name joined with a ZWNJ («ستاره‌خلیج‌فارس») overflowed the contract cell.
  - Fix: the contract cell may wrap anywhere.
- **F5** At 768px the delta column (7%) could not hold «دلتا» plus its help icon.
  - Fix: it is now 8%; the contract column is now 14%.
- **F6** On phones, an 8-digit theoretical value broke in the middle of the number.
  - Fix: figure text is 13px and the tile padding is smaller, so 8-digit values fit at 375px and above. A 2-column grid
    is used at 320px.
- **F7** The depth pair wrapped with an orphan slash.
  - Fix: each side is unbreakable, and the pair breaks only after the slash.
- **F8** The percentile bar used the brand green, which reads as "good".
  - Fix: it uses a neutral foreground tint (UX 4, «avoid implying … opportunity»).
- **F9** The fixture page was narrower than the real chat column (`max-w-3xl` against the chat's `max-w-4xl`, `md:p-8`).
  - Fix: the fixture mirrors the chat, so the 1024–1920px shots show the true table width (card about 830px).

**The check script itself had two bugs**:

- the rows with missing figures in `full` sit below row 20 in the default order, so that fixture now checks reasons
  after show more;
- the header locator used a scoped `has`, now replaced by `ancestor::th`.

**Review round 2** (after the fixes: `full-light-320`, `full-dark-1280`, `partial-light-1280-expanded`, `iv-*-390`):

- No sideways scroll.
- Headers are even, and numbers line up.
- Bid/ask order reads right-to-left as bid / ask, matching its label.
- Missing figures show «—» and a reason.
- Both IV bars are distinct and neutral.

The remaining concerns are in section 9.

## 9. Accessibility verification, limitations and unresolved UX concerns

**Verified (headless Chrome)**:

- axe-core reports no serious or critical finding.
- Keyboard operation: sort headers, the sort select and direction toggle, row and card expansion, show more, and term
  popovers (Enter, Space, Escape).
- `aria-sort`, `aria-expanded` and `aria-controls` are set. The table has an `sr-only` caption, and each phone card is
  an `article` labelled by its symbol.
- Bars are `aria-hidden` and their sentences are text.
- Flags and the stale-book notice are text with an icon.

**Not verified**:

- Real devices (iOS Safari, Android Chrome, the installed PWA).
- The live app, with the real chat column, sidebar and `/m` shell. The fixture mirrors the chat's widths but is not
  the app.
- A screen reader (NVDA, VoiceOver).
- Popovers near the screen edge on a real phone keyboard.
- Real production payloads. Only fixtures were used; no backend or live model call was made.

**Unresolved UX concerns, for the owner**:

1. **Repeated reasons.** When the market price is missing, the same reason («قیمت بازار امروز وجود ندارد») appears in
   the market-price, difference and IV cells of that row. This is accurate but repetitive. A per-row single reason
   would need a rule for which figures share a cause. It is not changed.
2. **Sorting on a wide card.** A wide card cannot sort by effective leverage or theta-to-price from its headers,
   because those figures have no column. The narrow sort control can, and the server's order for them is shown and
   named. Adding the sort control to wide cards too would duplicate the headers.
3. **Hover.** Term help opens on tap, click or keyboard, not on hover alone; the Radix popover is used for both mouse
   and touch.
4. **Empty result.** In the chat, an empty result is the server's text answer, not the card's empty panel, because
   the card follows the server's `HasCard`. Showing the panel in chat would need the server to send a payload without
   rows.

**Backend changes needed**: none for this frontend. The payload fields used are exactly those of
`OptionScreenAnalysis`, `OptionScreenRow` and `OptionImpliedVolatilityHistoryView` (version 4).
