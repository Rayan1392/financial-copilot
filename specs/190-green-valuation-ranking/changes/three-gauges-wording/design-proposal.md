# Design: «سهمی که سه گیجش سبز باشه» reaches a retired capability (BUG-170)

Status: Gate A: Approved by Kamran on 2026-12-17

## Report

Prod v2.5.0, 2026-12-17: «سهمی رو نشون بده که سه گیجش در منطقه سبز باشه» → `semantic:ps_gauge_visualization`,
Unsupported `capability_retired` («این قابلیت به‌دلیل توقف منبع دادهٔ قبلی غیرفعال شده است»), routing 5.5 s, 0 credits.

## Reading

The three valuation gauges (P/E, P/S, equilibrium price): «منطقهٔ سبز» is the language of the valuation gauge card and of
«سه‌سبز». The F199 technical gauges are labelled «مثبت/منفی» and the technical screen reads one gauge rating only.
Owner chose this reading at Gate A.

## Causes

1. Retirement is enforced only at execution (`ChatCapabilityAvailability.RetiredRoutes`). In the registry,
   `ps_gauge_visualization` and `symbol_vs_industry_relative_valuation` are `Enabled` and not gate routed, so
   `GetEnabled()` offers them to the model interpretation prompt, the rewrite and guidance projections and the
   `DeterministicCapabilityInterpreter`. The latter scores `ps_gauge_visualization` 0.95 for any message with «گیج» or
   «gauge», even without P/S.
2. `GreenValuationRankingIntentRules` matches the green phrase («گیج … سبز») but needs a list word or a count; singular
   «سهمی … نشون بده» has neither, so the F190 gate passes the message on.

## Correction (no material design change to F190)

- Retired capabilities are registry-disabled (`Enabled = false`): never offered to any interpreter, rewrite or guidance.
  `Find` still returns them, and the executor/availability retired answer stays as a safety net.
- The deterministic «گیج» keyword rule (and its P/S boost and `hasGauge && hasPs` preference) applies only when that
  capability is enabled.
- F190 rules also accept a request to show or introduce shares: «سهمی/سهم‌هایی/سهامی» or «نشون بده/نشان بده/معرفی کن/
  بیار/پیدا کن», with the green phrase and no buyer/fund/holder word. A one-share yes/no question («اخابر سه‌سبز است؟»)
  still stays with the valuation gauges answer.
- With `GreenValuationRanking__Enabled` off the F190 gate passes the message on (no "not enabled" text); it no longer
  reaches the retired answer. Implementation note: the relative-valuation route was left enabled (see tasks.md).
