# Sapio — Option Trading and Settlement Fees

Feature 196 / S2 / Task 5.4 — `OptionFeeRates`, `SettlementTerms`

**Status: PendingOfficialVerification.** This document records rates reported in the preceding research, not an independently verified official tariff. Do not activate these values in production or mark Task 5.4 complete until the official tariff, effective dates and contract specifications are confirmed. Existing production behavior must remain unchanged pending approval.

## 1. Candidate fee schedule

All rates are decimal multipliers (0.00103 = 0.103%). All monetary calculations use IRR and decimal arithmetic.

| Fee | TSE | IFB | Basis / status |
|---|---:|---:|---|
| Buy option | 0.00103 | 0.00102 | Premium transaction value; IFB buy rate needs verification |
| Sell option | 0.00103 | 0.00103 | Premium transaction value |
| Physical exercise | 0.0005 | 0.0005 | Strike value; candidate rate and basis |
| Cash exercise | 0.0005 | 0.0005 | Strike value reported previously; exact rate and basis unverified |
| Physical stock transfer tax | 0.005 | 0.005 | Strike value, seller of underlying; verify applicable tax rules |
| ETF transfer tax | 0 | 0 | Candidate exemption; confirm asset classification and legal basis |
| Cash settlement transfer tax | 0 | 0 | No underlying transfer; verify applicable rules |

### Reported transaction fee components

| Component | TSE buy/sell | IFB buy | IFB sell |
|---|---:|---:|---:|
| Broker | 0.0008 | 0.0008 | 0.0008 |
| Exchange | 0.00008 | 0.00008 | 0.00008 |
| CSD | 0.00008 | 0.00008 | 0.00008 |
| Technology | 0.00004 | 0.00004 | 0.00004 |
| Regulator | 0.00003 | 0.00002 | 0.00003 |
| Total | 0.00103 | 0.00102 | 0.00103 |

Reported cap: IRR 200,000,000 per component per transaction. Unverified; do not enforce without confirmation of amount, scope and rounding rules. Do not apply a per-trade cap once to an aggregate of multiple executions.

## 2. Physical settlement: party-specific charges

| Position | Underlying action | Candidate exercise fee | Candidate stock transfer tax |
|---|---|---:|---:|
| Long Call | Receive shares, pay strike value | 0.0005 | 0 |
| Short Call | Deliver shares, receive strike value | 0.0005 | 0.005 |
| Long Put | Deliver shares, receive strike value | 0.0005 | 0.005 |
| Short Put | Receive shares, pay strike value | 0.0005 | 0 |

For ETFs, candidate transfer tax is zero for both parties. Determine asset type from instrument metadata, not symbol prefix. For cash settlement there is no underlying transfer. Default penalties are separate, contract-specific and must not be silently treated as zero.

## 3. Calculation contract

Variables: `P` premium per underlying unit, `K` strike per unit, `S` underlying settlement price, `M` actual contract size, `N` number of contracts. Use adjusted contract specifications, never hard-code M=1000.

```text
TradeValue = P * M * N
ExerciseValue = K * M * N
TradeFee = sum(confirmed component fees per actual execution)
PhysicalExerciseFee = ExerciseValue * confirmedPhysicalRate
PhysicalTransferTax = ExerciseValue * confirmedTransferTaxRate
CallIntrinsicValue = max(S - K, 0) * M * N
PutIntrinsicValue = max(K - S, 0) * M * N
LongEntryCost = TradeValue + TradeFee
LongCallPhysicalCashRequired = ExerciseValue + PhysicalExerciseFee + applicable charges
LongPutDeliveryQuantity = M * N
LongPutPhysicalNetProceeds = ExerciseValue - PhysicalExerciseFee - PhysicalTransferTax
```

Cash exercise fee basis must be explicitly configured and verified; do not reuse physical basis automatically. For closing a long position before expiry, use exit premium minus sell trade fee minus entry cost. For expiry P&L, subtract applicable settlement charges from payoff and entry cost; do not charge exercise fees for an unexercised expired position. For voluntary physical exercise of OTM/ATM contracts, model actual signed cash/share flows rather than clamped intrinsic payoff. Long put delivery requires available shares and applicable exercise expenses. Separate option-only max loss from risk after physical acquisition. Avoid double counting fees when reusing existing Feature 168/171 calculators.

## 4. Candidate configuration (not production-ready)

```json
{
  "OptionFeeRatesCandidate": {
    "VerificationStatus": "PendingOfficialVerification",
    "EffectiveFrom": null,
    "EffectiveTo": null,
    "TSE": { "BuyRate": 0.00103, "SellRate": 0.00103 },
    "IFB": { "BuyRate": 0.00102, "SellRate": 0.00103 },
    "PhysicalExerciseRate": 0.0005,
    "PhysicalExerciseBasis": "StrikeValue",
    "CashExerciseRate": 0.0005,
    "CashExerciseBasis": null,
    "StockPhysicalTransferTaxRate": 0.005,
    "EtfPhysicalTransferTaxRate": 0,
    "CashTransferTaxRate": 0,
    "ReportedComponentCapIrr": 200000000,
    "RoundingRule": null,
    "DefaultPenalty": null,
    "OfficialSourceUrl": null
  }
}
```

This is illustrative schema, not a mandated replacement of existing configuration. Inspect repository contracts first. Store source, market, instrument type, position/transaction side, settlement type, effective dates and verification status. Null means unknown, not zero.

## 5. Regulatory evidence from owner-provided instruction

Source: دستورالعمل معاملات قرارداد اختیار معامله در بورس اوراق بهادار تهران و فرابورس ایران، مصوب ۱۳۹۷/۰۲/۲۶ (provided text; current amendments not verified).

- Article 2 and note 1: contract specifications include fees; fees are determined by the regulator.
- Article 13: trading and exercise fees exist; exercise fees are charged to all open-position holders whose contracts settle in cash or physically.
- Article 18: broker checks transaction costs plus trade value or required margin, as applicable.
- Articles 10, 36–38: exercise requires a holder request in the applicable window; ordinary cash exercise is for ITM contracts; cash settlement agreement does not guarantee settlement; physical long call requires strike value plus exercise costs, long put requires deliverable underlying plus exercise costs. Physical exercise of OTM/ATM positions may be requested under Article 38 note 5.
- Articles 40–42: allocation, settlement, default and halted-underlying special cases; default-related cash settlement is distinct from ordinary consensual cash settlement.
- Articles 6 and 41: default losses/penalties depend on contract specifications.
- The supplied regulation does not state the numerical tariff rates or cap amounts above.

## 6. Previously reported research leads

These links were supplied in the previous answer. Their availability and contents are not independently reverified in this file-generation turn; do not treat them as official evidence.

- https://zharfban.com/tools/options/fees/
- https://bourseeye.com/options/exercise
- https://www.scribd.com/document/1004556309/

Obtain the official SEO/TSE/IFB tariff and relevant contract settlement notices before approving the schedule. Resolve the 0.001 vs 0.00103 discrepancy with the existing Feature 168 configuration, the reported IFB buy/sell difference, the cash exercise basis, ETF exemption, caps and rounding. Record actual source URLs, dates and applicability.

## 7. Implementation and acceptance tests

- Reuse existing fee policy and calculators; centralize rate selection and prevent divergent formulas across selection, scenario, hedge and covered call.
- Do not change production fee rates, enable unverified settlement results or bypass owner approval. If required terms are missing, mark acquisition sizing non-executable and name the missing terms.
- Validate both markets, buy/sell, all four positions, stock/ETF, physical/cash/no exercise, mixed contract sizes, caps per execution and rounding after official verification.
- Independent hand-calculated synthetic fixture (candidate rates only, no cap/rounding impact): P=2000 IRR, K=10000 IRR, M=1000, N=10. Trade value=20,000,000; exercise value=100,000,000; TSE entry fee=20,600; IFB buy fee=20,400; physical exercise fee=50,000; physical stock seller tax=500,000; Long Call physical exercise cash=100,050,000; Long Put physical net proceeds=99,450,000. These expected values are arithmetic examples, not evidence that the rates are legally current.
- Add independent break-even and P&L goldens after fee basis verification, including entry and exit, exercise cash, and tax on the correct party.
- Task 5.4 remains pending until official values, basis, dates and owner approval are recorded. No production release without staging approval.
