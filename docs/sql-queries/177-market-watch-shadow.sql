-- Feature 177: TSETMC market watch, shadow comparison and share count.
-- Read-only. Run against the production database; dates are Tehran market dates.

-- 1. Match rate per day (OQ-277: at least 99.5% of matched rows equal on three trading days).
SELECT "TradingDate",
       count(*)                                                        AS comparisons,
       sum("Matched")                                                  AS matched,
       sum("Equal")                                                    AS equal,
       sum("Different")                                                AS different,
       round(100.0 * sum("Equal") / nullif(sum("Matched"), 0), 3)      AS equal_percent,
       sum("MarketWatchNewer")                                         AS market_watch_newer,
       sum("WebServiceNewer")                                          AS web_service_newer,
       max("OnlyMarketWatch")                                          AS only_market_watch_max,
       max("OnlyWebService")                                           AS only_web_service_max,
       round(avg("ReadDurationMs"))                                    AS read_ms_avg,
       max("ReadDurationMs")                                           AS read_ms_max,
       max("RowsSkipped")                                              AS rows_skipped_max
FROM "MarketWatchShadowComparisons"
WHERE "ProviderDate" = "TradingDate"
GROUP BY "TradingDate"
ORDER BY "TradingDate" DESC;

-- 2. Date check: days on which the provider's date was not the day (expected on Thursday, Friday and holidays).
SELECT "TradingDate", "ProviderDate", "ComparedAt", "InstrumentsRead"
FROM "MarketWatchShadowComparisons"
WHERE "ProviderDate" IS DISTINCT FROM "TradingDate"
ORDER BY "ComparedAt" DESC;

-- 3. Order book and price band per day.
SELECT "TradingDate",
       sum("BookLevelsCompared")  AS book_levels,
       sum("BookLevelsDifferent") AS book_levels_different,
       round(100.0 * sum("BookLevelsDifferent") / nullif(sum("BookLevelsCompared"), 0), 3) AS book_different_percent,
       sum("BandsCompared")       AS bands,
       sum("BandsDifferent")      AS bands_different
FROM "MarketWatchShadowComparisons"
WHERE "ProviderDate" = "TradingDate"
GROUP BY "TradingDate"
ORDER BY "TradingDate" DESC;

-- 4. Differences by kind and field (from the samples; at most 20 per comparison).
SELECT c."TradingDate", s ->> 'Kind' AS kind, s ->> 'Field' AS field, count(*) AS samples
FROM "MarketWatchShadowComparisons" c
CROSS JOIN LATERAL jsonb_array_elements(c."SampleDifferences") s
GROUP BY c."TradingDate", s ->> 'Kind', s ->> 'Field'
ORDER BY c."TradingDate" DESC, samples DESC;

-- 5. Latest sample differences.
SELECT c."ComparedAt", s ->> 'Kind' AS kind, s ->> 'Symbol' AS symbol, s ->> 'Field' AS field,
       s ->> 'WebService' AS web_service, s ->> 'MarketWatch' AS market_watch
FROM "MarketWatchShadowComparisons" c
CROSS JOIN LATERAL jsonb_array_elements(c."SampleDifferences") s
ORDER BY c."ComparedAt" DESC
LIMIT 100;

-- 6. Share count coverage.
SELECT count(*)                       AS instruments,
       count("TotalShares")           AS with_share_count,
       min("TotalSharesObservedAt")   AS first_observed,
       max("TotalSharesObservedAt")   AS last_changed
FROM "TradingInstruments"
WHERE "IsActive";

-- 7. Share count of chosen symbols, to compare with the source's page (AC-10).
-- Symbols are stored as the source writes them, with Arabic ي and ك (فملي, not فملی). Inactive rows are old instruments.
SELECT "Symbol", "Name", "InstrumentCode", "TotalShares", "TotalSharesObservedAt"
FROM "TradingInstruments"
WHERE "IsActive" AND "Symbol" IN ('فولاد', 'خودرو', 'شستا', 'فملي', 'اهرم')
ORDER BY "Symbol";
