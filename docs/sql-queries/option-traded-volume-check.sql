-- Option traded volume: the stored figure behind the comparison card's «حجم معاملات» (read-only, PostgreSQL).
--
-- Purpose: AC-09 of specs/168-option-comparison-answers/changes/option-volume-columns. Compare each row with the traded
-- volume the source's site shows for the same contract and day, best after the close. A difference is a defect in the
-- stored data or in the rule, so report it as it is.
--
-- The rule is the one of EfCoreOptionChainReader.TradedVolumesAsync: the daily row of the underlying's session when there
-- is one, else the newest intraday row of that session. Twenty contracts of the two underlyings below; edit the list.

WITH underlying AS (
    SELECT DISTINCT ON (i."Id") i."Id", i."Symbol", q."TradingDate" AS session
    FROM "TradingInstruments" i
    JOIN "LatestMarketQuotes" q ON q."TradingInstrumentId" = i."Id"
    WHERE i."Symbol" IN ('وبملت', 'اهرم')
    ORDER BY i."Id", q."AsOf" DESC
),
contract AS (
    SELECT u."Symbol" AS underlying, u.session, i."Id", i."Symbol" AS symbol, i."InstrumentCode",
           row_number() OVER (PARTITION BY u."Id" ORDER BY o."OpenInterest" DESC, i."Symbol") AS place
    FROM underlying u
    JOIN "OptionContracts" o ON o."UnderlyingInstrumentId" = u."Id" AND o."ExpiryDate" >= u.session
    JOIN "TradingInstruments" i ON i."Id" = o."TradingInstrumentId"
)
SELECT c.underlying, c.session, c.symbol, c."InstrumentCode",
       COALESCE(daily."Volume", intraday."Volume") AS stored_volume,
       daily."Volume" AS daily_volume,
       intraday."Volume" AS newest_intraday_volume,
       intraday."TradingTime" AS intraday_trade_time,
       intraday."ReceivedAt" AT TIME ZONE 'Asia/Tehran' AS intraday_received_tehran
FROM contract c
LEFT JOIN LATERAL (
    SELECT d."Volume" FROM "DailyInstrumentTrades" d
    WHERE d."TradingInstrumentId" = c."Id" AND d."TradingDate" = c.session
    ORDER BY d."SourceInsertedAt" DESC LIMIT 1
) daily ON true
LEFT JOIN LATERAL (
    SELECT s."Volume", s."TradingTime", s."ReceivedAt" FROM "IntradayTradeSnapshots" s
    WHERE s."TradingInstrumentId" = c."Id" AND s."ReceivedAt" >= c.session::timestamp AT TIME ZONE 'Asia/Tehran'
      AND s."TradingDate" = c.session
    ORDER BY s."ReceivedAt" DESC, s."TradingTime" DESC LIMIT 1
) intraday ON true
WHERE c.place <= 10
ORDER BY c.underlying, c.place;
