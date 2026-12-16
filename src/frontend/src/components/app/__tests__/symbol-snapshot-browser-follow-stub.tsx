// The real button needs the app's server runtime, which the browser fixture does not have.
// Feature 210: the icon variant keeps the real button's 28 px box so layout checks measure the same size.
export function FollowSymbolButton({
  symbol,
  icon,
  followed,
}: {
  symbol?: string;
  icon?: boolean;
  followed?: boolean;
}) {
  if (icon) {
    return (
      <button
        type="button"
        aria-label={`دنبال کردن ${symbol ?? ""}`}
        className={`grid size-7 shrink-0 place-items-center rounded-lg text-xs ring-1 ring-hairline ${followed ? "bg-emerald-soft text-emerald" : "text-muted-foreground"}`}
      >
        {followed ? "✓" : "◎"}
      </button>
    );
  }
  return <button type="button">دنبال کردن {symbol}</button>;
}
