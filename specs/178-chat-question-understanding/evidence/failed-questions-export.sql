-- Feature 178, task 0.2 — export of real questions for the replay (AC-13).
--
-- Read-only. Run on production inside a read-only session, e.g.
--   PGOPTIONS='-c default_transaction_read_only=on -c statement_timeout=60000' \
--     psql "$DSN" -v ON_ERROR_STOP=1 -At -F $'\t' -f failed-questions-export.sql > feature178-questions.tsv
-- Never commit connection strings or passwords; supply the DSN from the environment.
--
-- Output columns (tab separated): bucket, outcome, reason, capability, question.
--   bucket   'not_answered' = every question of the last 60 days whose turn did not end as Answered;
--            'answered'     = a random sample of 500 answered questions of the same period (regression guard).
--   outcome  DialogueOutcome ordinal as stored in the payload: 0 Answered, 1 PartialAnswer, 2 ClarificationNeeded,
--            3 DisambiguationNeeded, 4 NoData, 5 Unsupported, 6 TemporarilyUnavailable, 7 Failed.
-- No user, conversation, tenant or time column is exported; only the question text. Review the file before
-- sharing it: a question can itself contain personal text.
--
-- Turn pairing follows specs/155-admin-unanswered-question-demand-report/queries.sql (same ConversationId and
-- identical CreatedAt). The automation actor (Telegram gateway batch) is excluded.
WITH params AS (
    SELECT now() - interval '60 days'                                AS from_ts,
           ARRAY['22222222-2222-2222-2222-222222222222']::uuid[]     AS automation_actor_ids
),
turns AS (
    SELECT regexp_replace(u."Content", E'[\\t\\r\\n]+', ' ', 'g')   AS question,
           a."AssistantPayloadJson"::jsonb                           AS p
    FROM "Messages" u
    JOIN "Messages" a ON a."ConversationId" = u."ConversationId"
                     AND a."CreatedAt" = u."CreatedAt"
                     AND a."Role" = 'Assistant'
    JOIN "Conversations" c ON c."Id" = u."ConversationId"
    CROSS JOIN params
    WHERE u."Role" = 'User'
      AND u."CreatedAt" >= params.from_ts
      AND NOT (c."ActorId" = ANY (params.automation_actor_ids))
      AND length(u."Content") <= 300
),
facts AS (
    SELECT question,
           COALESCE((p ->> 'Outcome')::int, -1)             AS outcome,
           COALESCE(NULLIF(p ->> 'OutcomeReasonCode', ''), '') AS reason,
           COALESCE(p ->> 'SemanticCapabilityCode', '')     AS capability
    FROM turns
),
not_answered AS (
    SELECT 'not_answered' AS bucket, outcome, reason, capability, question
    FROM facts
    WHERE outcome NOT IN (0, -1)
),
answered AS (
    SELECT 'answered' AS bucket, outcome, reason, capability, question
    FROM facts
    WHERE outcome = 0
    ORDER BY random()
    LIMIT 500
)
SELECT bucket, outcome, reason, capability, question FROM not_answered
UNION ALL
SELECT bucket, outcome, reason, capability, question FROM answered;
