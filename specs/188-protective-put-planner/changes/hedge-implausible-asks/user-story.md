# BUG-143 — hedge answer with only implausible put offers

## Feature Folder   `188-protective-put-planner/changes/hedge-implausible-asks`
## Layers / Area    backend · frontend · Options
## Priority         P2
## Complexity       S
## Depends On       188-protective-put-planner, 168-option-comparison-answers (changes/implausible-quotes)
## References       design-proposal.md (this folder), src/backend/FinancialCopilot.Application/FinancialData/Options/OptionComparisonPolicy.cs

## Story

As a holder asking for a hedge, when the only put offers are above the strike, I am told there is no usable offer now,
not that a put cannot lower my loss.

## Acceptance criteria

- AC-1: A put ask level above `OptionComparisonPolicy.MaxPlausiblePrice` (put: strike) never reaches the optimizer.
- AC-2: A put whose asks are all implausible has row state `implausible_ask`, labelled «قیمت عرضهٔ غیرعادی» in the card and text.
- AC-3: With no usable quote and at least one `implausible_ask` row, emptiness is `only_implausible_asks` with the OQ-468 sentence; 0 credits.
- AC-4: Plausible asks that cannot lower the loss keep `no_put_lowers_loss` with the reworded sentence.
- AC-5: Existing hedge goldens and tests stay green.
