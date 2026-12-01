# Order volume and traded volume in the option comparison

Status: Gate A: Approved by the owner on 2026-12-01 («Gate A تأیید»)

## Feature Folder   `168-option-comparison-answers/changes/option-volume-columns`
## Layers / Area    backend, frontend, telegram text · AI, FinancialData
## Priority         P2
## Complexity       S
## Depends On       168-option-comparison-answers (released)
## References       BUG-078, 168 `user-story.md` (FR3, FR8, FR9), 168 `changes/option-card-no-sideways-scroll`, `docs/domain-glossary.md`

## Request

Owner, 2026-12-01, with a screenshot of the card and of the source's page for ضملت9036: «ستون حجم زده 339 در صورتی که در
سایت منبع دیتا چنین عددی نیست. منظور از حجم چیه؟ حجم معاملات؟ یا حجم سفارش سمت عرضه؟». After the explanation the owner
decided: «سطر اول نشان داده شود، حجم معاملات هم ستون جدا».

## 1. Findings

1. «حجم» is `OptionComparisonRow.AvailableVolume`, the sum of up to five book levels of the side (ask; bid for covered calls).
   The card, the text (web and Telegram) and the discount alert use it.
2. The shown price is that of the asked quantity (one contract: level 1). The note «قیمت‌ها فقط برای حجم نمایش‌داده‌شده در
   سفارش‌های فعلی معتبرند» is therefore wrong beside a sum of five levels, and so is the note of the alert.
3. `AvailableVolume` is still needed: for «حجم ناکافی (n)» and for the tie of the highlights and of the alert (168 FR8).
4. Traded volume is already stored: `IntradayTradeSnapshots.Volume` (provider field `QTotTran5J`, the day's running total) during the
   session and `DailyInstrumentTrades.Volume` after it. `LatestMarketQuotes` does not carry it. No provider call and no migration is needed.
   That the stored figure equals the site's traded volume is to be checked against data before release (task).
5. An intraday row exists per trade time read, so the newest one per contract is needed; the index (`TradingInstrumentId`, `ReceivedAt`)
   serves it.
6. The answer is saved with the message: payload version 1, "add only optional members". Saved answers have neither new figure.
7. The call table has 11 columns with the theoretical ones and is shown from 40rem of card width; the change makes it 12.

## 2. Proposed design

### D1. Two figures per row

- `TopVolume`: contracts waiting at the best level with an order on the row's side, that is, the level where the fill starts.
- `TradedVolume`: contracts traded in the session of the underlying's price. Source: the daily row of that session if there is one, else
  the newest intraday row of that session. A contract without a row of that session gets null («—»), not zero and not an older
  session's figure.
- Both optional; payload version 2. `AvailableVolume` stays, with its use in finding 3 unchanged. Traded volume takes part in no
  ranking, highlight or fill.
- `OptionMarketContract` gets an optional traded volume; the snapshot reader reads it in two bounded queries (daily rows of the
  session; newest intraday row per contract). Other users of the snapshot are unaffected.

### D2. Card

| View | Columns that replace «حجم» |
|---|---|
| اختیار خرید، اختیار فروش | «حجم عرضه (سطر اول)» and «حجم معاملات» |
| کاورد کال | «حجم تقاضا (سطر اول)» and «حجم معاملات» |

Phone cards show both as detail lines. The four-column table of a book that is not current stays as it is. The width from
which the table is shown is measured again with 12 columns; if it must rise, the card layout takes over below it, so nothing scrolls sideways.

### D3. Note, text and alert

- New note: «قیمت هر ردیف برای تعداد قرارداد خواسته‌شده و از سفارش‌های همان زمان حساب شده است؛ برای تعداد بیشتر از حجم سطر اول،
  قیمت میانگین چند سطر است.»
- Text row: «… | حجم عرضه (سطر اول) 281 | حجم معاملات 21,375»; an unknown traded volume is left out.
- Alert: the note says the price is for one contract, and the evidence gets the top-level volume. Threshold and choice of contract unchanged.

### D4. Saved answers

A version 1 answer keeps its figure under the true name «جمع حجم عرضه (تا ۵ سطر)» («تقاضا» for covered calls) and the new note without
its second sentence. It gets no traded volume column.

## 3. Out of scope

- BUG-079 (final book and final price after 12:30:00): it belongs to the polling worker, which the practice (174) and the daily
  snapshot (172) also depend on. Proposed as its own change.
- The screener, the contract analysis and the practice page; they already say «سرخط» or show the level itself.
- Sorting or filtering by traded volume.

## 4. Alternatives considered

- **Sum of five levels under a clear label:** cannot be checked against the price beside it. Declined by the owner.
- **Volume in `LatestMarketQuotes`:** one read fewer, but a migration and two writers for one column.
- **`MAX(Volume)` of the day:** wrong when the exchange cancels trades and the running total falls.

## 5. Risks

| Risk | Mitigation |
|---|---|
| A wider table | D2 measurement at 640 to 1440px in both themes; cards below |
| Slower answer | two queries on indexes, measured on PostgreSQL with the largest underlying |
| Two sources disagree (daily and intraday) | the daily row wins, only for the same session; test |
| Saved answers | version 1 fixtures in card and text tests |

## 6. Acceptance criteria (draft)

- AC-01: levels 724 × 281, 725 × 70, 735 × 26, 742 × 132, 743 × 109: the row shows 724 and 281; for 300 contracts the price is
  the weighted average, the column still 281; for 700 «حجم ناکافی (618)».
- AC-02: covered calls show the bid side.
- AC-03: traded volume is that of the session of the underlying's price; another session or no row gives «—».
- AC-04: labels name side and level; «حجم» alone appears as a column header nowhere in the card or text.
- AC-05: the note is true for one and for several levels; the alert's too.
- AC-06: a version 1 answer opens with the name of D4 and no new column.
- AC-07: no sideways scroll at 320 to 1440px, both themes; phone cards show both figures.
- AC-08: highlights, fill price, measures and alert decisions are unchanged (existing tests and pins pass untouched).
- AC-09 (owner): a contract on the site and on the card, at the same time, agree.

## 7. Delivery after Gate A

Contracts, policy and reader → text and alert → card → tests (unit, PostgreSQL reader, card, browser) → docs and CHANGELOG (`Fixed`). No
migration, provider call, model call, switch or prompt change.
