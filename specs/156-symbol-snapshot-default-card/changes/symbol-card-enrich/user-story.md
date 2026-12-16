# User Story: Richer symbol-only answer card (technical gauges, full suggestions)

## Feature Folder

`156-symbol-snapshot-default-card/changes/symbol-card-enrich`

## Layers / Area

Layers: backend | frontend
Area: AI | Conversations | Telegram

## Priority

P2

## Complexity

M

## Depends On

156-symbol-snapshot-default-card, 199-technical-analysis (phase 1 overview, released)

## References

- `specs/156-symbol-snapshot-default-card/changes/symbol-card-enrich/design-proposal.md` (approved at Gate A 2026-12-16)
- `specs/156-symbol-snapshot-default-card/user-story.md`, `specs/199-technical-analysis/phase-1-overview-screener/user-story.md`
- Code: `SymbolSnapshotUseCase`, `SymbolSnapshotFollowUpSuggestionService`, `FollowUpSuggestionPipeline`,
  `TechnicalOverviewQuery`, `GetSymbolAnswerScopeUseCase`, `IOptionUnderlyingFactsReader`,
  `TelegramAssistantResponseRenderer`; frontend `symbol-snapshot-card.tsx`, `technical-overview-card.tsx`,
  `lib/chat/symbol-prompts.ts`, `use-capability-availability.ts`.
- Open questions OQ-567, OQ-568, OQ-569 (answered at Gate A).

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a user who types only a symbol,
I want the summary card to show the technical gauges and to offer every question the symbol menu offers,
so that I can see the technical picture at a glance and go to any answer about the symbol in one tap.

## Scope

1. Technical section on the card: the three daily gauges (oscillators, summary, moving averages) of the newest
   stored snapshot, under «آخرین قیمت». The section is one button that sends «تحلیل تکنیکال {نماد}».
2. Suggestion chips under the card in the symbol menu's order, each shown under the same condition as its menu item,
   plus «تحلیل تکنیکال» and today's «ترکیب فروش محصولات»; up to 12.
3. «تحلیل تکنیکال {نماد}» in the desktop symbol menu and the phone symbol sheet, when the technical overview is on.
4. Telegram and Bale: one gauge line in the text answer and the same suggestion list.

## Out Of Scope

- Weekly gauges, pivots, crossings or indicators on the summary card (full technical card only).
- A «پرسش دیگری درباره X…» chip (it only fills the composer).
- Gauges on fund or index snapshot cards (the summary card serves companies only).
- Changing the 1-credit price of either card.

## Rules

- R1 The gauges equal the full technical card for the same day: same snapshot rows, same parser, same labels.
- R2 The technical read is an isolated section with the card's section timeout; a failure, a missing snapshot or the
  switch `TechnicalAnalysis:OverviewEnabled` off hides the section and the technical chip, and never fails the answer.
- R3 A gauge without a needle (coverage rule OQ-487) shows «پوشش ناکافی» as on the full card.
- R4 Chips: a chip appears only when (a) its capability is enabled and available, (b) its sentence routes to that
  capability with the symbol as its only entity (today's check), and (c) the symbol fact the menu uses holds:
  listed unexpired calls («اختیار خرید»), listed unexpired puts («اختیار فروش», «پوشش ریسک» with the hedge switch),
  industry comparable («مقایسه با صنعت»), technical section shown («تحلیل تکنیکال»). Monthly/quarterly chips keep
  today's data conditions.
- R5 Chip order and sentences equal the menu's (`symbolAnalysisPrompts`); the snapshot's chips have their own cap of
  12, every other answer keeps the cap of 5 (8 with IME prices).
- R6 No horizontal scroll at 320–1000 px, light and dark themes.
- R7 (owner 2026-12-16 13:47 UTC) The card has a share picture like other answer cards: web «کپی تصویر» / «اشتراک»
  draw the card at 560 px (no intro, no follow button); Telegram/Bale send the same picture with a short caption.
- R8 (owner 2026-12-16 13:49 UTC, OQ-570) A card with data costs 3 credits (technical, fundamental, monthly sales),
  held before the reads; a card with no data stays free. Pressing the gauges asks the full technical card (own price).
- R9 (owner 2026-12-16 13:55 UTC card «هر بار ۱ اعتبار», OQ-571) Every web picture costs 1 credit per tap: copy or
  share of any answer picture and every chart «دانلود تصویر», also a repeat of the same picture. A retry of one tap
  (network retry, the second tap a browser asks for after a refused share) is charged once (operation id from the
  tap key). Without enough credit no picture is made and «اعتبار کافی برای ساخت تصویر نیست» is shown. Telegram/Bale
  answer pictures stay free.

## Acceptance Criteria

- [x] AC-1 «بکهنوج» (snapshot present) shows the technical section with three gauges whose labels equal those of
  «تحلیل تکنیکال بکهنوج» on the same day; clicking the section sends «تحلیل تکنیکال بکهنوج».
- [x] AC-2 With the overview switch off, or no snapshot, or the technical read failing/timing out, the card shows
  the other three sections as today, no technical section and no technical chip.
- [x] AC-3 For a share with listed calls and puts, industry comparable, all switches on, the chips are, in order:
  روند فروش ماهانه، روند تولید و فروش، گزارش فصلی کامل، ترازنامه، مقایسه با صنعت، گیج‌های ارزش‌گذاری،
  تحلیل تکنیکال، اختیار خرید، اختیار فروش، پوشش ریسک، سهامداران عمده، ترکیب فروش محصولات.
- [x] AC-4 For a share without options and not industry comparable, the option, hedge and comparison chips are absent.
- [x] AC-5 Every chip's sentence routes to its capability (unit test over the full list).
- [x] AC-6 The desktop symbol menu and the phone sheet show «تحلیل تکنیکال X» after the valuation gauges when the
  API reports `technicalOverview: true`, and hide it otherwise.
- [x] AC-7 Telegram/Bale text has the line «تحلیل تکنیکال (روزانه): خلاصه … · اسیلاتورها … · میانگین‌ها …» and
  the same suggestions.
- [x] AC-8 Other answers still show at most 5 chips (8 with IME prices).
- [x] AC-9 360 px light/dark: no horizontal scroll; the three gauges stay in one row.
- [x] AC-10 ~~The answer still costs 1 credit.~~ Replaced by R8: a card with data costs 3 credits, an empty card 0.
- [x] AC-11 «کپی تصویر» on the card copies a 560 px picture of it; Telegram sends the same picture with caption «خلاصهٔ نماد X».
- [x] AC-12 Each copy/share/download tap charges 1 credit (two taps = 2 credits); with too little credit no picture is made and the notice is shown.

## Assumptions

- The summary card is only built for companies (`IEligibleSymbolResolver`), so fund menu items do not apply.
- The option facts reader lists all underlyings; one read per card is cheap enough (bounded list, our own tables).
