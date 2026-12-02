-- Feature 178, task 0.3: symbol catalog export used as a test fixture (public market data only).
-- Columns: symbol, company name, eligible (1 when the row is in the Noavaran eligible scope: no precedency right,
-- market in bourse / farabourse / base market). Run with: psql -At -F $'\t' -f symbol-catalog-export.sql
select coalesce("Ticker", "CompanySymbol", "TseSymbol") as symbol,
       replace(replace("Name", E'\t', ' '), E'\n', ' ') as name,
       case when "PrecedencyRight" = 0
             and "MarketId" in ('037c69ad-f519-419f-ae62-59003b6b2428',
                                'a3ccb30a-caed-4f26-a84a-ac0eb8c78c76',
                                '86c05022-632c-44cd-96c9-5c4f58c51ef5') then 1 else 0 end as eligible
from public."Companies"
where "ProviderName" = 'NoavaranCurrentApi'
  and coalesce("Ticker", "CompanySymbol", "TseSymbol") is not null
order by 1, 2;
