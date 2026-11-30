# Design Proposal: Options Learning Guide and Help Link in Option Answers (Feature 173)

Status: Gate A: Approved by the owner on 2026-11-30 («Gate A فیچر ۱۷۳ تأیید، با پیشنهادهای OQها موافقم»; OQ-223–228 = agent's proposals)

## Feature Folder   `173-options-learning-guide`
## Layers / Area    frontend, backend (text composers and one setting), telegram-gateway (text only) · Conversations, FinancialData, Telegram
## Priority         P2
## Complexity       M
## Depends On       168-option-comparison-answers, 170-option-contract-analytics, 171-option-scenarios (released); 172-option-screening-and-iv-history (in implementation; its card and text get the link when they exist)
## References       `specs/166-market-research-guide/` (public guide page precedent), `docs/domain-glossary.md` (Option Market, Features 167–171), `docs/option-contract-analytics.md`, `docs/option-comparison-answers.md`, `src/frontend/src/lib/chat/option-analytics.ts`, `src/frontend/src/lib/chat/option-comparison.ts`

## Request

Owner, 2026-11-29: «یک صفحه آموزشی کامل هم برای اختیارها و معرفی اصطلاحات مثل یونانی، شولز و همه اصطلاحات مربوط به
اختیارها درست کن و در همه پاسخ‌های مربوط به این فیچر لینک راهنما و آموزش اختیار را نمایش بده. مطالب آموزشی ساده و
روان از مبتدی تا پیشرفته باشد.» He also asked for gamification ideas for teaching options; they are listed in
section 11 and are not part of this scope.

## 1. Findings (read-only discovery)

- **Guide page precedent.** `/market-guide` (Feature 166, `src/frontend/src/routes/market-guide.tsx`) is a standalone
  top-level route outside the `_app` layout, so it is public: guests and signed-in users open it, like `/releases`.
  Content is a typed module (`src/frontend/src/lib/market-guide/catalog.ts`), search parameters are validated
  (`navigation.ts`), a `source=desktop|mobile` parameter decides where «بازگشت به ساپیو» goes, and a sample question
  opens the chat composer prefilled through router state (never sent, never in the URL). It is linked from the
  desktop header (`chat-header.tsx`), the phone account menu (`m.account.index.tsx`) and the public home page
  (`auth.tsx`). Tests: `navigation.test.ts`, `auth-closed-registration.test.tsx`, `scripts/market-guide.browser.mjs`.
  It has no option example today.
- **Card footers.** Every option card ends with the same footer element
  (`<footer className="mt-4 space-y-1.5 border-t …">`) whose last line is the no-advice note:
  `option-comparison-card.tsx` (`OPTION_ADVICE_NOTE`), `OptionContractAnalysisCard` and `OptionVolatilityCard` in
  `option-analytics-card.tsx` (`OPTION_ANALYTICS_DISCLAIMER`), `option-scenario-card.tsx` (same disclaimer). No option
  card contains a link today. The cards know the phone layout through `useAnswerDensity()`.
- **Text answers.** `OptionComparisonTextComposer` and `OptionAnalyticsTextComposer` end with their disclaimer
  (`AdviceNote`, `OptionAnalyticsWording.Disclaimer`). `TelegramAssistantResponseRenderer` appends usage and suggested
  actions to the composed text and escapes the whole text with `EscapeMarkdownV2`; there is no inline-link or button
  support on this path. A bare URL survives escaping and Telegram links it by itself. No-data and clarifying option
  answers are plain text from the composers' `Unavailable(...)` methods (`FinancialCopilotWorkflowDefinition`).
- **Public address.** The backend has no general public site setting. The only one is
  `Authentication:Email:FrontendBaseUrl` (`AUTH_EMAIL_FRONTEND_BASE_URL`, `https://sapioai.ir` in `.env.example`),
  owned by the e-mail feature.
- **Vocabulary.** The Persian terms users already see are owned by the wording modules: «قیمت اعمال»، «سررسید»،
  «ارزش نظری»، «اختلاف با بازار»، «نوسان ضمنی»، «نوسان تاریخی»، «ارزش ذاتی»، «ارزش زمانی»، «سربه‌سر در سررسید»،
  «اهرم ساده»، «اهرم مؤثر»، «دلتا»، «گاما»، «تتا»، «وگا»، «رو»، «مبنا»، «نرخ بدون ریسک»، «سناریوی سود و زیان»،
  «کاورد کال». The model is written «بلک–شولز» in Feature 170 and «بلک‌شولز» in Feature 168.
- **Wording rule.** Option answers never recommend; tests ban «بهترین»، «مناسب»، «پیشنهاد»، «فرصت» in the wording
  modules and cards.

## 2. Scope

1. **Public page** `/options-guide`, title «راهنما و آموزش اختیار معامله» (OQ-223): Persian, RTL, both themes, phone
   and desktop, no sign-in, static content, no API call. Same standalone pattern as `/market-guide`.
2. **Three levels on one page** (OQ-226), each a group of short sections with stable anchors: «مبتدی»، «متوسط»،
   «پیشرفته», then a searchable glossary («واژه‌نامه») and common questions. A sticky level and section index on
   desktop, a collapsible index on phones.
3. **Each section** has: a plain explanation in two or three short paragraphs, one worked example with made-up round
   numbers (no real symbol, labelled «مثال فرضی»), a small static diagram where it helps (payoff lines, time decay;
   inline SVG, no new dependency, with a text alternative), «در ساپیو» — which Sapio answer shows this figure and a
   sample question that can be copied or opened in the composer (Feature 166's prefill, never sent automatically).
4. **Help link in every option answer** (OQ-224, OQ-227):
   - Web and phone cards: one link line at the end of each card footer, «راهنما و آموزش اختیار معامله», opening the
     section that matches the card (comparison → comparison section; contract analysis → value and Greeks; volatility →
     volatility; scenario → scenarios; Feature 172 screen → screening). One shared component.
   - Telegram and text: one last line «راهنما و آموزش اختیار معامله: ‹address›» on every option text, including
     no-data and clarifying option answers.
5. **Cross-links:** an option group in `/market-guide` pointing to the guide, and the guide's «بازگشت به ساپیو».

## 3. Out of scope

Gamification of any kind (section 11), quizzes, progress tracking, videos, per-user state, an English version, strategy
tutorials beyond the positions Sapio answers (long and short call and put, covered call), writer margin («وجه تضمین»)
beyond a one-paragraph warning, tax advice, any figure computed in the page, links inside individual tiles or term
popovers of existing cards, changes to routing, payloads, credits or intent rules.

## 4. Content outline

Terms use the product's own Persian words; the English name follows once in parentheses.

**مبتدی**

1. «اختیار معامله چیست؟» — حق، نه تعهد؛ خریدار (دارنده) و فروشنده (صادرکننده)؛ «دارایی پایه».
2. «اختیار خرید» و «اختیار فروش» (Call, Put) — نمادها با «ض» و «ط».
3. اجزای قرارداد — «قیمت اعمال» (Strike)، «سررسید» (Expiry)، «اندازهٔ قرارداد»، قیمت اختیار (Premium).
4. «اعمال» و تسویه — اروپایی، تحویل فیزیکی (OQ-189); what happens at expiry.
5. «در سود»، «در حوالی قیمت اعمال»، «در زیان» (Moneyness) — the product's three labels.
6. «ارزش ذاتی» و «ارزش زمانی».
7. «سربه‌سر در سررسید» و نمودار سود و زیان چهار موقعیت پایه؛ حداکثر زیان خریدار.
8. کارمزدها و «موقعیت‌های باز» (Open Interest) — what they are; rates are the ones each answer shows.

**متوسط**

9. خواندن دفتر سفارش — بهترین خرید و فروش، «اسپرد»، عمق، نقدشوندگی؛ «مبنای قیمت بازار».
10. خرید سهم از مسیر اختیار — «هزینهٔ مؤثر خرید»، «نرخ ضمنی سالانه»؛ فروش از مسیر اختیار فروش.
11. «کاورد کال» — درآمد، سقف سود، حاشیهٔ افت.
12. «اهرم ساده» و «اهرم مؤثر».
13. «نوسان تاریخی» ۳۰، ۶۰ و ۹۰ روزه (HV) — what it measures; the effect of «دامنهٔ نوسان» and adjusted prices.
14. «نوسان ضمنی» (IV) — the volatility the market price implies; why calls and puts can differ.
15. «مدل بلک–شولز» — the five inputs in plain words, «ارزش نظری»، «اختلاف با بازار»، «نرخ بدون ریسک»; what the model
    assumes and why the Iranian market strains it (price band, queues, no short selling, thin books). Theoretical value
    is not a target price.

**پیشرفته**

16. «یونانی‌ها» (Greeks) — «دلتا»، «گاما»، «تتا (هر روز)»، «وگا (هر ۱ واحد نوسان)»، «رو (هر ۱ واحد نرخ)», each with its
    unit as shown in the card, one sentence of intuition and one hypothetical number.
17. «سناریوی سود و زیان» — price, time and volatility together; «تغییر نوسان»، «تاریخ ارزش‌گذاری»، «آستانهٔ زیان کامل»،
    reaching a price under the daily band.
18. ساختار نوسان — IV at the bid and ask, IV per expiry near the price; with Feature 172: IV rank and IV percentile
    and the difference between them (terms from 172's wording module).
19. غربالگری قراردادها (Feature 172) — what each filter means; a filter is not a signal.
20. تعدیل قرارداد پس از افزایش سرمایه و سود نقدی — strike and size change; why earlier figures differ.
21. ریسک‌های فروشنده و محدودیت‌های مدل — unlimited loss of an uncovered writer, margin in one paragraph, liquidity.

**واژه‌نامه** — every term above and every label of the wording modules: Persian, English, one-line definition, link
to its section. **پرسش‌های رایج** — five to eight short answers. **یادداشت پایانی** — educational content, not
investment advice.

## 5. Design decisions

- **One owner for vocabulary.** The guide's content module imports the labels it explains from
  `option-analytics.ts` and `option-comparison.ts` where a constant exists; a test fails when a card label has no
  glossary entry. The two spellings of the model name are unified to «بلک–شولز» (a wording-only fix in Feature 168's
  module and composer).
- **Content as typed data** (`src/frontend/src/lib/options-guide/content.ts`): levels, sections, anchors, glossary.
  The route only lays it out. Text is reviewed by the owner before release (OQ-225); statements about market rules
  come only from what `docs/` and answered questions already record (OQ-189, OQ-191, OQ-192, OQ-178), and anything
  unconfirmed is left out, not guessed.
- **Neutral wording.** The four banned words stay banned in the guide; examples are hypothetical and say so.
- **Link behaviour.** In-app navigation in the same tab (the PWA has no tabs), with `source` set from the answer
  density so «بازگشت» returns to the conversation through history, and to `/chat` or `/m` when there is none.
  The link is text with an icon, at least 44px high on phones, and is left out of answer pictures.
- **Telegram address.** A new validated setting `OptionAnswers:GuideUrl` (environment `OPTION_GUIDE_URL`, absolute
  https address, empty by default). Empty → no link line, so local and test hosts are unchanged. The line is a bare
  address (no MarkdownV2 link syntax), added in one place: by the Telegram renderer for figure answers and by the
  `Unavailable(...)` composers for text-only answers. Alternative in OQ-224.
- **No switch.** The page is static and public; the link appears wherever an option answer appears.

## 6. Expected files

- Frontend: `routes/options-guide.tsx`; `lib/options-guide/content.ts`, `navigation.ts` and tests;
  `components/app/option-guide-link.tsx`; footers of `option-comparison-card.tsx`, `option-analytics-card.tsx`,
  `option-scenario-card.tsx` and Feature 172's screen card; `lib/market-guide/catalog.ts` (cross-link);
  `scripts/options-guide.browser.mjs`.
- Backend: `OptionAnswersOptions.GuideUrl` with validation, `appsettings.json`, `docker-compose.yml`, `.env.example`;
  one `OptionGuideLine` helper in `Application/AI/Orchestration/`; `TelegramAssistantResponseRenderer` (two option
  branches); `Unavailable(...)` of both composers.
- Docs: `docs/option-contract-analytics.md`, `docs/option-comparison-answers.md`, `specs/README.md`, `CHANGELOG.md`.
- No database change, no migration, no payload change, no new dependency.

## 7. Acceptance criteria (draft; finalised after Gate A)

- AC-01: `/options-guide` opens for guests and signed-in users, makes no API call, and has the three levels, the
  glossary and the closing note.
- AC-02: Every label of the option wording modules that names a financial term has a glossary entry (test); the
  banned words are absent from the guide.
- AC-03: Every option card (comparison, contract analysis, volatility, scenario, screen) shows the link, and it opens
  the matching section; payloads of older versions render with the link too.
- AC-04: With `OptionAnswers:GuideUrl` set, every option text answer on Telegram, including no-data and clarifying
  ones, ends with the link line and is valid MarkdownV2; with it empty, texts are unchanged.
- AC-05: From `/m` and from the desktop chat, «بازگشت» returns to the conversation the user left.
- AC-06: A sample question can be copied or opened as an editable draft; nothing is sent and no question text is in
  the URL.
- AC-07: No sideways scroll from 320px to 1920px, both themes; contrast ≥ 4.5:1; anchors, index and glossary search
  work with keyboard and touch; diagrams have text alternatives.
- AC-08: Routing, payloads, credits and existing card content of Features 168–172 are unchanged apart from the link.
- AC-09 (owner): the content is read and accepted before release.

## 8. Risks

- **Wrong market facts.** Settlement, margin, fees and adjustment rules are regulation; a wrong sentence misleads
  users. Mitigation: only recorded facts, owner review (OQ-225), fee rates not repeated in the page.
- **Read as advice.** Examples of profit can read as encouragement. Mitigation: hypothetical labels, risks beside
  every payoff, banned words, the closing note.
- **Content drift.** New terms in later option features without a glossary entry; the label test catches it.
- **Length on phones.** A full course on one page is long; level groups, a collapsible index and anchors keep it
  usable (OQ-226).
- **Feature 172 timing.** Its card and terms are still being built; sections 18 and 19 and its link follow its release.

## 9. Questions for the owner

| ID | Question | Agent's proposal |
|---|---|---|
| OQ-223 | Address, title and access of the guide | `/options-guide`, «راهنما و آموزش اختیار معامله», public without sign-in like `/market-guide` |
| OQ-224 | Where the link appears and its form on Telegram | Last footer line of every option card; last text line with a bare address on every option text (also no-data answers), address from the new `OptionAnswers:GuideUrl`; plus an option group in `/market-guide`. Alternative: a Telegram inline button, which needs renderer and gateway work |
| OQ-225 | Who confirms the educational content | The agent drafts from recorded facts; the owner reviews the market-rule parts (exercise, settlement, margin, fees, adjustments) before release; unconfirmed points are left out |
| OQ-226 | One page or several | One page with three level groups, anchors, a glossary and search; separate pages later if it grows |
| OQ-227 | One general link per card or a link to the matching section | The matching section per card; links inside tiles and term popovers later |
| OQ-228 | Gamification (section 11): pursue any of it, and which first | Not in this feature; if wanted, start with the learning path with checkpoints (idea 1) as its own feature |

## 10. Delivery (after Gate A, detailed in `tasks.md` for Gate B)

1. Content module and glossary with the label test; owner review of the text.
2. Page, index, glossary search, diagrams; Vitest and browser check (ten widths, both themes).
3. Link component in the cards; return navigation from `/m` and the desktop chat.
4. Setting, text line, MarkdownV2 test; cross-link in `/market-guide`.
5. Docs, README index, CHANGELOG line.

## 11. Gamification ideas (not in scope; for the owner's decision)

Principles for all of them: reward learning, never trading or returns; hypothetical or past data only; no real money,
no public ranking by profit, no wording that recommends a contract.

1. **Learning path with checkpoints.** The three levels become a path; each section ends with two or three questions,
   and finished sections show as progress on the page and the profile.
2. **Predict, then reveal.** Before a payoff diagram is shown, the learner picks the profit or loss at a given price;
   the diagram then shows the answer and why.
3. **Greeks sandbox missions.** Sliders for price, days and volatility on a made-up contract, with small tasks
   («ده روز جلو برو و اثر تتا را ببین»).
4. **Term of the day and streak.** One glossary term a day with a one-question check and a streak counter.
5. **Term matching and review.** A short matching game of terms and definitions; missed terms return later (spaced
   repetition).
6. **Guided missions in Sapio.** Tasks done with real answers («سربه‌سر یک قرارداد را در پاسخ سناریو پیدا کن»); a
   badge on completion. Rewarding with credits is the owner's decision (credits have money value).
7. **Paper portfolio.** A virtual balance on end-of-day data to practise positions; the largest idea and the one most
   easily read as encouragement to trade, so without a profit leaderboard.
8. **Level badge.** A profile badge («مبتدی»، «متوسط»، «پیشرفته») after each level's checkpoints.
