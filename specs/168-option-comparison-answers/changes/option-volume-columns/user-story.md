# User Story: Order volume and traded volume in the option comparison

## Feature Folder

`168-option-comparison-answers/changes/option-volume-columns`

## Layers / Area

Layers: backend, frontend
Area: AI, FinancialData, Telegram (text only), Notifications (evidence only)

## Priority

P2

## Complexity

S

## Depends On

168-option-comparison-answers (released)

## References

- `design-proposal.md` in this folder (approved at Gate A); BUG-078
- 168 `user-story.md` FR3, FR8, FR9; 168 `changes/option-card-no-sideways-scroll`
- Code: `OptionComparisonContracts.cs`, `OptionComparisonPolicy.cs`, `EfCoreOptionChainReader.Snapshot.cs`,
  `OptionComparisonTextComposer.cs`, `ConditionalTrackerEvaluationProcessor.cs`, `option-comparison-card.tsx`,
  `lib/chat/option-comparison.ts`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a user comparing options,
I want the order volume at the shown price and the day's traded volume as two named columns,
so that I can check both against the exchange's site and know what the price is valid for.

## Business Context

«حجم» is the sum of five levels of orders; users read it as traded volume and cannot find the number at the source. The
note beside it is wrong (BUG-078).

## Scope

The two figures in the comparison answer (card, text for web and Telegram, API payload), the note, and the note and evidence of the discount alert.

## Out Of Scope

Design section 3. BUG-079 is the change `167-option-chain-data-and-exercise-ranking/changes/final-session-read`.

## Functional Requirements

1. `TopVolume`: volume of the level where the fill starts, that is, the best level of the row's side with a price and a volume; ask for
   calls and puts, bid for covered calls. Null when the side has no order or the book is not current. It does not depend on the quantity.
2. `TradedVolume`: contracts traded in the session of the underlying's price. The daily row of that session wins; else the
   newest (`ReceivedAt`) intraday row of that session. Null without either. Never a maximum over the day: the exchange cancels trades after
   the close and the running total then falls (seen on 2026-12-01). It does not depend on the book being current.
3. Both are optional members; payload version 2. `AvailableVolume`, fill price, measures, highlights, ties and the choice of
   the alert are unchanged.
4. Card, version 2: «حجم عرضه (سطر اول)» or «حجم تقاضا (سطر اول)» and «حجم معاملات» replace «حجم». A null is «—», a known zero is ۰.
5. Card, version 1 (saved answers): «جمع حجم عرضه (تا ۵ سطر)» or «جمع حجم تقاضا (تا ۵ سطر)», without a traded volume column.
6. Text: the row says «حجم عرضه (سطر اول) n» or «حجم تقاضا (سطر اول) n», then «حجم معاملات n» when known.
7. Note, card and text: «قیمت هر ردیف برای تعداد قرارداد خواسته‌شده و از سفارش‌های همان زمان حساب شده است؛ برای تعداد بیشتر از حجم
   سطر اول، قیمت میانگین چند سطر است.» For version 1 only the part before «؛».
8. Alert: evidence gets `topVolume`; the note says the price is for one contract. Existing members stay.
9. The four-column table of a book that is not current does not change. The table appears from the smallest card width at which its
   12 columns need no sideways scroll; below it, cards.

## Data / Schema

Reads `IntradayTradeSnapshots` and `DailyInstrumentTrades`. No migration.

## API (if any)

`GET /api/v1/market/options/comparison`: two more optional members per row, version 2.

## AI Query Path (if any)

Unchanged; no prompt or routing change.

## UI (if any)

`option-comparison-card.tsx`, phone density included.

## Non-Functional Requirements

Two more queries per comparison, each bounded to one row per contract by an existing index; measured on PostgreSQL with 200 contracts
and 200 intraday rows each, under 50 ms together.

## Acceptance Criteria

- [x] AC-01: levels 724 × 281, 725 × 70, 735 × 26, 742 × 132, 743 × 109. One contract: 724 and 281. 300 contracts: the weighted
  average and 281. 700 contracts: «حجم ناکافی (۶۱۸)».
- [x] AC-02: covered calls show the bid side's level.
- [x] AC-03: traded volume per requirement 2: daily wins, newest intraday row even when it is smaller, another session gives «—».
- [x] AC-04: «حجم» alone is a header or label nowhere in card or text.
- [x] AC-05: the note is the one of requirement 7 in card and text; the alert's note is true.
- [x] AC-06: a saved version 1 answer opens per requirement 5.
- [x] AC-07: no sideways scroll at 320, 360, 390, 412, 640, 768, 1024, 1366 and 1440px in both themes; cards show both figures.
- [x] AC-08: existing tests of fill, measures, highlights, pins and alert decisions pass unchanged.
- [ ] AC-09: the stored traded volume of at least ten contracts equals the source's at the same time.
- [ ] AC-10 (owner): card and site agree for one contract.

## Assumptions

- The provider's `QTotTran5J` is the day's traded contracts; on the public site it equals the shown traded volume (21,375 for ضملت9036
  on 2026-12-01). AC-09 checks the stored value.
