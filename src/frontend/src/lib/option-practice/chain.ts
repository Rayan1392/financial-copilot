// Change 174 broker-style-terminal: what the chain of the practice page decides without rendering.

/** Device-only memory of the page (OQ-270). An unavailable or broken storage is the same as an empty one. */
export const practiceDevice = {
  read(name: string): string | null {
    try {
      return globalThis.localStorage?.getItem(`option-practice:${name}`) ?? null;
    } catch {
      return null;
    }
  },
  write(name: string, value: string) {
    try {
      globalThis.localStorage?.setItem(`option-practice:${name}`, value);
    } catch {
      // Private mode or a full storage: the choice is simply not remembered.
    }
  },
};

/** Stored symbols use Arabic letter forms; people type Persian ones. */
export function sameSymbol(left: string, right: string) {
  const plain = (text: string) =>
    text
      .replace(/ي/g, "ی")
      .replace(/ك/g, "ک")
      .replace(/\s|‌|‍|‏/g, "");
  return plain(left) === plain(right);
}

/** OQ-270: the device's last choice, else an open position's underlying, else the suggested one, else the first. */
export function defaultUnderlying(
  symbols: readonly string[],
  held: readonly string[],
  suggested: string | null,
): string | null {
  const find = (wanted: string | null) =>
    wanted === null ? undefined : symbols.find((symbol) => sameSymbol(symbol, wanted));
  return (
    find(practiceDevice.read("underlying")) ??
    held.map(find).find((symbol) => symbol !== undefined) ??
    find(suggested) ??
    symbols[0] ??
    null
  );
}
