# Feature 178 slice 2 — prompt size before and after (task 0.3)

Date: 2026-12-02. Measured from the prompt builders with the registry of `InitialConversationalCapabilityCatalog`
(20 enabled capabilities) and the slice 1 symbol fixture; no model was called. Tokens are the code's estimate
(`CapabilityPromptSection.EstimateTokens`, characters / 3). Persian text usually takes more tokens per character than
this estimate, so the real counts come from the owner's live run (AC-12, `usage.totalTokens`).

| Prompt | Characters | Estimated tokens |
|---|---:|---:|
| Interpretation system prompt v2 (before; `PromptV3Enabled=false`) | 1,897 | 633 |
| Interpretation system prompt v3 (after) | 4,776 | 1,592 |
| — of which the capability section (budget 1,600) | 2,464 | 822 |
| Rewrite system prompt (`QuestionRewrite_v1`, only on a not-understood question) | 3,162 | 1,054 |

User message with the catalog facts appended:

| Message | Characters | Estimated tokens |
|---|---:|---:|
| «روند فروش فولاذ» (a mistyped symbol: three close symbols listed) | 231 | 77 |
| «تحلیل فولاد» (one known symbol) | 149 | 50 |

Before slice 2 the user message was the question alone (about 5 tokens for these examples).

Reading: each interpreted question sends about 960 more estimated input tokens than before (prompt v3 plus the facts).
The system prompt is identical on every call for one registry version, so a provider's prompt cache can serve it. A
not-understood question adds one rewrite call (about 1,100 input tokens and at most 160 output tokens).
