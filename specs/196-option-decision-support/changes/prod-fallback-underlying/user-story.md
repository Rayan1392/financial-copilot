# BUG-142 — option question on the fixed-rule fallback falls to Unsupported

## Feature Folder   `196-option-decision-support/changes/prod-fallback-underlying`
## Layers / Area    backend · AI
## Priority         P1
## Complexity       M
## Depends On       196-option-decision-support
## References       design-proposal.md (this folder), docs/ai-semantic-intent-layer.md, specs/196-option-decision-support/design-proposal.md §6, §20 (G3, G5)

## Story

As an investor asking «۲۰۰ میلیون تومان دارم و فکر میکنم وبملت ۱۵٪ رشد کند، کدام اختیار خرید؟», I get the contract
selection answer even when the model reading is late, and when my question lacks the symbol I am asked for it instead of
being told the question cannot be answered.

## Acceptance criteria

- AC-1: The owner's prod question, with the model reading failing (timeout), plans contract_selection Execute with
  underlying وبملت, total capital 2,000,000,000 rial and expected move +15%, and the gate routes option_selection.
- AC-2: The same question read by the model still routes option_selection (no regression).
- AC-3: The fallback finds an underlying anywhere in the question when the word is a listed option underlying (either
  name); a cue word is no longer required. A cue candidate that is not listed loses to a listed word.
- AC-4: A selection question without a symbol («۲۰۰ میلیون تومان دارم، کدام اختیار خرید؟») routes option_selection
  and asks for the symbol free of charge, keeping the understood values; the bare symbol reply («وبملت») completes it
  with those values.
- AC-5: Fallback money: «N تومان/ریال دارم» and «سرمایه(ام) N» are total capital (OQ-466); other amounts stay unknown.
- AC-6: Fallback move: «فکر می‌کنم / انتظار دارم / احتمالاً … N٪/درصد رشد|افت کند» is the expected move, signed.
- AC-7: SemanticIntent:TimeoutMilliseconds is 8000 in code and appsettings.json (OQ-467).
- AC-8: Existing corpus, gate and selection suites stay green.

## Out of scope

Latin TSE symbol in card titles, task-state expiry, the general answer path's own limits.
