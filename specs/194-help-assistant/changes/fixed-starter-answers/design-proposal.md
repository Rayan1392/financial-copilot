# Design proposal: fixed answers for the help assistant's starter questions

Status: **Approved at Gate A by Kamran on 2026-12-10** (card «تأیید با پیشنهادها»: Q1 backend catalog, Q2 no allowance, Q3 typed exact text + Telegram too, Q4 texts as pasted)
Feature: 194 help assistant, change `specs/194-help-assistant/changes/fixed-starter-answers/`
Layers / Area: backend + frontend · AI (help assistant), Telegram support (F197)

## Problem
The three starter chips of the help panel always send the same question to the LLM. Each tap costs a model call
(~20k-token corpus), takes seconds, uses one of the user's 30 free daily questions, and can fail (region 403, timeout).
The answers are already known and good (owner, 2026-12-10).

## Proposal (recommended)
1. **Curated answer catalog in the backend** (`HelpFixedAnswers`, Application layer, code-owned like the product guide):
   each entry = question text, answer text, page paths. Labels of the paths come from the corpus (`RouteLabels`),
   so a renamed page label is not duplicated. A unit test fails if a path is not a known corpus route.
2. **`AskHelpAssistant` answers a match before the allowance and the model**: normalized exact match of the question
   (Persian ی/ک for Arabic ي/ك, ZWNJ/space and repeated spaces unified, trailing «؟»/«?» and «.» ignored).
   No fuzzy matching: anything else still goes to the AI.
   - Outcome `fixed_answer`, disposition `Answered`, provider/model empty, 0 tokens, 0 attempts.
   - Not counted against the 30/day user allowance nor the 3000/day global cap; works even when the breaker is open.
   - Still stored as an interaction, so 👍/👎 works and the admin review page shows it (label «پاسخ ثابت»).
   - The burst limit (5/min, HTTP 429 in the controller) still applies.
3. **Starter list owned by the server**: `GET .../help-assistant/status` returns `starters` (the catalog's questions);
   the panel shows those chips. Chips and answers cannot drift apart. (Frontend `HELP_STARTERS` constant removed.)
4. **Same path for typed text and Telegram support**: because the match is inside the shared use case, a user who
   types exactly a starter question, and a Telegram support customer who sends it, get the same fixed answer with no
   model call. Telegram renders the links as it already does for model answers.
5. The answer still travels through the normal API (≈100 ms instead of seconds); the browser shows it as a normal
   answer, and it is sent back as history like any answer.

## Fixed texts (from the current AI answers the owner liked)
- «برای اختیار معامله (آپشن) کدام قسمت ساپیو بروم؟» → «برای پرسیدن دربارهٔ اختیار معامله، به چت بروید و پرسشتان را
  بنویسید؛ مثلاً «اختیار معامله اخابر را نشان بده». برای یادگیری مفاهیم اختیار معامله هم راهنمای آموزش را باز کنید.»
  Links: /chat «چت ساپیو», /options-guide «راهنمای اختیار معامله».
- «چطور تلگرام را به حسابم وصل کنم؟» → «۱. از منوی حساب، «اتصال تلگرام» را انتخاب کنید.\n۲. «اتصال به تلگرام» و سپس
  «باز کردن ربات تلگرام» را بزنید.\n۳. در ربات ساپیو دکمهٔ «START» را بزنید.» Link: /telegram-link «اتصال تلگرام».

- «اعتبار چطور کم می‌شود و از کجا اعتبار بخرم؟» → «هر پاسخ بسته به نوعش اعتبار هوش مصنوعی مصرف می‌کند؛ پاسخ‌های
  راهنما رایگان‌اند. اعتبار باقی‌مانده را از منوی حساب، کنار «اعتبار هوش مصنوعی» ببینید. خرید اعتبار و اشتراک از طریق
  تحلیل‌اپ انجام می‌شود.» Link: /profile «پروفایل حساب».

## Alternatives
- **Frontend-only** (chip shows a hard-coded answer, no request): truly instant and zero server work, but no log,
  no 👍/👎, not reused by typed text or Telegram, and the texts live in a second place. Not recommended.
- **Admin-editable answers (DB + admin tab)**: lets the owner edit texts without a release; more work (migration,
  admin UI). Deferred to backlog.

## Risks
- A fixed text can go stale when the product changes (e.g. the Telegram connect steps). Mitigation: texts sit next to
  the product guide content with a comment, and the route test catches removed pages.
- Exact match is strict on purpose; paraphrases keep using the AI (and its cost).

## Questions for the owner
- Q1 Where the answers live: backend catalog (recommended) / frontend only.
- Q2 Fixed answers do not use the daily free-question allowance (recommended) / they count.
- Q3 Typed exact text and Telegram support also get the fixed answer (recommended) / chips on the website only.
- Q4 Texts exactly as pasted (recommended) / owner edits them first.
