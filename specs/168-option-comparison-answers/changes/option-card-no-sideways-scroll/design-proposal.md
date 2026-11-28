# Design Proposal: Option Comparison Card Without Sideways Scroll

Status: Gate A: Approved by the owner on 2026-11-29 («گیت A و B تأیید»)

## Feature Folder

`168-option-comparison-answers/changes/option-card-no-sideways-scroll`

## Layers / Area

frontend · AI

## Request (owner, 2026-11-29)

A phone screenshot of the «اختیار خرید اخابر» answer shows the contract table scrolling sideways. The table must
not scroll horizontally; redesign it.

## Today

- `src/frontend/src/components/app/option-comparison-card.tsx` renders one `<table>` with `min-w-[34rem]` inside
  `overflow-x-auto`. On a phone the table is always wider than the card, so it scrolls sideways, even in the
  stale-book case that has only four columns (screenshot).
- With a current order book the call view has up to 11 columns (symbol, strike, ask, effective cost, distance
  to share price, time value, implied annual rate, leverage, volume, theoretical price, implied volatility); puts
  have 7 and covered calls 7. No phone width fits these as columns.
- Feature 125's industry comparison already solved the same problem: the layout follows the answer's own width
  with CSS container queries, and the phone workspace (compact density) always gets cards
  (`src/frontend/src/components/app/industry-comparison/industry-comparison.tsx`).

## Proposal

Reuse the Feature 125 pattern. No backend, API or wording change; the server still owns every figure.

1. **Layout follows the card's width, not the viewport** (`@container`). An open sidebar or browser zoom picks
   the layout that fits.
   - Card width ≥ 40rem (desktop chat): the table, as today, but `table-fixed` with no minimum width and no
     inner scroll; headers and cells wrap.
   - Narrower, and always in the phone workspace (`useAnswerDensity() === "compact"`): **one small card per
     contract**, stacked vertically.
2. **Contract card** (current order book):

   ```
   ┌───────────────────────────────────────┐
   │ ضمخا۹۰۲۱                  اعمال ۱٬۰۰۰ │
   │ [نزدیک به قیمت سهم] [کمترین هزینهٔ مؤثر] │
   │ ┌──────────┬──────────┬──────────────┐ │
   │ │ عرضه     │ هزینهٔ مؤثر│ نسبت به قیمت سهم│ │
   │ │ ۵۴۴      │ ۱٬۵۴۵    │ ۳٫۸٪ بالاتر    │ │
   │ └──────────┴──────────┴──────────────┘ │
   │ ارزش زمانی: ۵۵ · نرخ ضمنی سالانه: ۱۸۳٪ │
   │ اهرم: ۲٫۷ · حجم: ۱۰                    │
   └───────────────────────────────────────┘
   ```

   - Top line: symbol (bold) and strike price.
   - Badges as today (nearest to the share price, server highlights, «حجم ناکافی» / «بدون سفارش»), text not
     colour.
   - Three large tiles for the figures the view compares:
     - Call: ask, effective cost, distance to share price.
     - Put: ask, effective sale price, distance to share price.
     - Covered call: bid, yield if exercised, annualised.
   - The remaining figures of the view on wrapping «label: value» lines in smaller text (time value, implied
     annual rate, leverage, volume, theoretical price, implied volatility, protection cost, yield without
     exercise). Nothing is dropped and nothing needs a tap.
   - The requested contract keeps its outline; the nearest-to-money contract keeps its tint and badge.
3. **Stale order book** (the screenshot case, four columns: symbol, strike, last trade, open interest): a
   four-column fixed table at every width. It fits a 320px phone once the minimum width is removed, and stays
   easier to scan than cards.
4. Unchanged: tabs (view, expiry), the collapsed «نمایش بدون سفارش‌ها» group, the notes and footer, the order of
   rows (strike order from the server), the data, desktop look at ≥ 40rem apart from the removed inner scroll.

## Alternatives considered

- **Keep sideways scroll, freeze the symbol column**: still scrolls; rejected by the request.
- **Cards at every width**: desktop loses column-wise comparison across contracts; rejected.
- **Hide columns on phones**: drops figures the server computed (for example leverage); rejected.
- **A per-card «جزئیات» toggle for secondary figures**: shorter cards, but one tap per contract to compare;
  rejected in favour of the small always-visible detail lines.

## Risks

- Both layouts are in the DOM and CSS hides one (as in Feature 125); hidden nodes leave the accessibility tree
  with `display: none`. Unit tests must query inside the layout they check.
- A long call chain (11 contracts) becomes a longer vertical list on a phone; the collapsed group still keeps
  unfillable contracts out of the default view.

## Acceptance criteria (draft)

- AC-01: At 320, 360 and 390px, in both themes and both fixtures (current and stale book), neither the page nor
  the card scrolls sideways, and every contract's figures are readable.
- AC-02: In the phone workspace every current-book view shows contract cards with the three main figures and all
  other figures of that view; nothing that the table shows is missing.
- AC-03: The stale-book view shows a four-column table without sideways scroll at every width.
- AC-04: At a card width ≥ 40rem the table is shown, with no inner sideways scroll.
- AC-05: Badges, the requested-contract mark, tabs and the collapsed group behave as today; text contrast stays
  ≥ 4.5:1.

## Plan (for Gate B)

1. Frontend: split `option-comparison-card.tsx` into the table and the contract-card list; container-query
   switch and compact-density rule; per-view tile and detail field lists next to the existing column lists
   (one owner for labels).
2. Tests: update `option-comparison-card.test.tsx` (query within each layout; card content per view; stale-book
   table); extend `scripts/option-comparison-card.browser.mjs` to assert no sideways scroll inside the card and
   the layout per width; refresh the screenshots under `specs/168-option-comparison-answers/evidence/browser/`.
3. Docs: `docs/option-comparison-answers.md` layout note; `specs/README.md` entry.
4. Verify: Vitest for the card, the browser check, lint, typecheck of touched files.
