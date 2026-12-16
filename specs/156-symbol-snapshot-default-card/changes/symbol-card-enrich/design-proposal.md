# Design proposal: richer symbol-only answer card (change to Feature 156)

**Status: Approved at Gate A by Kamran on 2026-12-16 (13:39 UTC, card «تأیید با پیشنهادهای پیش‌فرض»: OQ-567–569 as recommended)**
Planned change folder: `specs/156-symbol-snapshot-default-card/changes/symbol-card-enrich/`
Layers: backend, frontend · Area: AI, Conversations

## Owner's ask (2026-12-16)

When a message is only a symbol, the summary card appears. The owner asked:

1. The suggestion chips under the card should offer everything the symbol menu offers (the menu that opens when you click a symbol name).
2. Add «تحلیل تکنیکال {نماد}» to both: the chips and the symbol menu.
3. Show the three technical gauges on the card. Clicking them sends «تحلیل تکنیکال {نماد}».

## What exists today (checked in code, develop 922732b)

- The card is `SymbolSnapshotCard` (`src/frontend/src/components/app/symbol-snapshot-card.tsx`), built by
  `SymbolSnapshotUseCase` from three isolated sections (price, monthly sales, quarterly report) with a 2 s section
  timeout and a 4 s turn budget. It costs 1 credit.
- Its chips come from `SymbolSnapshotFollowUpSuggestionService`: at most 4 (monthly trend, full quarterly report,
  balance sheet, product mix). Each chip is kept only if its text really routes to its capability (interpreter check).
  The follow-up pipeline also caps every answer at 5 chips (`FollowUpSuggestionPipeline.MaximumPresentedActions`).
- The symbol menu is `symbolAnalysisPrompts` (`src/frontend/src/lib/chat/symbol-prompts.ts`, used by the desktop
  menu and the phone sheet): monthly sales, production+sales, quarterly, balance sheet, industry comparison, valuation
  gauges, option calls, option puts, hedge, major shareholders, and «پرسش دیگری…». Each optional item depends on a
  capability switch or a fact of the symbol (listed options, puts, industry comparable). It has no technical item yet:
  a code comment still says technical analysis is not answered.
- «تحلیل تکنیکال X» is answered by Feature 199 `technical_overview` (1 credit), from stored daily snapshots
  (`TechnicalOverviewQuery`); no indicator is computed at question time.

## Proposed design

### A. Technical section on the card (item 3)

- New fourth section «تحلیل تکنیکال» right under «آخرین قیمت»: the three daily gauges (oscillators, summary in the
  middle and larger, moving averages), same dial, colours and labels as the full technical card, plus the trading
  date of the snapshot.
- The whole section is one button: it sends «تحلیل تکنیکال {نماد}», with the hint «برای خلاصهٔ کامل تکنیکال بزنید».
- Data: a new isolated section in `SymbolSnapshotUseCase` that reads only the newest daily snapshot (no crossings,
  no pivots, no live quote), through the same `TechnicalOverviewQuery` so the numbers equal the full card. Same 2 s
  timeout; a failure or a missing snapshot hides the section and never fails the answer.
- Hidden when: technical overview is off, the symbol has no snapshot (new symbol, outside the analysed universe), or
  the gauge has no needle (coverage rule OQ-487) — then the label shows «پوشش ناکافی» as on the full card.
- Phone (360 px): the three gauges stay in one row with smaller dials. Checked in the mockup: no horizontal scroll.

### B. Chips = the symbol menu + technical (items 1 and 2)

- Chips in the menu's order, short labels: روند فروش ماهانه · روند تولید و فروش · گزارش فصلی کامل · ترازنامه ·
  مقایسه با صنعت · گیج‌های ارزش‌گذاری · تحلیل تکنیکال · اختیار خرید · اختیار فروش · پوشش ریسک · سهامداران عمده ·
  ترکیب فروش محصولات (kept: today's chip, not in the menu).
- Each chip sends the same sentence as the menu item and appears only under the same condition as the menu item
  (switch on, listed calls/puts for options and hedge, industry comparable, technical snapshot present) and only when
  its text routes to its capability (today's check stays).
- The snapshot's chips get their own cap of 12; the 5-chip cap stays for every other answer. Chips wrap onto lines
  (no horizontal scroll).
- «پرسش دیگری درباره X…» is not a chip: it only fills the composer, which is already under the answer.
- Symbol menu and phone sheet: add «تحلیل تکنیکال {نماد}» after the valuation gauges, shown when the API says the
  technical overview is available (new field `technicalOverview` in chat capability availability).

### C. Telegram and Bale

- The text answer gets one line under the price: «تحلیل تکنیکال (روزانه): خلاصه مثبت · اسیلاتورها خنثی ·
  میانگین‌ها مثبت قوی».
- The suggestion list shows the same chips as the web (up to 12).

## Owner decisions (recommendation in bold)

- OQ-567 Credits: **the gauges are part of the 1-credit card, no extra charge**; pressing them asks the full card,
  which costs 1 credit as today. Alternative: show them only to users with credit.
- OQ-568 Timeframe on the card: **daily only**; weekly stays on the full card.
- OQ-569 Telegram/Bale: **one text line + same chips** (as in C). Alternative: leave Telegram unchanged.

## Risks

- One more read in the card's 4 s budget: a stored-row read (~tens of ms); isolated, so it cannot fail the answer.
- Option facts list all underlyings; read once per card under the same section timeout, chips hidden on failure.
- The chip list and the menu list are written in two places (C# for chips, TypeScript for the menu). A test on each
  side pins the order and the sentences so they do not drift.

## Mockups

`mockups/` (source `mockups/card.html`): desktop light/dark, phone 360 light/dark, menu light/dark.
Orange outline on the light mockups marks new chips.
