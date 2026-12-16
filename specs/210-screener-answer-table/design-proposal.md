# Design Proposal: Screener answer table (one shell, no sideways scroll, pages of 10)

Status: Gate A: Approved by Kamran on 2026-12-16 for all three tables, on condition that nothing scrolls sideways (05:34 UTC). Paging part added from the owner's own proposal (05:33 UTC); its design is presented with the Gate B plan.

## Feature Folder

`210-screener-answer-table`

## Layers / Area

Layers: frontend | backend | database
Area: Scanner | Billing

## Problem (owner's screenshot of the F116 sales-growth answer, 2026-12-16)

- Symbol and company repeated, letter-spaced: every cell uses `.mono` (JetBrains Mono), which breaks Persian joining.
- A two-line «دنبال کردن نماد» pill in every row doubles the row height.
- Raw million-rial numbers, Latin digits, no unit (`8,818,637`).
- Growth `889.75` has no %, sign or colour although it is the column that matters.
- Period shown as Gregorian `۲۰۲۶/۱۰`.
- The same facts appear three times (answer text, filter chip, table status line).
- On a phone the table scrolls sideways.
- Page changes re-send the whole question (`changeScannerPage` in `use-chat-thread.ts`): a new answer, a new model parse, a full re-evaluation and a full charge.

## Who uses the table

`ScannerResultTable` in `src/frontend/src/components/app/message-list.tsx` renders three answers: F116 sales growth,
the P/E-P/S scanner (`EfCoreScannerExecutionService`), and the F204 market-filter expression screen. The F199 technical
screen (`technical-screen-card.tsx`) is its own card; it gets the same header, footer and paging, and keeps its row layout
(explain-why lines). F190 green ranking is out of scope.

## Design (mockups: project files `screener-table/screens/`, source `screener-table/mockup-source/`)

1. **Header**: icon, one-line title in words («بیشترین رشد فروش آبان ۱۴۰۵ نسبت به مهر»), muted subtitle (source and sort
   order), count badge («۴۷ نماد»), chips for the filter (green), the basis, and coverage with a small meter. «وضعیت: قابل
   استفاده» is dropped; Partial and mixed-period states show as an amber chip.
2. **Rows**: rank · bold symbol (tap asks the symbol's natural follow-up, e.g. «فروش ماهانه X») with the company muted
   beside or under it, hidden when equal to the symbol · numbers in Dastkhat FaNum, Persian digits · the headline metric
   last as a coloured badge (green ▲ / rose ▼) · a 28 px Binoculars follow button (check when followed).
3. **Sales growth**: columns named by month («فروش آبان», «فروش مهر»), sales in billion toman (one decimal under 1,000),
   growth badge with a thin bar (log scale vs the page's largest growth). Unit stated once in the footer.
4. **No sideways scroll (owner's condition)**: the card never scrolls horizontally. Container queries pick the layout: a
   fixed-layout table from 576 px of answer width for ≤ 2 data columns and from 768 px for 3–4; below that a stacked row
   list. At most 4 data columns; more values move to a muted second line. Long names truncate with an ellipsis. Checked by
   an automated test at every width from 300 to 1000 px.
5. **Answer text**: one sentence; period, basis and coverage live in the card. Inferred-basis note and warnings stay.

## Paging (owner's proposal 2026-12-16 05:33 UTC)

- 10 rows per page for every filter answer (TSETMC technical, Codal sales growth / P/E-P/S, market-filter expression,
  combined).
- The footer shows «۱–۱۰ از ۴۷» and a full-width «۱۰ نماد بعدی · ۲ اعتبار» button. The next rows are **appended to the
  same card** (no new answer, no repeated question, no model call). Rows already shown are not charged again.
- Each further page of 10 costs 2 credits. Other answers keep their credits.
- **No full re-fetch per page**: the first answer evaluates the filter once and saves the ranked result (symbol order and
  the row values, at most 500 rows) as a screen snapshot for that answer, for 7 days. «بعدی» reads only the next 10 rows
  from the snapshot: no re-evaluation and no market-wide read. The order stays the same as the first page even if prices
  change meanwhile; the header keeps the «as of» time. After expiry the button re-runs the screen (and says so).
- Why not SQL `ORDER BY … LIMIT 10` per page: ranking still has to evaluate every candidate (sales growth is computed in
  memory from monthly rows; technical conditions from snapshot rows), and recomputing it on every page would cost more
  and could shuffle the order between pages. The snapshot gives one evaluation per question.
