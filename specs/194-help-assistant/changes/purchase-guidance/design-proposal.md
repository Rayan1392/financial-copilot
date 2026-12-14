# Help assistant purchase guidance (BUG, Feature 194/197)

Status: Approved by Kamran on 2026-12-14 (Gate A and B together, card «تأیید طرح و پلن (Gate A و B)»)

## Problem
Asked «خواستم اعتبار بخرم», the @SapioAI_Support assistant (and the web help panel) says to buy from «پروفایل حساب»
and links https://sapioai.ir/profile. Purchases happen on TahlilApp's Sapio page, https://tahlilapp.com/sapio#pricing.

## Causes (code on develop 904b95b)
1. Product guide section `credit` (ProductGuideContent.cs) says «اشتراک و خریدها در پروفایل حساب هستند» and only
   links /profile; the fixed starter answer (HelpFixedAnswers.cs) links /profile too.
2. The helper cannot link outside sapioai.ir: the prompt forbids addresses, Parse rejects any `http`, pagePaths
   must be guide routes. Frontend D-Q6 (spec 153) kept purchase guidance text-only until TahlilApp's purchase page
   was confirmed; the owner has now confirmed it (2026-12-14).
3. The guide never names the plans.

## Proposed fix
- One owner `TahlilAppPurchase` (Application/ProductGuide): page URL, plans URL, link label, and the four plans
  (Free / Plus / Pro / Max: price, credits, period) as on the live page 2026-12-14.
- Rewrite guide section `credit`: 1) open TahlilApp's Sapio page, 2) pick a plan under «پلن‌ها و قیمت»,
  3) pay, 4) sign in to Sapio with the same TahlilApp account; plan list; «قیمت قطعی همان صفحه است»; /profile kept
  only for remaining credit and purchase history. Telegram/Bale «از تحلیل‌اپ بخرید» lines point to the same steps.
- Allow exactly one external link: the plans URL becomes a known link (label «پلن‌ها و خرید اشتراک در تحلیل‌اپ»).
  The answer text still carries no address; the link travels in pagePaths. Telegram renderer and web panel open it
  as an external link; /guide shows it as a button in the credit section.
- Fixed starter answer «اعتبار چطور کم می‌شود و از کجا اعتبار بخرم؟» rewritten the same way.
- Tests: guide/corpus, Parse (allowed link kept, other addresses still rejected), Telegram renderer, fixed answer,
  web panel link. BUG entry in specs/bugs.md, change folder specs/194-help-assistant/changes/purchase-guidance/,
  CHANGELOG Fixed line (Persian). No migration, no config, no gateway change.

## Open point
- Free plan: the live page says 25 credits once; the code seed grants 250. Guide states what the page says
  unless the owner says otherwise.
