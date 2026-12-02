-- Feature 178 slice 2, task 0.1 — what was stored for the «عملکرد کحافظ» turn (BUG-086, D9 assumption 1).
-- The owner runs it; the agent never connects to production.
--
-- Read-only. Run inside a read-only session, e.g.
--   PGOPTIONS='-c default_transaction_read_only=on -c statement_timeout=60000' \
--     psql "$DSN" -v ON_ERROR_STOP=1 -f stored-turn.sql
--
-- No personal data: no user ids, no message text except the assistant's clarification text (a fixed system string).
-- Question for D9: which result blocks did the agent's turn store, and was the English clarification the only text
-- the chat showed? (If "comprehensive_analysis" is true, the Persian prose in Content came from the analysis summaries.)

SELECT m."CreatedAt" AT TIME ZONE 'Asia/Tehran'                                         AS at_tehran,
       m."Role"                                                                          AS role,
       length(m."Content")                                                               AS content_length,
       (p ->> 'Outcome')::int                                                            AS outcome,           -- 0 Answered, 2 ClarificationNeeded, 3 DisambiguationNeeded
       p ->> 'OutcomeReasonCode'                                                         AS reason,
       p ->> 'SemanticCapabilityCode'                                                    AS capability,
       p ->> 'Intent'                                                                    AS intent,
       p ->> 'ClarificationMessage'                                                      AS clarification_text,
       p ->> 'ComprehensiveAnalysisResult' IS NOT NULL                                   AS comprehensive_analysis,
       p ->> 'SymbolLookupTable' IS NOT NULL OR p ->> 'SymbolLookupResult' IS NOT NULL   AS symbol_lookup,
       p ->> 'ScannerResult' IS NOT NULL OR p ->> 'ScannerTable' IS NOT NULL             AS scanner,
       p ->> 'SymbolSnapshotResult' IS NOT NULL                                          AS symbol_snapshot,
       p ->> 'ExplainableAnswer' IS NOT NULL                                             AS explainable_answer,
       (SELECT array_agg(k ORDER BY k) FROM jsonb_object_keys(p) k
         WHERE p ->> k IS NOT NULL AND p ->> k NOT IN ('[]', '{}'))                      AS non_empty_payload_keys,
       jsonb_array_length(COALESCE(p -> 'SuggestedActions', '[]'::jsonb))                AS suggested_actions
FROM "Messages" m
CROSS JOIN LATERAL (SELECT COALESCE(m."AssistantPayloadJson"::jsonb, '{}'::jsonb) AS p) payload
WHERE m."ConversationId" = '9eb35ff9-0e76-4674-acad-06bb0c7d308a'
  AND m."Role" = 'Assistant'
ORDER BY m."CreatedAt";
