# User Story: Options Learning Guide and Help Link in Option Answers

## Feature Folder

`173-options-learning-guide`

## Layers / Area

Layers: frontend | backend (text composers and one setting) | telegram-gateway (text only)
Area: Conversations | FinancialData | Telegram

## Priority

P2

## Complexity

M

## Depends On

168-option-comparison-answers, 170-option-contract-analytics, 171-option-scenarios (all released). The screen card link
and sections 18–19 use Feature 172. Feature 172 is implemented but not released, so those parts ship with it or after
it.

## References

- `specs/173-options-learning-guide/design-proposal.md` (approved at Gate A on 2026-11-30, OQ-223–228)
- `specs/166-market-research-guide/` (public guide page precedent: route, `source` parameter, composer prefill)
- `docs/domain-glossary.md` terms used: Option Market (167), Market Prices and Option Analytics (169), Option Contract
  Analytics (170), Option Scenarios (171), Option Screening and IV History (172)
- `docs/option-contract-analytics.md`, `docs/option-comparison-answers.md`
- Recorded market facts the content may state: OQ-178 (risk-free rate, HV inputs), OQ-189 (European, physical
  settlement, adjusted terms), OQ-191 (time conventions), OQ-192 (price basis), OQ-217 (trading sessions)
- Code: `src/frontend/src/routes/market-guide.tsx`, `src/frontend/src/lib/market-guide/{catalog,navigation}.ts`,
  `src/frontend/src/lib/chat/{option-analytics,option-comparison,option-screen}.ts`, the option cards in
  `src/frontend/src/components/app/`, `OptionAnswersOptions`, `OptionComparisonTextComposer`,
  `OptionAnalyticsTextComposer`, `TelegramAssistantResponseRenderer`, `FinancialCopilotWorkflowDefinition`
- Data model: none (no database change)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user who reads option answers without knowing every term,
I want a plain Persian guide to options, from first principles to the Greeks and Black–Scholes, linked from every option
answer,
so that I can understand what each figure in the answer means before I act on it.

## Business Context

Option answers (Features 168, 170–172) show many technical figures: theoretical value, implied volatility, Greeks,
leverage, scenarios and screens. Most retail users in the Iranian market are new to options. A guide that every answer
links to makes those answers usable, keeps the answers short, and repeats in one place that the figures describe and do
not recommend.

## Scope

- Public page `/options-guide`, «راهنما و آموزش اختیار معامله». Guests and signed-in users can open it, like
  `/market-guide` (OQ-223).
- One page with three levels («مبتدی»، «متوسط»، «پیشرفته»), the 21 sections of the design outline, a searchable glossary,
  common questions and a closing note (OQ-226).
- A help link at the end of the footer of every option card. It opens the section that matches the card (OQ-224,
  OQ-227).
- A help line with a bare address on every option text answer on Telegram, including no-data and clarifying answers.
  The address comes from `OptionAnswers:GuideUrl` (OQ-224).
- An option group in `/market-guide` that points to the guide.
- The model name is spelled «بلک–شولز» everywhere; Feature 168's «بلک‌شولز» changes (wording only).

## Out Of Scope

- Gamification of any kind, quizzes, progress, per-user state (OQ-228; ideas in the design, section 11)
- Videos and an English version
- Strategies beyond long and short call and put and the covered call
- Margin beyond a one-paragraph warning; tax advice
- Any figure computed in the page
- Links inside tiles or term popovers of existing cards (→ `specs/backlog.md`)
- A Telegram inline button
- Changes to routing, payloads, credits or intent rules

## Functional Requirements

1. **Route.** `/options-guide` is a standalone top-level route outside the `_app` layout. It needs no sign-in and makes
   no API call. Search parameters are validated: `source` = `desktop` | `mobile` (default `desktop`). It follows the
   `/market-guide` pattern.
2. **Content module.** `src/frontend/src/lib/options-guide/content.ts` owns all the text as typed data: levels, sections
   (id, anchor, title, paragraphs, hypothetical example, optional diagram, «در ساپیو» note with sample questions),
   glossary entries (Persian, English, one-line definition, section anchor) and common questions. The route only lays it
   out.
3. **Sections and anchors.** The 21 sections of design section 4, in three levels. Anchors are stable English kebab
   ids:
   - Beginner: `what-is-an-option`, `call-and-put`, `contract-terms`, `exercise-and-settlement`, `moneyness`,
     `intrinsic-and-time-value`, `break-even-and-payoff`, `fees-and-open-interest`.
   - Intermediate: `order-book`, `buying-through-options`, `covered-call`, `leverage`, `historical-volatility`,
     `implied-volatility`, `black-scholes`.
   - Advanced: `greeks`, `scenarios`, `volatility-structure`, `screening`, `contract-adjustments`, `writer-risks`.
   - Then `glossary` and `faq`. A test fails if an id changes, because card links depend on them.
4. **Section body.**
   - Two or three short paragraphs.
   - One worked example with round, made-up numbers and no real symbol, labelled «مثال فرضی».
   - Where it helps, a static inline SVG diagram (payoff of the four basic positions, time decay, the delta curve) with a
     text alternative. No chart library and no new dependency.
   - A «در ساپیو» note: which answer shows this figure, plus a sample question. The user can copy the question, or open
     it as an editable draft in the composer through Feature 166's router-state prefill. It is never sent and never in
     the URL.
5. **Facts.** Statements about market rules come only from facts already recorded: OQ-178, OQ-189, OQ-191, OQ-192,
   OQ-217 and the docs listed in References. Fee rates are not repeated; the page says each answer shows the rates it
   used. Anything unconfirmed is left out. The owner reviews the market-rule parts before release (exercise, settlement,
   margin, fees, contract adjustments; OQ-225).
6. **Vocabulary has one owner.**
   - The guide imports the labels it explains from `option-analytics.ts`, `option-comparison.ts` and `option-screen.ts`
     where a constant exists.
   - A test lists every label in those modules that names a financial term, and fails when one has no glossary entry.
   - The banned words «بهترین»، «مناسب»، «پیشنهاد»، «فرصت» do not appear in the guide.
7. **Navigation on the page.**
   - Desktop: a sticky index of levels and sections.
   - Phones: a collapsible index.
   - The glossary search filters entries by Persian or English text. It ignores ZWNJ and Arabic/Persian letter variants
     (ی/ي، ک/ك), and each result links to its section.
   - Opening `/options-guide#<anchor>` scrolls to that section and moves focus to its heading.
8. **Return.** «بازگشت به ساپیو» goes back through history when the user came from the app. Otherwise it goes to `/m`
   for `source=mobile` and to `/chat` for `source=desktop`.
9. **Card link.**
   - One shared component, `OptionGuideLink`, is the last line of the footer of each card:
     - comparison card → `buying-through-options`;
     - contract analysis → `black-scholes`;
     - volatility → `implied-volatility`;
     - scenario → `scenarios`;
     - screen (Feature 172) → `screening`.
   - The link text is «راهنما و آموزش اختیار معامله», with an icon.
   - It navigates in the same tab with `source` taken from the answer density (compact → `mobile`).
   - It is at least 44 px high on phones.
   - It is left out of answer pictures (image share).
   - Payloads of every earlier version show the link too.
10. **Telegram figure answers.** With `OptionAnswers:GuideUrl` set, `TelegramAssistantResponseRenderer` adds the line
    «راهنما و آموزش اختیار معامله: ‹address›#‹anchor›» to the option comparison and option analytics branches. The line
    goes after the composed text and before usage and suggested actions. The anchor follows the same mapping as the
    cards. The address is bare, with no MarkdownV2 link syntax, and is escaped like the rest of the text.
11. **No-data and clarifying option answers.** With the setting present, `FinancialCopilotWorkflowDefinition` adds the
    same line (no anchor) to the texts of `OptionComparisonUnavailable`, `OptionAnalyticsUnavailable`,
    `OptionScenarioUnavailable` and `OptionScreenUnavailable`. These texts are the answer on both web and Telegram, so
    the web shows the line too.
12. **One owner of the line.** A single helper, `OptionGuideLine` in `Application/AI/Orchestration/`, builds the line
    and the anchor mapping on the backend. The frontend's mapping lives in `options-guide/navigation.ts`. A test on each
    side pins the same anchors.
13. **Setting.**
    - `OptionAnswers:GuideUrl`, environment variable `OPTION_GUIDE_URL`.
    - Empty by default; empty means no line, so local and test hosts are unchanged.
    - When set, it must be an absolute `https` address of at most 200 characters with no query or fragment.
      `OptionAnswersOptions.IsValid` rejects anything else at startup.
    - Added to `appsettings.json`, `docker-compose.yml` and `.env.example` (`https://sapioai.ir/options-guide` as the
      example value).
14. **Cross-link.** `/market-guide` gets an option group with one entry that opens `/options-guide`, keeping its
    `source`.
15. **Spelling.** `OPTION_THEORETICAL_NOTE` (frontend) and `OptionComparisonTextComposer.TheoreticalNote` (backend)
    change «بلک‌شولز» to «بلک–شولز». Tests that pin the old text are updated.

## Data / Schema

None. No migration, no payload change.

## API (if any)

None. The page is static and makes no API call.

## AI Query Path (if any)

No change to capabilities, routes, intent rules or credits. Only the text of option answers gains the last line
(requirements 10–11).

## UI (if any)

- **Page `/options-guide`:**
  - Persian, RTL, light and dark themes.
  - Header with «بازگشت به ساپیو», then the title «راهنما و آموزش اختیار معامله» and a one-line introduction.
  - Level tabs or index, sections, glossary with search, common questions, and the closing note «این صفحه آموزشی است و
    توصیهٔ سرمایه‌گذاری نیست».
  - Latin terms are isolated in RTL text. Numbers use Persian digits.
- **Cards:** footer last line «راهنما و آموزش اختیار معامله» with a book icon, using muted link style and existing
  tokens.
- **Telegram:** last line «راهنما و آموزش اختیار معامله: https://…/options-guide#greeks».

## Non-Functional Requirements

- No sideways scroll from 320 to 1920 px in either theme.
- Text contrast at least 4.5:1.
- Keyboard and touch work for the index, anchors and search; focus is visible.
- Diagrams have text alternatives; headings form a correct outline.
- No API call from the page; content ships in the bundle. The route is lazy-loaded so the chat bundle does not grow.
- Telegram text stays valid MarkdownV2 and within the existing split rules.
- No live provider or model call in any test.

## Acceptance Criteria

- [x] AC-01: `/options-guide` opens for guests and for signed-in users, makes no API call, and shows the three levels,
  21 sections, the glossary, the common questions and the closing note.
- [x] AC-02: Every label of the option wording modules that names a financial term has a glossary entry (test). The
  banned words do not appear in the guide's text (test).
- [x] AC-03: Each option card shows the link as the last footer line and it opens the mapped section. This covers
  comparison, contract analysis, volatility, scenario and screen, and payloads of every earlier version. Answer pictures
  leave the link out.
- [~] AC-04 (Telegram renderer and the guide line verified by unit tests; the no-data wiring in the workflow by review only): With `OptionAnswers:GuideUrl` set:
  - every option text answer on Telegram ends its composed text with the guide line, including no-data and clarifying
    answers;
  - figure answers carry their section anchor;
  - the result is valid MarkdownV2.

  With the setting empty, the texts are byte-for-byte unchanged. An invalid value stops startup with a clear error.
- [x] AC-05: From `/m` and from the desktop chat, «بازگشت به ساپیو» returns to the conversation the user left. Opened
  directly, it goes to `/m` or `/chat` according to `source`.
- [x] AC-06: A sample question can be copied or opened as an editable draft. Nothing is sent, and no question text
  appears in the URL.
- [x] AC-07: From 320 to 1920 px, in both themes:
  - there is no sideways scroll and contrast is at least 4.5:1;
  - the index, anchors and glossary search work by keyboard and touch;
  - diagrams have text alternatives;
  - there is no serious or critical axe-core finding.
- [x] AC-08: Apart from the link line and the «بلک–شولز» spelling, the routing, payloads, credits and card contents of
  Features 168–172 are unchanged (existing tests pass). Later exception, 2026-11-30: the exercise and settlement wording
  of the cards and text answers follows the owner's rules (OQ-237).
- [x] AC-09 (owner): the content, and especially its market-rule parts, is read and accepted before release. Accepted on
  2026-11-30.

## Assumptions

- The production public address is `https://sapioai.ir` (from `AUTH_EMAIL_FRONTEND_BASE_URL` in `.env.example`). The
  guide address is set separately in `OPTION_GUIDE_URL` and does not reuse the e-mail setting.
- On the web, no-data option answers are plain text. Showing the same bare-address line there is accepted under OQ-224
  ("every option text"). Whether the text renderer links it is the existing behaviour of the markdown view.
- Diagrams are hand-written SVG with no live data. They illustrate shapes, not real contracts.
