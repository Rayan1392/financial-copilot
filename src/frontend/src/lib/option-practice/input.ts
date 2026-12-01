/** Latin or Persian digits with or without separators; null for anything else. */
export function readWholeNumber(text: string): number | null {
  const latin = text
    .trim()
    .replace(/[۰-۹]/g, (digit) => String(digit.charCodeAt(0) - 0x06f0))
    .replace(/[٬,]/g, "");
  return /^\d{1,9}$/.test(latin) ? Number(latin) : null;
}
