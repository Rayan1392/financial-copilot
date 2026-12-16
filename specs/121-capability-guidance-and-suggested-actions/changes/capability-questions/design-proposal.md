# Design proposal — answer "what can I ask?" questions in chat

Status: **Approved at Gate A by Kamran on 2026-12-16** (card «تأیید با پیشنهادهای پیش‌فرض»: decisions 1=A rules grammar, 2=full grouped list + «همهٔ پرسش‌ها», 3=greeting unchanged)
Kind: change to Feature 121 (assistant help) — `specs/121-capability-guidance-and-suggested-actions/changes/capability-questions/`
Layers / Area: backend, frontend (small), telegram-gateway (none) · AI / Conversations
Depends on: 121 (assistant help), 183 (askable question catalog), 186 (product guide answer)

## Trigger
Owner, 2026-12-16: chat should answer «چی بپرسم»، «چه بپرسم»، «چی بلدی»، «به چه پرسش‌هایی پاسخ میدی» and similar.
Typing «چه بپرسم؟» today returns the F186 generic guide answer with two examples.

## What exists today (develop 37f9aa5)
- `AssistantHelpIntentRules` (F121) already routes a whole short message (≤80 chars) to `assistant_help`, free,
  before any model call. Matching is **exact** against three phrase lists (greetings, introductions, "what can I ask").
- Owner's examples against those lists:
  - «چی بپرسم» ✔ matches · «چی بلدی» ✔ matches
  - «چه بپرسم» ✘ (only «چه سوالی بپرسم» is listed) → falls through to the model → Unsupported → F186 guide answer
  - «به چه پرسش‌هایی پاسخ میدی» ✘ · the app's own headline «الان به چه پرسش‌هایی پاسخ می‌دهم؟» ✘
- Reply (`AssistantHelpReplyComposer`): one intro line + **only the first question of each topic** (8 lines),
  with one chip each. Same reply for «سلام» and for «چی بپرسم». Outcome `InformationalReply` (no credit).
- The full list (F183 catalog, server-owned, switch-aware, ~34 questions in 8 topics incl. technical) is only
  reachable through the «چه بپرسم؟» button / desktop headline, which opens the catalog sheet.
- `assistant_help` is `GateRoutedOnly`: the interpretation model never sees it, so paraphrases the rules miss
  cannot reach it.

## Proposal
### 1. Paraphrase-tolerant rule (free, deterministic, no model)
Replace the exact "what can I ask" list with a small grammar over normalized tokens (ی/ک, ZWNJ, punctuation and
«؟» already normalized; colloquial and formal verb forms):

- optional lead: سلام، خب، لطفا، ساپیو، دستیار، الان، اینجا، از تو/ازت/از شما
- question word: چی، چه، چیا، کدوم، کدام، چه چیزی
- optional noun (closed list): سوال/سوالی/سوالایی/سوالاتی/سوالهایی، پرسش/پرسشی/پرسش‌هایی، چیزی/چیزایی، کار/کاری/کارهایی/کارایی، موضوعی/موضوعاتی، امکاناتی، قابلیتی/قابلیت‌هایی
- optional «به/درباره/راجع به» before the question word
- verb (closed list): بپرسم، میتونم/میتوانم بپرسم، میشه/می‌شود پرسید، بلدی/بلدید، میدونی، میتونی/میتوانی (انجام بدی)، جواب/پاسخ میدی/میدهی/میدین/میدهید/می‌دهی/می‌دهم، پشتیبانی میکنی، داری/دارید (only after امکانات/قابلیت)
- fixed whole-message phrases: راهنما، help، فهرست/لیست سوالات، فهرست پرسش‌ها، نمونه سوال، سوالات نمونه، الان به چه پرسش‌هایی پاسخ می‌دهم

Safety (so other routing is untouched):
- still whole-message only and ≤80 chars; no match if any token resolves to a symbol/fund (e.g. «چی بپرسم درباره فولاد»
  keeps today's path);
- the noun list excludes market words (سهم، نماد، صندوق، …), so «چه سهمی بخرم»، «کدوم صندوق جواب میده» never match;
- runs at the same point as today (after unavailable-topic, before the model) and never answers a pending question.
- Test corpus: ~60 positive paraphrases and ~40 negatives (real chat questions from answer-gaps + the F186 "where"
  questions such as «اختیار معامله کجاست؟», which keep the guide answer).

### 2. A fuller reply for "what can I ask" (greeting reply unchanged)
- Split the reply: **greeting/introduction** keeps today's short reply; **capability question** gets the
  topic list: each visible topic with its questions in short form (slot shown as «نماد»/«صندوق»), experimental
  topics marked «آزمایشی», from the same F183 catalog (so switch-off topics stay hidden and new topics such as
  technical appear automatically).
- Chips: one runnable example per topic (as today).
- Web/PWA/Mini App: one extra action «همهٔ پرسش‌ها» that opens the existing catalog sheet (new action kind
  `OpenQuestionCatalog`; frontend renders it as a button). 
- Telegram/Bale: same text (≈1.5–2 KB, under the 4096 limit) + example buttons; the catalog-sheet button becomes a
  link to sapioai.ir.
- 0 credits, no model call, no conversation task state written (unchanged).

### 3. Not in scope
- No LLM fallback for paraphrases the grammar misses: they keep reaching the F186 guide answer, which already
  explains what Sapio does. (Alternative below.)
- No change to F186, F189 rewrite, F194 help assistant, or the catalog content.

## Alternatives
- A. Rules only (recommended): free, instant, testable; misses fall back to F186.
- B. Rules + let the model pick `assistant_help` (drop `GateRoutedOnly` or add it to F189 rewrite targets): catches more
  paraphrases, but adds a capability to the interpretation prompt shared by every question (risk of stealing real
  questions, prompt size), and the turn has already paid a model call.
- C. Only add the missing phrases to the exact lists: smallest change, but every new wording needs a release.

## Owner decisions (Gate A)
1. Matching: A (rules grammar) / B / C — recommended A.
2. Reply: full grouped list + «همهٔ پرسش‌ها» button (recommended) / keep today's 8-sample reply and only widen matching.
3. Greeting «سلام» keeps today's short reply — recommended yes.

## Risks
- A too-broad grammar could catch a real question → mitigated by closed noun/verb lists, symbol check, negative corpus.
- Long list on a small phone screen → short row form; the sheet button for the full view.
