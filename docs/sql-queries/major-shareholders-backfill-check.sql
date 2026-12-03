-- Major shareholders history backfill: the two owner checks after a backfill (read-only, PostgreSQL).
--
-- Purpose: AC-12 and AC-13 of specs/181-tsetmc-major-shareholders/changes/history-backfill.
--
-- A backfilled snapshot has a "ProviderDate" (TSETMC's own date of the list); its "ObservedOn" is the list date before
-- it, the session whose trades the list follows. A daily snapshot has no "ProviderDate"; its "ObservedOn" is the day
-- it was read.

-- 1) AC-12: the stored chain of one symbol, newest first. Compare three days with the «سهامداران» tab of the symbol on
--    TSETMC's site: the list shown there for "ProviderDate" must be the holders below. Edit the symbol.
SELECT s."ObservedOn"                                   AS after_session,
       s."ProviderDate"                                 AS provider_date,
       CASE WHEN s."ProviderDate" IS NULL THEN 'daily' ELSE 'backfill' END AS origin,
       s."HolderCount",
       s."TotalPercent",
       h."HolderName",
       h."NumberOfShares",
       h."Percent"
FROM "MajorShareholderSnapshots" s
JOIN "MajorShareholderHoldings" h ON h."SnapshotId" = s."Id"
WHERE s."InstrumentCode" = (
    SELECT i."InstrumentCode"
    FROM "TradingInstruments" i
    WHERE i."Symbol" = 'فولاد' AND i."IsActive" AND i."InstrumentIsin" LIKE 'IRO%'
    ORDER BY i."LastSynchronizedAt" DESC
    LIMIT 1)
ORDER BY s."ObservedOn" DESC, h."NumberOfShares" DESC;

-- 2) AC-13: neighbouring snapshots of a share that hold the same list. The storage rule keeps a list only when it
--    differs from the one before it, so this must return no row, also where the backfilled chain meets the first
--    daily snapshot.
SELECT pair."InstrumentCode",
       (SELECT min(i."Symbol") FROM "TradingInstruments" i WHERE i."InstrumentCode" = pair."InstrumentCode") AS symbol,
       pair.previous_day,
       pair."ObservedOn",
       pair."ProviderDate"
FROM (
    SELECT s."InstrumentCode",
           s."ObservedOn",
           s."ProviderDate",
           s."Fingerprint",
           lag(s."Fingerprint") OVER chain AS previous_fingerprint,
           lag(s."ObservedOn") OVER chain  AS previous_day
    FROM "MajorShareholderSnapshots" s
    WINDOW chain AS (PARTITION BY s."InstrumentCode" ORDER BY s."ObservedOn")
) pair
WHERE pair."Fingerprint" = pair.previous_fingerprint
ORDER BY symbol, pair."ObservedOn";

-- 3) What the last backfill did.
SELECT r."Status", r."BackfillFrom", r."InstrumentCode", r."Planned", r."Processed", r."Changed", r."Unchanged", r."Empty",
       r."Failed", r."Refused", r."SnapshotsStored", r."Attempts", r."RequestedAt", r."StartedAt", r."CompletedAt", r."LastError"
FROM "MajorShareholderSyncRuns" r
WHERE r."Scope" = 'Backfill'
ORDER BY r."RequestedAt" DESC
LIMIT 5;
