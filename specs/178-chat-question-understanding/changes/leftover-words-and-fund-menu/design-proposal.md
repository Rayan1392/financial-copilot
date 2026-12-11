# Design proposal — words glued to the share name, and the «تحلیل جامع» chip with no analysis offer

Status: **Gate A approved by Kamran on 2026-12-11** (card «تأیید با پیشنهادهای پیش‌فرض» + «بله موافقم با طرح»; Q1–Q4 as recommended; fund menu rule from his message 06:36 UTC)
Provisional id: BUG-145 (BUG-144 is the newest on develop) · Layers: backend · Area: AI
Source: answer-gaps analysis (/mnt/project-files/answer-gaps/analysis-2026-12-10.md, items 1 and 6a)

## 1. Problem (from prod logs, 2026-11-26 … 2026-12-11)

| Question | Answer shown |
|---|---|
| «نماد اطلس چطور اختیار نداره؟» | «نماد «اطلسنداره» را در فهرست نمادها پیدا نکردم» |
| «گزارش عملکرد ماهانه فباهنر» | «…«ماهانهفباهنر»…» |
| «گیج p/s شگل رو نشون بده» | «…«شگلنشون»…» |
| «گیج تعادلی منجیل رو داری؟» | «…«منجیلداری»…» |
| «گزارش عملکرد آبان 1405 بپیوند رو نشان بده» | «…«آبانبپیوندرو»…» |
| «پوشش ریسک نماد دبالک رو بررسی کن» | not found |

17 turns from 11 users in the last 7 days; the screen shows a made-up word, which reads as broken.
Separately, 33 of 71 «X را تحلیل کن» turns with no recent TahlilApp analysis (Dec 1–10) got no paid analysis offer,
among them «تحلیل جامع فولاد» and «تحلیل جامع رمپنا».

## 2. Root causes (code on develop 3a8487d)

1. **Fixed intent rules take the leftover words as the share.** `OptionComparisonIntentRules.TryMatch` (and the same pattern in
   the gauge / monthly-report / hedge rules) removes known words (`Fillers`) and joins every remaining token as the company
   text. A word that is not in the list («نداره», «نشون», «داری», «ماهانه», «آبان») stays in it.
2. **The resolver tries only the whole phrase.** `CanonicalQueryEntityResolver.ResolveAsync` matches the full mention; the
   Feature 178 typo correction skips mentions with a space; so «اطلس» alone is never tried.
3. **The not-found word is shown with its spaces removed.** `NormalizeIdentity` (`Replace(" ", "")`) builds
   `EntityResolutionResult.NotFound`, and `AiDialogueOutcomePolicy.ComposeUnresolvedSymbol` prints it.
4. **No model rescue for these turns.** The F178/BUG-117 rewrite does run on `NotFound`, but it is skipped whenever a fixed
   rule produced `earlyInterpretation` (`ConversationTaskStateContracts` ~1431). So answers reached through a fixed rule never
   get the model's second look. (Correction to my chat reply: the semantic model did not pick «اطلس نداره»; the fixed
   option rule did, before the model.)
5. **Funds are not in the share catalog.** `CachedSymbolCatalog` loads `Companies` only; «اطلس» is a fund (ETF), so even the
   right word gives "not found". The option route already knows listed underlyings (`IsListedUnderlyingAsync`, BUG-140).
6. **Chip «تحلیل جامع X» gets no offer.** It is a follow-up chip (`RelatedFollowUpTexts.ComprehensiveAnalysis`) sent with a
   `SuggestedActionId`; `SymbolGroundedFallbackEligibility` rejects every structured action (`structured_action`). Typed,
   the same text gets the offer.

## 3. Proposed change

A. **Leftover-word resolution (resolver, one owner).** When the full mention is not found and has 2–4 words, try each word
   and each contiguous sub-phrase against the catalog (exact keys only, then the existing F178 typo rule per single word).
   Exactly one company → use it. Several → Ambiguous with those candidates. None → continue to B/C.
B. **Fund awareness.** If a word exactly matches a fund symbol/name (F179/F187 fund catalog), answer per route:
   options → «اطلس صندوق است و اختیار معامله‌ی فعالی ندارد» (or the chain when it is a listed underlying, e.g. اهرم);
   gauges / monthly sales / statements → «X صندوق است؛ برای صندوق‌ها … (پرتفوی ماهانه)» with that chip.
C. **Model rescue after a fixed rule.** Allow the existing one-call rewrite (`NotUnderstood`) when a fixed rule's company slot
   ends in NotFound, kept only if the rewritten question resolves to a real share (same "kept only if" rule as BUG-117).
   Bounded: one call, existing timeout and budget; no extra charge.
D. **Honest wording.** Show the typed words with spaces («اطلس نداره»), never the glued identity.
E. **Chip offer.** The «تحلیل جامع X» follow-up chip is eligible for the F163 offer (only this chip id; other structured
   actions stay excluded).

F. **Symbol menu shows only what the symbol can answer** (owner, 2026-12-11, screenshot of «اطلس»). Today
   `symbolAnalysisPrompts` (src/frontend/src/lib/chat/symbol-prompts.ts) offers monthly sales, quarterly report, balance
   sheet and «با صنعت خودش مقایسه کن» for every symbol, gauges by a global switch only; options/hedge are already per symbol
   (`useListedOptions`, so the app does list «اطلس» as an option underlying — to confirm against prod data). Proposed: one
   backend endpoint «what this symbol has» (kind = share | fund; has monthly sales; has quarterly statements; has the three
   gauges; has an industry peer group with gauges) read from our own tables, and the menu filters by it:
   - industry comparison only when the symbol has P/E, P/S and equilibrium and enough peers (owner's rule);
   - gauges only when the symbol has them;
   - monthly sales / production / quarterly / balance sheet only for shares with that data;
   - **funds (owner's rule, 2026-12-11):** no monthly sales, production/sales, quarterly report, balance sheet, industry
     comparison or gauges. Offer «پرتفوی X» (F179 monthly portfolio). «سهامداران عمده X» only when the fund is an ETF
     (traded units). Assumption to confirm: option/hedge items stay only when the fund really has listed options (the
     existing per-symbol check), since an ETF such as اهرم does.
   The same check answers a typed «X را با صنعت خودش مقایسه کن» for a fund or a share without gauges with a clear
   sentence instead of the generic NoData (35 such turns in 14 days).

Out of scope: industry names as subjects, multi-symbol portfolio questions (items 7 and 11).

## 4. Questions for the owner (Gate A)

- **Q1** Fund in an option question: answer «صندوق است و اختیار ندارد» from the listed-underlying table (recommended), or
  only say "not found"?
- **Q2** Model rescue (C): enable for every fixed rule (recommended), or options and gauges only?
- **Q3** Chip offer (E): allow for the «تحلیل جامع» chip only (recommended), or for every follow-up chip whose text is a
  single-company question?

- **Q4** Symbol menu (F): filter by the symbol's own data as above (recommended), or only hide industry comparison and
  gauges for funds?

## 5. Risks

- Sub-phrase matching could pick a real symbol hidden in a common word (e.g. «کاما» in a sentence). Mitigation: exact keys
  only, never fuzzy for sub-phrases, and Ambiguous when more than one.
- Extra model call on some not-found turns (≈20/week): small cost, bounded by the existing rewrite switch
  `QuestionUnderstanding:SecondAttemptEnabled`.

## 6. Tests

Regression cases for every prod question above, plus «اختیار اهرم» (fund that is an underlying), «تحلیل جامع فولاد» as a
chip (offer shown), and a real typo («فولاذ») that must still get the existing correction.
