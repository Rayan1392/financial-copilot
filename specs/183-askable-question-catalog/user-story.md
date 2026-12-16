# User Story: Askable Question Catalog and New-Chat Redesign

## Feature Folder

`183-askable-question-catalog`

## Layers / Area

Layers: backend | frontend | telegram-gateway
Area: AI | Conversations | Telegram

## Priority

P1

## Complexity

L

## Depends On

None. The catalog lists answers of Features 077 (change `production-sales-quantity-chart`), 159, 161, 168, 170, 171,
179 and 180; each entry appears only while its capability is available, so none of them blocks this feature.

## References

- `specs/183-askable-question-catalog/design-proposal.md` (approved at Gate A on 2026-12-03)
- Visual reference: https://claude.ai/artifact/H4LVQYxUcN4MyCQcKmwdPG
- `docs/domain-glossary.md`, `docs/ui-copy-glossary-fa.md`
- `docs/architecture.md`
- Related specs: `specs/153-mobile-pwa-workspace/changes/starter-cards-symbol-picker`,
  `specs/159-capability-source-map-comprehensive-analysis/changes/new-chat-introduction`,
  `specs/159-capability-source-map-comprehensive-analysis/changes/valuation-gauge-starter-card`,
  `specs/168-option-comparison-answers/changes/option-starter-card-switch`,
  `specs/121-capability-guidance-and-suggested-actions/changes/assistant-greeting-and-help-reply`,
  `specs/089-telegram-ai-assistant-adapter`, `specs/124-telegram-gateway-vps-isolation`,
  `specs/130-telegram-gateway-interactive-channel`
- Code this spec replaces or changes:
  - `src/frontend/src/lib/chat/starter-prompts.ts`, `src/frontend/src/routes/_app.chat.tsx`,
    `src/frontend/src/routes/m.index.tsx`, `src/frontend/src/routes/m.c.$threadId.tsx`
  - `src/backend/FinancialCopilot.Application/AI/Orchestration/AssistantHelp/AssistantHelpReplyComposer.cs`
  - `src/backend/FinancialCopilot.Application/AI/Orchestration/ChatCapabilityAvailability.cs`
  - `src/backend/FinancialCopilot.API/Controllers/AiFacadeController.cs`
  - `src/backend/FinancialCopilot.Infrastructure/Authentication/TelegramAiAssistantAdapter.cs`
  - `src/backend/FinancialCopilot.TelegramGateway/TelegramApiClient.cs`,
    `src/backend/FinancialCopilot.TelegramGateway/TelegramGatewayPollingWorker.cs`
- Data model: none. No table, column or migration.

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user on the web, on the phone or in Telegram,
I want one clear entry «الان به چه پرسش‌هایی پاسخ می‌دهم؟» that shows every question Sapio answers today,
so that I find what I can ask without menus, and I see that Sapio keeps gaining new answers.

## Business Context

The starter cards were the only way to discover answers, and they stopped scaling at ten. Newer answers (funds,
option analytics, production and sales quantity) are invisible unless the user already knows the wording. The
catalog makes every answer discoverable in three channels from one list, and its counter and «تازه» marks show the
product growing.

## Scope

- One askable question catalog in the backend, filtered by capability availability.
- An authenticated API endpoint that returns the catalog.
- The assistant help reply (Feature 121) reads its samples from the catalog.
- Web `/chat` empty state: headline, summary line, centred composer, topic chips, in-place catalog.
- Phone `/m` home: headline block, catalog bottom sheet, «چه بپرسم؟» button in the composer (also on
  `/m/c/$threadId`).
- Telegram: command menu with `/ask` and `/credits`; `/ask`, `/start` and `/help` send the catalog; topic and question
  buttons.
- Removal of the starter card grid, the phone starter list, the new-chat introduction block and the frontend prompt
  list.

## Out Of Scope

- A «چه بپرسم؟» entry on the desktop thread page `/c/$threadId` (→ `specs/backlog.md`).
- Suggested questions built from the user's watchlist on the home pages (→ `specs/backlog.md`).
- A Bale bot (→ `specs/backlog.md`). Identifiers are kept messenger-neutral for it.
- A fund picker and an option contract picker (→ `specs/backlog.md`).
- A «به‌زودی» row; an admin page to edit the catalog; usage analytics of catalog taps.
- Editing a Telegram message in place when a topic is chosen (a new message is sent instead).
- The symbol menu of the market column and its items. It keeps using `capabilities/availability`.
- New answer types. The catalog lists existing answers only.

## Functional Requirements

### Catalog (backend)

1. The catalog is one definition in the Application layer: an ordered list of topics, each with ordered questions.
2. A topic has: a stable id, a Persian title, an order.
3. A question has:
   - a stable id: lower-case ASCII letters, digits and `-`, at most 40 characters, never reused;
   - its topic;
   - the capability that answers it (its registry code), or none for an entry that is always listed;
   - a display text and the question that is sent; each holds at most one slot;
   - a slot kind: none, symbol, fund or contract;
   - an example value for the slot (for example «فولاد»);
   - an optional detail line (for example «P/E · P/S · قیمت تعادلی»);
   - a fixed-example mark for a question that works for one named symbol only (shown as «نمونه»);
   - the date it was added (release date), or none for entries older than this feature.
4. A question is listed only when its capability is enabled in the capability registry and
   `IChatCapabilityAvailability` reports it available, with the same rule the `capabilities/availability` endpoint
   uses today. The option questions also follow `OptionAnswers:StarterCardEnabled` (see Assumption A3). The cash flow
   question also follows the Feature 161 routing scope, as the help reply does today.
5. A topic with no listed question is not listed.
6. (Revised by Feature 213, OQ-577: 14 days, at most 2 topics marked by their newest question.) A question is «تازه» for 30 days from the date it was added (Tehran date). A topic is «تازه» when one of its
   questions is.
7. Topics that are «تازه» come first; otherwise topics keep their defined order. Questions keep their defined order.
8. The catalog view reports the number of listed questions, listed topics and «تازه» questions. No number is written
   by hand anywhere.
9. First content of the catalog (Assumption A1):

   | Topic | Display text | Sent question | Example | Notes |
   |---|---|---|---|---|
   | صندوق‌ها | کدام صندوق‌ها ‹نماد› دارند؟ | same | فولاد | added 2026-12-03 |
   | صندوق‌ها | کدام صندوق‌ها وارد ‹نماد› شدند؟ | same | فملی | added 2026-12-03 |
   | صندوق‌ها | کدام صندوق‌ها از ‹نماد› خارج شدند؟ | same | فملی | added 2026-12-03 |
   | صندوق‌ها | پرتفوی ‹صندوق› | same | اهرم | added 2026-12-02 |
   | سهامداران | سهامداران عمده ‹نماد› | same | فولاد | added 2026-12-04; owner addition after Gate B (Feature 182) |
   | ارزش‌گذاری | گیج‌های ارزش‌گذاری ‹نماد› | same | گدنا | detail «P/E · P/S · قیمت تعادلی» |
   | ارزش‌گذاری | ‹نماد› را با صنعت خودش مقایسه کن | same | شاراک | |
   | صورت‌های مالی | عملکرد مالی فصلی ‹نماد› | عملکرد مالی فصلی ‹نماد› را بررسی کن | فولاد | |
   | صورت‌های مالی | صورت وضعیت مالی ‹نماد› | صورت وضعیت مالی ‹نماد› را بررسی کن | فاذر | |
   | صورت‌های مالی | جریان وجه نقد ‹نماد› | same | اخابر | |
   | تولید و فروش | روند فروش ماهانه ‹نماد› | روند فروش ماهانه ‹نماد› را نشان بده | کگهر | |
   | تولید و فروش | روند تولید و فروش ‹نماد› | wording of change 077, checked in task 1.3 | شگویا | |
   | تولید و فروش | ترکیب فروش محصولات کگهر | ترکیب فروش محصولات کگهر را بررسی کن | — | «نمونه» |
   | تولید و فروش | روند فروش گندله کگهر در ۱۲ ماههٔ اخیر | روند فروش گندله کگهر در ۱۲ ماهه اخیر چطور بوده؟ | — | «نمونه» |
   | تولید و فروش | رتبه‌بندی گزارش‌های ماهانه | رتبه‌بندی گزارش‌های ماهانه را نشان بده | — | |
   | اختیار معامله | اختیار خرید ‹نماد› | same | اخابر | detail «هزینهٔ مؤثر · سربه‌سر · نرخ ضمنی» |
   | اختیار معامله | تحلیل ‹قرارداد› | same | ضمخا۹۰۲۱ | |
   | اختیار معامله | نوسان ضمنی و تاریخی ‹نماد› | same | اخابر | |
   | اختیار معامله | سود و زیان ‹قرارداد› در سررسید | same | ضمخا۹۰۲۱ | |

   The questions already on a starter card keep the exact sent wording of `starter-prompts.ts`.

### Help reply

10. The answer to «چه کارهایی بلدی؟», «راهنما» and the other help phrases lists one sample per listed topic: the
    topic's first question with its example. Its first sentence names no capability by hand (Assumption A4). Its
    suggested actions are the same samples.

### Web `/chat`

11. While the chat is empty and nothing is pending, the centre column shows, in this order: a small line
    «ساپیو · دستیار هوشمند بازار سرمایه», the headline button «الان به چه پرسش‌هایی پاسخ می‌دهم؟», the summary line,
    the composer, and one row of topic chips.
12. The summary line reads «N پرسش در M موضوع», and «K پرسش تازه در ۳۰ روز اخیر» when K is above zero
    (Assumption A2).
13. The headline button and every topic chip open the catalog in place. A chip also scrolls to its topic.
14. The open catalog shows a row of anchor chips and every listed topic as a section of rows, in two columns on a
    wide column and one column on a narrow one. A «بستن» button and the Escape key close it.
15. Selecting a row:
    - no slot: the question is sent;
    - symbol slot: the existing symbol picker opens (watchlist symbols first, then the example, then search); the
      picked symbol sends the question;
    - fund or contract slot: the composer is filled with the question and its example, the example is selected, and
      the composer gets focus, so typing replaces the example. Nothing is sent.
16. With the first question the page shows the pending exchange and the composer at the bottom, as today.
17. While the catalog is loading the page shows the headline and the composer; chips and the summary line appear when
    the catalog arrives. When the request fails, the headline and the composer stay usable and opening the headline
    shows one sentence with a retry button.
18. The questions sent through the market column (`useNewChatIntent`) keep working: submit and prefill.
19. The disclaimer, the release version and the release history link stay on the page.

### Phone `/m`

20. The home page shows, anchored to the bottom above the composer: the headline block (small line, headline, summary
    line, a «دیدن پرسش‌ها» button), then «دیده‌بان من», then the install card and the version link as today.
21. The headline block and a «چه بپرسم؟» button at the start of the composer open the catalog bottom sheet.
22. The sheet shows a title, the summary line, a row of anchor chips that scrolls sideways, and every listed topic as
    a section of rows at least 56 px high. It closes by its close button, by a downward swipe and by the back gesture.
23. Selecting a row behaves as in requirement 15. The symbol picker opens inside the same sheet, with a way back to
    the list.
24. `/m/c/$threadId` shows the same «چه بپرسم؟» button. A chosen question is sent in that conversation.
25. Offline, the rows are disabled, as the starter cards are today.

### Telegram

26. On start, the gateway registers the bot's command menu for private chats: `/ask` «از ساپیو چه می‌توانم بپرسم؟» and
    `/credits` «اعتبار من». A failed registration is logged and does not stop polling.
27. `/ask`, `/start` and `/help` answer with: «الان به N پرسش در M موضوع پاسخ می‌دهم. یک موضوع را انتخاب کنید، یا
    پرسش‌تان را همین‌جا بنویسید.» and one button per listed topic. A «تازه» topic's button reads «{topic} · تازه».
28. A topic button answers with the topic title, the line «روی یک نمونه بزنید، یا همین پرسش را با نماد خودتان
    بنویسید.» and one button per listed question, showing the question with its example.
29. A question button runs that question with its example, exactly as if the user had typed it (same conversation
    binding, same billing, same rendering).
30. A button whose topic or question is no longer listed answers «این پرسش دیگر در فهرست نیست. برای فهرست تازه /ask
    را بفرستید.».
31. A user without a linked account gets the catalog and the topic lists with one more line «برای گرفتن پاسخ، حساب
    تلگرام خود را از داخل ساپیو وصل کنید.». A question button gives the existing link prompt.
32. `/start link_…` and `/unlink` keep their present handling in the gateway.

## Data / Schema

None.

## API (if any)

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| GET | `/api/ai/v1/questions/catalog` | — | `questionCount`, `topicCount`, `newQuestionCount`, `topics[]` (`id`, `title`, `isNew`, `questions[]`: `id`, `display`, `question`, `slot` (`none`, `symbol`, `fund`, `contract`), `example`, `detail`, `isFixedExample`, `isNew`) | `AiFacade` policy and the `AuthenticatedActor` rate limit, like `capabilities/availability`. `display` and `question` mark the slot with one placeholder token. Persian only. |

Telegram callback data: `ask.t.v1:{topicId}` and `ask.q.v1:{questionId}`; at most 64 bytes.

## AI Query Path (if any)

No new capability and no routing change. The catalog only lists questions; each is answered by its existing V2
capability. The help reply (`assistant_help`) changes its text and samples only.

## UI (if any)

As drawn in the visual reference. Persian labels:

- Headline: «الان به چه پرسش‌هایی پاسخ می‌دهم؟»; open title: «پرسش‌هایی که الان پاسخ می‌دهم»
- Small line: «ساپیو · دستیار هوشمند بازار سرمایه» (phone: «دستیار هوشمند بازار سرمایه»)
- Topics: «صندوق‌ها», «سهامداران», «ارزش‌گذاری», «صورت‌های مالی», «تولید و فروش», «اختیار معامله»
- Marks: «تازه», «نمونه»; slots: «نماد», «صندوق», «قرارداد»
- Buttons: «دیدن پرسش‌ها», «چه بپرسم؟», «بستن»
- Hint under the open web catalog: «روی هر پرسش بزنید تا فرستاده شود؛ اگر نماد بخواهد، همان‌جا انتخابش می‌کنید.»
- Failure: «فهرست پرسش‌ها بارگذاری نشد.» with «تلاش دوباره»

RTL throughout; Latin terms (`P/E`, `P/S`, `/ask`) are isolated with `bdi`. Theme tokens only, light and dark.

## Non-Functional Requirements

- The catalog is built in memory from static definitions and switches; the endpoint makes no database or network
  call.
- Web and phone read the catalog with one cached query (5 minutes, no automatic retry, no refetch on focus); a
  failure never blocks the composer.
- The bot command registration uses the gateway's request timeout, runs once per start, is idempotent, and is
  controlled by `TelegramGateway:RegisterCommandsOnStart` (default on).
- A question button in Telegram is acknowledged before the answer is computed, so the button does not keep spinning.
- Callback ids from Telegram are validated against the catalog before use; nothing from the callback is echoed into a
  question except through the catalog.
- Accessibility: the headline is a button with `aria-expanded`; rows are buttons with at least 44 px (web) and 56 px
  (phone) height; focus moves into the opened catalog and returns to the headline on close; visible focus rings;
  reduced motion is respected; text contrast at least 4.5:1 in both themes; «تازه» and «نمونه» are text, not colour
  alone.
- No horizontal page scroll at 375 px.

## Acceptance Criteria

- [x] AC-01: The catalog definition has unique topic and question ids, every id fits the id rule, every question
      names a listed topic, and every text holds exactly the slot its slot kind says.
- [x] AC-02: Every capability code in the catalog exists in the capability registry.
- [x] AC-03: With a capability switched off, its questions are absent; a topic left empty is absent; the counts match
      the listed items.
- [x] AC-04: A question added 30 days ago is «تازه»; one added 31 days ago is not; «تازه» topics come first.
- [x] AC-05: `GET /api/ai/v1/questions/catalog` returns the catalog for a signed-in actor and rejects an anonymous
      request.
- [x] AC-06: The questions that have a starter card today are sent with exactly the same wording as before.
- [x] AC-07: The help reply lists one sample per listed topic and offers the same samples as suggested actions.
- [x] AC-08: Web: the empty `/chat` page shows the headline, the summary line, the centred composer and the topic
      chips; the starter card grid and the introduction block are gone.
- [x] AC-09: Web: the headline and a chip open the catalog in place; «بستن» and Escape close it; focus moves as
      specified.
- [x] AC-10: Web: a row without a slot sends its question; a symbol row sends the question for the picked symbol; a
      fund or contract row fills the composer with the example selected and sends nothing.
- [x] AC-11: Web: with a failed catalog request the composer still sends a typed question, and the opened headline
      offers a retry.
- [x] AC-12: Web: a question from the market column is still submitted or prefilled on `/chat`.
- [x] AC-13: Phone: `/m` shows the headline block and «دیده‌بان من»; the starter list is gone; the headline block and
      the «چه بپرسم؟» button open the sheet.
- [x] AC-14: Phone: rows behave as AC-10; the symbol picker opens in the same sheet and can go back to the list.
- [x] AC-15: Phone: on `/m/c/$threadId` a chosen question is sent in that conversation.
- [x] AC-16: Telegram: the gateway registers `/ask` and `/credits` for private chats on start; a failed registration
      is logged and polling continues.
- [x] AC-17: Telegram: `/ask`, `/start` and `/help` send the catalog message with one button per listed topic; a topic
      button sends its questions; every callback is at most 64 bytes.
- [x] AC-18: Telegram: a question button runs the example question through the normal question path; an unknown id
      gets the fixed sentence.
- [x] AC-19: Telegram: an unlinked user gets the catalog with the link line; a question button gives the link
      prompt.
- [x] AC-20: `starter-prompts.ts` no longer holds a prompt list; no frontend file names a catalog question.
- [ ] AC-21 (owner): on a real iPhone and a real Android phone the home page and the sheet are comfortable with one
      hand, and the keyboard does not cover the composer.
- [ ] AC-22 (owner): in the production bot the menu shows «از ساپیو چه می‌توانم بپرسم؟» without sending `/start`, and
      one question button of each topic gives the expected answer.
- [ ] AC-23 (owner): every catalog question gives the expected answer in production. Task 1.3 found a
      deterministic routing test for all 19 questions (`AskableQuestionCatalog183Tests`,
      `Question_WithItsExample_RoutesToItsCapability`), so no question depends on the model alone for its wording; this
      check is about the data and the switches of the production server.

## Verification Notes (2026-12-04)

- AC-01 to AC-07, AC-16 to AC-19: unit tests `AskableQuestionCatalog183Tests`, `AssistantHelpReply121Tests`,
  `TelegramAiAssistant089Tests`, `TelegramGateway130Tests`; AC-05: `AssistantHelpReply121EndpointTests`.
- AC-08 to AC-15, AC-20: Vitest `question-catalog.test.ts`, `new-chat-home.test.tsx`, `new-chat-page.test.tsx`,
  `question-symbol-picker.test.tsx`, `question-catalog-sheet.test.tsx`, `question-routes.test.tsx`.
- Browser: `node scripts/question-catalog.browser.mjs` in `src/frontend`: 22 checks on the fixture at 1440, 1024, 768
  and 375 px (web) and 430, 375, 360 and 320 px (phone), both themes; log and screenshots in `evidence/browser/`.
- The Telegram bot and the production server were not called. The phone browser script
  `scripts/mobile-workspace.browser.mjs` was updated for the new home page but not run (it needs a production build
  on the Worker runtime).

## Assumptions

- A1 (OQ-348): the first content of the catalog is the table in requirement 9. The option screen answer (Feature 172)
  is left out until a wording is given. On 2026-12-04, after the implementation report, the owner added the topic
  «سهامداران» with «سهامداران عمده ‹نماد›» (Feature 182, `MajorShareholdersAnswers:Enabled`): 19 questions in 6 topics.
- A2 (OQ-349, revised by OQ-577 to 14 days and at most 2 topics): «تازه» lasts 30 days from the release date, and the summary line says «K پرسش تازه در ۳۰ روز اخیر»
  instead of naming a month.
- A3 (OQ-350): all four option questions follow `OptionAnswers:StarterCardEnabled`, so one switch hides options from
  discovery while typed option questions keep working.
- A4 (OQ-351): the help reply starts with «سلام! من ساپیو، دستیار هوشمند بازار سرمایه هستم. الان به N پرسش در M موضوع
  پاسخ می‌دهم. برای نمونه بپرسید:».
- A5 (OQ-352): a fund or contract question fills the composer with its example selected; it is not sent.
- A6 (OQ-353): no feature switch. The web change is rolled back by reverting the release; the Telegram menu by
  `TelegramGateway:RegisterCommandsOnStart`.
- A7: a question started from a Telegram button is billed like a typed question (Gate A decision 4).
- A8: the web font and the Telegram look of the visual reference are illustrative; the product keeps its own font
  and tokens.
