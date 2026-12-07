-- Feature 188 representative benchmark: every underlying's unexpired puts with ask levels (market data only).
WITH spot AS (
  SELECT DISTINCT ON (q."TradingInstrumentId") q."TradingInstrumentId", q."LatestPrice"
  FROM "LatestMarketQuotes" q ORDER BY q."TradingInstrumentId", q."AsOf" DESC),
puts AS (
  SELECT c."UnderlyingInstrumentId" AS u, c."ExpiryDate" AS expiry, json_build_object(
           'symbol', i."Symbol", 'strikeRial', c."StrikePrice"::bigint, 'contractSize', c."ContractSize",
           'openInterest', COALESCE(c."OpenInterest", 0),
           'asks', COALESCE((SELECT json_agg(json_build_object('priceRial', l."AskPrice"::bigint, 'contracts', l."AskVolume") ORDER BY l."Level")
                             FROM "OptionOrderBookLevels" l
                             WHERE l."TradingInstrumentId" = c."TradingInstrumentId" AND l."AskPrice" > 0 AND l."AskVolume" > 0), '[]'::json)) AS put
  FROM "OptionContracts" c JOIN "TradingInstruments" i ON i."Id" = c."TradingInstrumentId"
  WHERE c."Side" = 'Put' AND c."ExpiryDate" >= CURRENT_DATE),
expiries AS (
  SELECT u, json_build_object('expiry', expiry, 'daysToExpiry', expiry - CURRENT_DATE, 'puts', json_agg(put)) AS e
  FROM puts GROUP BY u, expiry)
SELECT json_build_object('underlyings', json_agg(json_build_object(
         'symbol', i."Symbol", 'priceRial', s."LatestPrice"::bigint, 'expiries', x.es)))
FROM (SELECT u, json_agg(e) AS es FROM expiries GROUP BY u) x
JOIN "TradingInstruments" i ON i."Id" = x.u JOIN spot s ON s."TradingInstrumentId" = x.u;
