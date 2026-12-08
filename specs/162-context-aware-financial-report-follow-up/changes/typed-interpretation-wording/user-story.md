# User Story: Typed «… را تفسیر کن» routes like «… را تحلیل کن» (BUG-135)

## Feature Folder

`162-context-aware-financial-report-follow-up/changes/typed-interpretation-wording`

## Layers / Area

Layers: backend
Area: AI

## Priority

P1

## Complexity

S

## Depends On

162-context-aware-financial-report-follow-up (change `report-interpretation-suggestion`), 154-ai-balance-sheet-report

## References

- `src/backend/FinancialCopilot.Application/AI/Orchestration/FollowUps/ReportInterpretationFollowUp.cs` (the three suggestion wordings)
- `src/backend/FinancialCopilot.Application/AI/Orchestration/FinancialStatementTableIntentRules.V2.cs` (`CanonicalizeV2`, balance-sheet analysis cues)
- `src/backend/FinancialCopilot.Application/AI/Orchestration/FinancialStatementTableIntentRules.cs` (`LooksLikeQuarterlyReportTableQuery`)
- `src/backend/FinancialCopilot.Infrastructure/AI/OrchestrationV2/Adapters/CanonicalQueryEntityResolver.cs` (`NotFound` joins the mention without spaces)
- `specs/bugs.md` BUG-135

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As an investor typing in Sapio chat,
I want «ترازنامه رمپنا را تفسیر کن» to be understood like «ترازنامه رمپنا را تحلیل کن»,
so that I get an analysis of the company and not «نماد «رمپناتفسیر» را در فهرست نمادها پیدا نکردم».

## Business Context

Owner report 2026-12-08 (v1.85.0). The three Feature 162 interpretation suggestions («ترازنامه X را تفسیر کن»,
«صورت سود و زیان X را تفسیر کن», «روند فروش ماهانه X را تفسیر کن») work when clicked (DiscussReport) but fail when
the same sentence is typed, for example in a new conversation.

Cause: «تفسیر» was not an analysis cue on the V2 statement routes. The balance-sheet request was read as the
Feature 154 report table and the company hint kept «تفسیر» («رمپنا تفسیر»); the quarterly income-table rule did the
same; on the monthly route «تفسیر» became a second entity mention. The not-found reply joins the mention without spaces.

## Scope

- V2 canonical text: the whole word «تفسیر» reads as «تحلیل» (`CanonicalizeV2`), so every V2 rule that reads the
  canonical text (balance-sheet report, analysis, interpreter scores and entities) treats it like «تحلیل».
- `LooksLikeQuarterlyReportTableQuery`: «تفسیر» is an analysis cue, like «تحلیل».

## Out Of Scope

- Sending a typed «تفسیر» to Report Discussion (option not chosen by the owner).
- `FinancialStatementAnalysisIntentRules.ExtractCompanyHint` removes «را»/«کن»/… as substrings, which can cut a symbol
  that contains them (side finding, not changed here).

## Functional Requirements

1. «ترازنامه X را تفسیر کن» and «تفسیر ترازنامه X» route like «ترازنامه X را تحلیل کن» / «تحلیل ترازنامه X»: same
   capability candidates and the company mention «X».
2. «صورت سود و زیان X را تفسیر کن» routes like «صورت سود و زیان X را تحلیل کن».
3. «روند فروش ماهانه X را تفسیر کن» routes like «روند فروش ماهانه X را تحلیل کن».
4. Requests without «تفسیر» are unchanged (for example «ترازنامه X» still opens the Feature 154 report).

## Data / Schema

None.

## Acceptance Criteria

- AC-1: For each pair in FR 1–3 the deterministic V2 interpretation has the same capability candidates and entity
  mentions; no mention contains «تفسیر» (`InterpretWordingBug135Tests`).
- AC-2: «ترازنامه X را تفسیر کن» is not the Feature 154 report table.
- AC-3: Each `ReportInterpretationFollowUp.Message` wording, typed, yields no mention containing «تفسیر».
- AC-4: Unit tests green with no failure outside `specs/test-baseline.md`.

## Assumptions

- Gates A+B approved together by Kamran on 2026-12-08 (card «تأیید طرح و برنامه (A+B)»).
