-- Feature 144 change «market-share-count-eps-basis»: coverage of the market share count.
-- Read only (SELECT). Run on the production database before turning QUARTERLY_MARKET_SHARE_BASIS_ENABLED on.
--
-- "Latest statement" here is the newest separate income statement by period end. The report itself also ranks
-- revisions and checks fiscal periods, so a few companies can differ from what this lists.
-- Share counts below are in thousand shares (the unit of item 153).

-- 1. How many report companies have a share count that can be attributed to them.
WITH report_companies AS (
    SELECT c."Id", c."CompanySymbol", c."InstrumentCode", upper(trim(coalesce(c."SymbolIsin", ''))) AS isin
    FROM "Companies" c
    WHERE c."ProviderName" = 'NoavaranCurrentApi'
      AND EXISTS (SELECT 1 FROM "FinancialStatements" s
                  WHERE s."ProviderName" = c."ProviderName" AND s."ExternalCompanyId" = c."ExternalCompanyId"
                    AND s."StatementType" = 'IncomeStatement')
),
matched AS (
    SELECT r."Id", count(DISTINCT i."TotalShares") AS distinct_counts
    FROM report_companies r
    LEFT JOIN "TradingInstruments" i
           ON r."InstrumentCode" ~ '^[0-9]{1,18}$'
          AND i."InstrumentCode" = r."InstrumentCode"::bigint
          AND (r.isin = '' OR trim(i."InstrumentIsin") = '' OR upper(trim(i."InstrumentIsin")) = r.isin)
          AND i."TotalShares" > 0
    GROUP BY r."Id"
)
SELECT count(*)                                        AS report_companies,
       count(*) FILTER (WHERE distinct_counts = 1)     AS with_share_count,
       count(*) FILTER (WHERE distinct_counts = 0)     AS without_share_count,
       count(*) FILTER (WHERE distinct_counts > 1)     AS ambiguous
FROM matched;

-- 2. Companies where the market count would change the report (larger, or the latest statement has no usable count),
--    and those where it is smaller (kept on the statement; a long list points at a lagging market value or a wrong match).
WITH report_companies AS (
    SELECT c."ExternalCompanyId", c."CompanySymbol", c."InstrumentCode",
           upper(trim(coalesce(c."SymbolIsin", ''))) AS isin
    FROM "Companies" c
    WHERE c."ProviderName" = 'NoavaranCurrentApi' AND c."InstrumentCode" ~ '^[0-9]{1,18}$'
),
market AS (
    SELECT r."ExternalCompanyId", r."CompanySymbol",
           floor(min(i."TotalShares") / 1000)  AS market_thousand,
           max(i."TotalSharesObservedAt")      AS first_seen_at
    FROM report_companies r
    JOIN "TradingInstruments" i
      ON i."InstrumentCode" = r."InstrumentCode"::bigint
     AND (r.isin = '' OR trim(i."InstrumentIsin") = '' OR upper(trim(i."InstrumentIsin")) = r.isin)
     AND i."TotalShares" > 0
    GROUP BY r."ExternalCompanyId", r."CompanySymbol"
    HAVING count(DISTINCT i."TotalShares") = 1
),
latest_statement AS (
    SELECT DISTINCT ON (s."ExternalCompanyId") s."ExternalCompanyId", s."Id", s."PeriodEnd"
    FROM "FinancialStatements" s
    WHERE s."ProviderName" = 'NoavaranCurrentApi' AND s."StatementType" = 'IncomeStatement'
      AND NOT s."IsComposing"
      AND s."PeriodType" IN ('ThreeMonths', 'SixMonths', 'NineMonths', 'TwelveMonths')
    ORDER BY s."ExternalCompanyId", s."PeriodEnd" DESC, s."LastSynchronizedAt" DESC
),
statement_shares AS (
    SELECT l."ExternalCompanyId", l."PeriodEnd", max(li."Value") AS statement_thousand
    FROM latest_statement l
    LEFT JOIN "FinancialStatementSourceItems" item
           ON item."ProviderName" = 'NoavaranCurrentApi' AND item."StatementType" = 'IncomeStatement'
          AND item."SourceItemId" = 153
    LEFT JOIN "FinancialStatementLineItems" li
           ON li."FinancialStatementId" = l."Id" AND li."SourceItemCatalogId" = item."Id"
    GROUP BY l."ExternalCompanyId", l."PeriodEnd"
)
SELECT CASE
           WHEN s.statement_thousand IS NULL OR s.statement_thousand <= 0 THEN '1 statement has no count'
           WHEN m.market_thousand > s.statement_thousand THEN '2 market is larger (applied)'
           ELSE '3 market is smaller (not applied)'
       END                                                          AS effect,
       m."CompanySymbol"                                            AS symbol,
       s."PeriodEnd"                                                AS latest_period_end,
       s.statement_thousand,
       m.market_thousand,
       round(m.market_thousand / nullif(s.statement_thousand, 0), 3) AS ratio,
       m.first_seen_at
FROM market m
JOIN statement_shares s ON s."ExternalCompanyId" = m."ExternalCompanyId"
WHERE s.statement_thousand IS NULL OR s.statement_thousand <= 0 OR m.market_thousand <> s.statement_thousand
ORDER BY effect, ratio DESC NULLS FIRST, symbol;
