# Broker-style terminal for the option practice

Status: Gate A: Approved by the owner on 2026-12-01 («Gate A تأیید، با پیشنهادها موافقم»; OQ-266 to OQ-270 = agent's proposals)

## Feature Folder   `174-option-paper-portfolio/changes/broker-style-terminal`
## Layers / Area    backend, frontend · FinancialData, cross-cutting
## Priority         P2
## Complexity       L
## Depends On       174-option-paper-portfolio (slice 1, released in 1.45.0)
## References       `docs/option-practice.md`, `docs/domain-glossary.md`, 174 `design-proposal.md` (D3, D4, D8, D10), 168 `changes/option-card-no-sideways-scroll`, OQ-243, OQ-250, OQ-252

## Request

Owner, 2026-12-01, with five screenshots (the practice page and a broker's option panel): «صفحه تمرین را شبیه صفحه
واقعی در پل معاملات یک کارگزاری درست کن». The screenshots show: underlying, expiry and display-type selectors; calls and
puts on the two sides of the strike; buy and sell carts per contract; below, tabs for open positions, orders, the day's
ledger and the day's trades; a sum row; "close position" per row.

The conventions of such a panel are followed. Names, logo, colours and artwork of the broker are not copied.

## 1. Findings (read-only discovery)

1. The page is a single narrow column; a contract is found only by typing its exact symbol. This is the main gap.
2. **The data exists.** Contracts, expiries, level 1, last price and session, open interest and the underlying price are
   read by `IOptionMarketSnapshotReader`, the theoretical value and IV by `IOptionChainAnalyticsUseCase`. No provider
   call, no migration and no worker change is needed.
3. `GET /api/v1/market/options/chain` has neither price changes nor the theoretical value, and its policy
   (`MarketSummaryRead`) is not one of the practice's. The practice has only `GET …/me/quote` (one contract).
4. The stored percentage of `LatestMarketQuotes` is the provider's change ÷ yesterday's price; whether that change belongs
   to the last or the closing price was not checked. The two percentages here are computed from the stored last, closing
   and yesterday's prices of one session instead.
5. `AuthenticatedActor` allows 60 requests a minute per user for the whole API, so refreshing must stay rare.
6. The order book sync runs every 60 seconds in the session when its switch is on. Refreshing faster shows nothing new.
7. The frontend already has `react-resizable-panels`, `vaul`, `cmdk`, `lucide` and the shadcn table, tabs and select.
   No new package.
8. `Signed` in `practice-ui.tsx` shows profit and loss with a sign and no colour (from D10). A broker uses green and red.
9. The page sits between the history and market columns, which leave too little width for a two-sided chain.
10. A broker executes at once and allows writing. The practice judges an order at most twice (D3) and has long positions
    only (OQ-243). A broker's look raises the expectation of an immediate trade, so the difference must be visible.

## 2. Proposed design

A working prototype with sample figures accompanies this proposal (link given to the owner in the conversation).

### D1. Layout, desktop (content width 1024px and more)

```
┌ تمرین اختیار معامله · شبیه‌سازی آموزشی؛ پول و سفارش واقعی نیست ───────────┐
│ موجودی آزاد | کنار گذاشته | ارزش قراردادها | جمع      روز بررسی | تنظیمات │
│ نماد پایه [اخابر ▾]  سررسید [۱۴۰۵/۰۹/۱۸، ۸ روز ▾]  نمایش [خرید و فروش ▾] ⚙ │
├──────────────── اختیار خرید ──────┬ اعمال ┬───── اختیار فروش ─────────────┤
│ نماد · عملیات · آخرین · ٪ · خریدار │       │ mirrored                       │
│ · فروشنده · نظری                   │  ATM  │                                │
╞═════════════════════ draggable, keyboard-operable divider ════════════════╡
│ موقعیت‌های باز | سفارش‌ها | گردش موجودی | معاملات | روزها | رویدادها           │
└───────────────────────────────────────────────────────────────────────────┘
```

- Calls right, puts left, strike in the middle, columns mirrored. The list opens at the strike nearest the underlying
  price, marked by a line with that price. In-the-money cells are shaded **and** named in a legend. A contract the user
  holds carries a badge with its number of contracts; one with a pending order carries a mark.
- Optional columns (remembered on the device): closing price and its change, level-1 depth, open interest, IV, volume is
  not offered (not in the chain data). Missing figures are «—», never 0.
- Prices are tabular figures; a row is 44px high; header row and strike column stay in place while scrolling.
- The market column is hidden and the history column is a rail **on this page only**, without changing the saved
  preference (OQ-268).
- Both themes of the application, with its own colours. No forced dark theme.

### D2. Order ticket

Green cart (buy) on any contract; red cart (sell) only for a held contract with something to sell. Otherwise the red cart
is disabled with its reason, because writing is out of scope (OQ-269). A click on a price of the book opens the ticket
with that price as the limit. The ticket is a side panel, so the chain stays visible. It has: contract terms, book, figures of 170, quantity
with steppers and 25/50/100% of what the free balance allows, limit price, reason, total, fee, largest loss, break-even,
the judging date and the standing sentence that the order may not be filled. The button stays «ثبت سفارش مجازی». All existing
rules, codes and the idempotency key are unchanged. «بستن موقعیت» opens the sell ticket filled with the sellable
quantity; it never sends by itself.

### D3. Lower panel

| Tab | Content | Source |
|---|---|---|
| موقعیت‌های باز | symbol, underlying, expiry, side, contracts, strike, average price, last trade, value, profit or loss, exercise request, close; sum row | `GET …/me` + last price (D5) |
| سفارش‌ها | filters فعال / نتیجه‌ها; judging date, limit, reserve, what each check saw, the reason, cancel | `GET …/me` |
| گردش موجودی | the ledger | history |
| معاملات | filled orders only: price, fee, date | history, filtered in the query |
| روزها، رویدادها | as today | history |

Average price = cost ÷ (contracts × size); cost is after fee and the column says so. Expiry reminders, term changes and
"no current price" stay visible in the row, not only in a tooltip. Settings, reset, erase and the limits of the
simulation move to a dialog and a standing link; the fixed label stays on the page itself.

### D4. Phone and narrow widths

Below 1024px of content width one side at a time (خرید or فروش segment, chosen from the same display selector). Under
640px each strike is a card of two lines: symbol, strike, last and change; buyer, seller and the cart buttons. No
sideways scroll. The ticket is a bottom sheet (`vaul`), the lower panel becomes tabs «زنجیره / موقعیت‌ها / سفارش‌ها / بیشتر».

### D5. API (additive; no migration, no new switch)

- `GET /api/v1/option-practice/me/underlyings` → symbols with a listed option, and the default one (OQ-270).
- `GET /api/v1/option-practice/me/chain?underlying=&expiry=` → underlying price and session, expiries, strikes with both
  sides (terms, last, closing, both changes, level 1, open interest, theoretical value, IV), time of the book and of the
  figures. `OptionPracticeReadSelf`, the same 503 while the switch is off, 404 for an unknown underlying or expiry.
- `GET …/me`: each position also gets `LatestPrice` and `LatestTradingDate` (OQ-267).
- `GET …/me/history?kind=trades`: filled orders, same cursor (the released parameter is `kind`).

Through `IPracticeMarketReader`, so the practice still has one way into market data. If the figures fail or their switch
is off, the chain is returned without them. *(Correction proposed with Gate B, not part of the Gate A approval: the released
quote form does not read `OptionAnalytics:ContractAnalysisEnabled`, so the chain should not either; only failing or
slow figures are left out.)* A chain of one (underlying, expiry) is computed at most once every 15 seconds
per process (bounded cache, at most 100 entries, one computation per key at a time), because all users see the same data.

Refresh: every 60 seconds, only while the tab is visible and the market is open; the page shows the time of the book, not
"live". A failed refresh keeps the last data and says that it is old.

### D6. Accessibility

One real table with a caption, two column groups and the strike as row header; every cart button named («خرید ضمخا۹۰۲۷»);
no meaning by colour alone; the divider works with the keyboard; focus moves to the ticket and returns to the button;
contrast 4.5:1 in both themes; reduced motion respected.

### D7. Wording

The four banned words stay banned and the fixed label stays on every view. The buttons say خرید and فروش with «مجازی» in the
ticket. No "fast order", no price flashing, no sound.

## 3. What does not change

Fill rule (D3 of 174), valuation and the daily record (D4), expiry and exercise (D5), balance, limits, permissions,
entry points and the worker. Unchanged also: no ranking, reward, provider or model call.

## 4. Out of scope

Live execution, partial fills, writing and margin, market depth beyond level 1, intraday charts, strategies of several
legs, saved layouts on the server, export to a file («ذخیره/بازیابی» of the screenshot), watchlists.

## 5. Alternatives considered

- **The page inside the current single column** with a chain above it: cheap, but it does not resemble a broker's panel.
- **Reusing `/market/options/chain`**: no new endpoint, but it needs three calls for one screen (chain and analytics of
  both sides) and a second permission and switch.
- **A separate full-screen shell without the application header**: closest to a broker, but a second navigation to keep.

## 6. Risks

| Risk | Mitigation |
|---|---|
| The look suggests real, immediate trading (OQ-242) | fixed label, «مجازی», judging date in the header and the ticket, no broker identity |
| A live-looking profit figure makes users trade more | estimate marked as such, never in the total; no animation |
| Load of the chain on the API | 15-second bounded cache, 60-second refresh, visible tab only; measured with the largest underlying before release |
| Large rewrite of a page released today | the existing ticket, order and history logic and their tests are kept; rollback is the previous image |
| Wide table on small laptops | two-sided only from 1024px of content width; otherwise one side |

## 7. Acceptance criteria (draft; finalised after Gate A)

- AC-01: choosing an underlying and an expiry shows every listed strike once, calls and puts on their sides, opened at
  the strike nearest the underlying price; a side without a contract is empty.
- AC-02: every figure equals the stored one or is «—»; the book's time is shown.
- AC-03: buying and selling from the chain creates the same order as today's form; a second click sends nothing twice.
- AC-04: the sell button is enabled only when something can be sold; its reason is readable without a mouse.
- AC-05: the sum row equals the rows; the estimate never enters the balance, the total or a stored record.
- AC-06: 320 to 1920px, both themes, no sideways page scroll; below 1024px one side at a time.
- AC-07: keyboard only and with a screen reader, an order can be found, placed and cancelled; axe reports nothing.
- AC-08: with the figures failing, the chain still answers; with the switch off, 503 and no entry point.
- AC-09: the fixed label and the judging date are on every view; the banned words are absent.
- AC-10: no new provider or model call; no migration; the saved sidebar preferences are unchanged after a visit.
- AC-11: 50 users on one underlying cause at most one chain computation per 15 seconds.
- AC-12 (owner): the page on a real phone and a 1366px laptop.

## 8. Questions for the owner

| ID | Question | Agent's proposal |
|---|---|---|
| OQ-266 | Colour of profit and loss. D10 of 174 uses a sign only. | Green and red **with** the sign, the same size for both, no celebration; also for price changes. Amends D10 |
| OQ-267 | Profit and loss with the last trade, as a broker shows it? Valuation stays end-of-day (OQ-252). | Yes, as a separate column «برآورد با آخرین معامله» with its date; never in the balance, the total or a record |
| OQ-268 | Page width. | Hide the market column and show the history column as a rail on this page only |
| OQ-269 | The sell cart on a contract that is not held (on a broker it writes an option). | Disabled, with the reason; writing stays out of scope (OQ-243) |
| OQ-270 | Underlying shown first. | The last one the user chose on this device; else that of an open position; else the one with the largest option trade value in the newest daily snapshot |

## 9. Delivery after Gate A

Detailed story and tasks for Gate B, in three steps: (1) the two endpoints and the chain, read-only; (2) the ticket and the
lower panel; (3) phone, accessibility and browser checks. Nothing is released before all three.
