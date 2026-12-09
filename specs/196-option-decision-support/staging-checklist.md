# Staging checklist for the owner (Feature 196 S1 + S2)

Branch `feature/196-option-decision-support`. Nothing here goes to `develop`, a tag or production until every line is
checked on staging and the owner approves in words.

## Before

- [ ] Staging runs the branch build (API, worker, web) with its own database; migrations `AddOptionSelectionSnapshots`
      and `AddSemanticIntentTurns` applied (ConversationDbContext).
- [ ] Option data is flowing (contracts, order book, analytics snapshot) for a few underlyings with calls and puts.
- [ ] `.env`: `OPTION_ANSWERS_ENABLED=true`, `OPTION_ANSWERS_SELECTION_ENABLED=true`, `SEMANTIC_INTENT_MODE=Shadow`.
- [ ] Fees: `OptionAnswers` trade/exercise fees and the settlement terms stay as they are until the owner confirms the
      official tariff (task 5.4). With terms unconfirmed, acquisition sizing must say it is not executable.

## Shadow (no change to answers)

- [ ] Ask the owner's 10 example questions. Answers are exactly today's; the admin tab «درک پرسش اختیار» shows the
      turns (entry, path, model calls, latency, cost) and «تاریخچه پرسش و پاسخ کاربران» filter «سایه» finds them.
- [ ] No question text in the turn list; correlation id matches the API log line.

## Primary (`SEMANTIC_INTENT_MODE=Primary`)

- [ ] «با سرمایه یک میلیارد تومان … اهرم … برج ۹ کدام قرارداد» → selection answer: capital is not used as a budget,
      hypothetical rows marked «فرضی؛ پیشنهاد تخصیص نیست», the allocation question asked; 3 credits.
- [ ] Same with «بودجه ۳۰ میلیون تومان»: sizing per contract with «حداکثر زیان خود اختیار» and the binding limit.
- [ ] A put question («کدام اختیار فروش …»): |Δ| used, groups and leaders present.
- [ ] Card: change the allocation and a scenario chip; the card recalculates within a second, «تغییر کرد» marks a
      changed leader; over 15 minutes later the card says it is a simulation; after 30 days the recalculation answers
      «این پاسخ قدیمی است».
- [ ] Telegram: the same question gives the text answer with the neutrality line and no card controls.
- [ ] A long multi-part question: up to 3 parts run, the rest are announced as not run.
- [ ] Model failure (wrong key or `SemanticIntent:TimeoutMilliseconds=500`): answer falls back to the deterministic
      reading or today's route; the admin tab shows the fallback.
- [ ] Guide: the card link opens `/options-guide#contract-selection`.

## After

- [ ] Admin tab numbers for the day look plausible (p95 latency, cost per turn).
- [ ] Turn back to `SEMANTIC_INTENT_MODE=Off` and `OPTION_ANSWERS_SELECTION_ENABLED=false`: today's behaviour returns.
- [ ] Owner's written approval → then merge `feature/196` into `develop` (PR 102) and add the CHANGELOG line only when
      the switch is turned on in production.
