-- Feature 178 — how often a symbol was corrected, offered as "did you mean", or not found.
--
-- Read-only. Run inside a read-only session, e.g.
--   PGOPTIONS='-c default_transaction_read_only=on -c statement_timeout=60000' \
--     psql "$DSN" -v ON_ERROR_STOP=1 -f 178-symbol-understanding.sql
--
-- Source: "Messages"."AssistantPayloadJson" of assistant messages.
--   corrected     the payload carries "EntityCorrection" (a mistyped symbol was replaced and the answer says so)
--   did_you_mean  Outcome 3 (DisambiguationNeeded) with a ChooseEntity suggested action
--   not_found     OutcomeReasonCode 'entity_not_found'
-- DialogueOutcome is stored as an enum ordinal (see specs/155-admin-unanswered-question-demand-report/queries.sql).
-- The action kind is matched as ordinal 1 or as the name 'ChooseEntity': not yet checked against a stored payload.

-- Q1. Per day, last 30 days.
WITH turns AS (
    SELECT (m."CreatedAt" AT TIME ZONE 'Asia/Tehran')::date AS day,
           m."AssistantPayloadJson"::jsonb                  AS p
    FROM "Messages" m
    WHERE m."Role" = 'Assistant'
      AND m."CreatedAt" >= now() - interval '30 days'
      AND m."AssistantPayloadJson" IS NOT NULL
)
SELECT day,
       count(*)                                                                       AS answers,
       count(*) FILTER (WHERE p -> 'EntityCorrection' IS NOT NULL
                          AND p ->> 'EntityCorrection' IS NOT NULL)                   AS corrected,
       count(*) FILTER (WHERE (p ->> 'Outcome')::int = 3
                          AND EXISTS (SELECT 1 FROM jsonb_array_elements(COALESCE(p -> 'SuggestedActions', '[]'::jsonb)) a
                                      WHERE a ->> 'Kind' IN ('1', 'ChooseEntity')))   AS did_you_mean,
       count(*) FILTER (WHERE p ->> 'OutcomeReasonCode' = 'entity_not_found')         AS not_found
FROM turns
GROUP BY day
ORDER BY day DESC;

-- Q2. The corrections themselves, most frequent first (review for wrong corrections).
SELECT m."AssistantPayloadJson"::jsonb -> 'EntityCorrection' ->> 'Typed'  AS typed,
       m."AssistantPayloadJson"::jsonb -> 'EntityCorrection' ->> 'Symbol' AS corrected_to,
       count(*)                                                           AS times
FROM "Messages" m
WHERE m."Role" = 'Assistant'
  AND m."CreatedAt" >= now() - interval '30 days'
  AND m."AssistantPayloadJson"::jsonb ->> 'EntityCorrection' IS NOT NULL
GROUP BY 1, 2
ORDER BY times DESC, typed
LIMIT 200;
