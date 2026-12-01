/** The trade fee of an amount, rounded up to whole rial as the API rounds it (Feature 174). */
export const tradeFee = (amount: number, rate: number) =>
  Math.ceil(Number((amount * rate).toFixed(6)));
