/**
 * Feature 215 C1: TypeScript port of the C# technical engine primitives
 * (`Domain/Financial/MarketPrices/Technical/Engine/Ta.cs`, Pine semantics).
 *
 * A series is an array of numbers or null; null means "no value" (warm-up, a gap, an undefined ratio). Every function is
 * pure and returns a new array of the same length. The golden parity test holds these to the C# engine at 1e-6.
 */
export type Value = number | null;
export type Series = Value[];

function check(length: number) {
  if (!Number.isInteger(length) || length < 1)
    throw new RangeError(`length must be a positive integer, got ${length}`);
}

export function of(values: readonly number[]): Series {
  return values.slice();
}

export function sma(source: readonly Value[], length: number): Series {
  check(length);
  const result: Series = new Array(source.length).fill(null);
  for (let index = length - 1; index < source.length; index++) {
    let sum = 0;
    let complete = true;
    for (let offset = 0; offset < length; offset++) {
      const value = source[index - offset];
      if (value === null) {
        complete = false;
        break;
      }
      sum += value;
    }
    if (complete) result[index] = sum / length;
  }
  return result;
}

/** EMA/RMA seeded with the SMA of the first `length` consecutive values; a null input restarts the seed. */
function smoothed(source: readonly Value[], length: number, alpha: number): Series {
  check(length);
  const result: Series = new Array(source.length).fill(null);
  let previous: number | null = null;
  let seedSum = 0;
  let seedCount = 0;
  for (let index = 0; index < source.length; index++) {
    const value = source[index];
    if (value === null) {
      previous = null;
      seedSum = 0;
      seedCount = 0;
      continue;
    }
    if (previous !== null) {
      previous = alpha * value + (1 - alpha) * previous;
      result[index] = previous;
      continue;
    }
    seedSum += value;
    seedCount++;
    if (seedCount === length) {
      previous = seedSum / length;
      result[index] = previous;
    }
  }
  return result;
}

export const ema = (source: readonly Value[], length: number) =>
  smoothed(source, length, 2 / (length + 1));

/** Wilder's moving average (Pine `ta.rma`). */
export const rma = (source: readonly Value[], length: number) =>
  smoothed(source, length, 1 / length);

export function wma(source: readonly Value[], length: number): Series {
  check(length);
  const result: Series = new Array(source.length).fill(null);
  const norm = (length * (length + 1)) / 2;
  for (let index = length - 1; index < source.length; index++) {
    let sum = 0;
    let complete = true;
    for (let offset = 0; offset < length; offset++) {
      const value = source[index - offset];
      if (value === null) {
        complete = false;
        break;
      }
      sum += value * (length - offset);
    }
    if (complete) result[index] = sum / norm;
  }
  return result;
}

/** Hull MA: WMA(2·WMA(n/2) − WMA(n), floor(√n)). */
export function hma(source: readonly Value[], length: number): Series {
  if (length < 2) throw new RangeError("Hull MA needs a length of at least 2");
  const diff = combine(
    wma(source, Math.floor(length / 2)),
    wma(source, length),
    (a, b) => 2 * a - b,
  );
  return wma(diff, Math.floor(Math.sqrt(length)));
}

/** Volume-weighted MA: SMA(close·volume) / SMA(volume); null where the volume sum is 0. */
export function vwma(source: readonly Value[], volume: readonly Value[], length: number): Series {
  const weighted = sma(
    combine(source, volume, (price, size) => price * size),
    length,
  );
  const sizes = sma(volume, length);
  return combineOrNull(weighted, sizes, (a, b) => (b === 0 ? null : a / b));
}

/** Population standard deviation (Pine `ta.stdev`, biased). */
export function stdev(source: readonly Value[], length: number): Series {
  const mean = sma(source, length);
  const result: Series = new Array(source.length).fill(null);
  for (let index = length - 1; index < source.length; index++) {
    const average = mean[index];
    if (average === null) continue;
    let sum = 0;
    for (let offset = 0; offset < length; offset++) {
      const delta = (source[index - offset] as number) - average;
      sum += delta * delta;
    }
    result[index] = Math.sqrt(sum / length);
  }
  return result;
}

/** Mean absolute deviation from the SMA (Pine `ta.dev`). */
export function dev(source: readonly Value[], length: number): Series {
  const mean = sma(source, length);
  const result: Series = new Array(source.length).fill(null);
  for (let index = length - 1; index < source.length; index++) {
    const average = mean[index];
    if (average === null) continue;
    let sum = 0;
    for (let offset = 0; offset < length; offset++)
      sum += Math.abs((source[index - offset] as number) - average);
    result[index] = sum / length;
  }
  return result;
}

function extreme(
  source: readonly Value[],
  length: number,
  pick: (a: number, b: number) => number,
): Series {
  check(length);
  const result: Series = new Array(source.length).fill(null);
  for (let index = length - 1; index < source.length; index++) {
    let best: number | null = null;
    let complete = true;
    for (let offset = 0; offset < length; offset++) {
      const value = source[index - offset];
      if (value === null) {
        complete = false;
        break;
      }
      best = best === null ? value : pick(best, value);
    }
    if (complete) result[index] = best;
  }
  return result;
}

export const highest = (source: readonly Value[], length: number) =>
  extreme(source, length, Math.max);
export const lowest = (source: readonly Value[], length: number) =>
  extreme(source, length, Math.min);

/** `source[i] − source[i − bars]`. */
export function change(source: readonly Value[], bars = 1): Series {
  const result: Series = new Array(source.length).fill(null);
  for (let index = bars; index < source.length; index++) {
    const now = source[index];
    const then = source[index - bars];
    if (now !== null && then !== null) result[index] = now - then;
  }
  return result;
}

/** Stochastic raw %K: 100·(source − lowest low)/(highest high − lowest low); a flat window stays null. */
export function stoch(
  source: readonly Value[],
  high: readonly Value[],
  low: readonly Value[],
  length: number,
): Series {
  const top = highest(high, length);
  const bottom = lowest(low, length);
  const result: Series = new Array(source.length).fill(null);
  for (let index = 0; index < source.length; index++) {
    const value = source[index];
    const a = top[index];
    const b = bottom[index];
    if (value === null || a === null || b === null || a - b === 0) continue;
    result[index] = (100 * (value - b)) / (a - b);
  }
  return result;
}

export function rsi(source: readonly Value[], length: number): Series {
  const delta = change(source);
  const up = rma(
    delta.map((value) => (value === null ? null : Math.max(value, 0))),
    length,
  );
  const down = rma(
    delta.map((value) => (value === null ? null : Math.max(-value, 0))),
    length,
  );
  return combine(up, down, (gain, loss) =>
    loss === 0 ? 100 : gain === 0 ? 0 : 100 - 100 / (1 + gain / loss),
  );
}

/** True range; the first bar uses high − low. */
export function trueRange(
  high: readonly number[],
  low: readonly number[],
  close: readonly number[],
): Series {
  return close.map((_, index) => {
    const range = high[index] - low[index];
    return index === 0
      ? range
      : Math.max(
          range,
          Math.abs(high[index] - close[index - 1]),
          Math.abs(low[index] - close[index - 1]),
        );
  });
}

export function combine(
  left: readonly Value[],
  right: readonly Value[],
  fn: (a: number, b: number) => number,
): Series {
  return left.map((a, index) => {
    const b = right[index];
    return a === null || b === null ? null : fn(a, b);
  });
}

export function combineOrNull(
  left: readonly Value[],
  right: readonly Value[],
  fn: (a: number, b: number) => number | null,
): Series {
  return left.map((a, index) => {
    const b = right[index];
    return a === null || b === null ? null : fn(a, b);
  });
}

export function map(source: readonly Value[], fn: (value: number) => number): Series {
  return source.map((value) => (value === null ? null : fn(value)));
}
