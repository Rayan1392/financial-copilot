/** The trade fee of an amount, rounded up to whole rial as the API rounds it (Feature 174). */
export const tradeFee = (amount: number, rate: number) =>
  Math.ceil(Number((amount * rate).toFixed(6)));

/** As the reserve of a buy: price × size × contracts and the trade fee, rounded up to whole rial. */
export function buyCost(contracts: number, price: number, contractSize: number, feeRate: number) {
  const paid = contracts * price * contractSize;
  return paid + tradeFee(paid, feeRate);
}

/** The least a sale brings when it is filled at its limit: price × size × contracts less the trade fee. */
export function sellProceeds(
  contracts: number,
  price: number,
  contractSize: number,
  feeRate: number,
) {
  const received = contracts * price * contractSize;
  return received - tradeFee(received, feeRate);
}
