import { useServerFn } from "@tanstack/react-start";
import { useId, useMemo, useState, type KeyboardEvent } from "react";
import { getPracticeQuote } from "@/lib/option-practice.functions";
import {
  SEARCH_MIN_LETTERS,
  sameSymbol,
  suggestUnderlyings,
  symbolKey,
} from "@/lib/option-practice/chain";
import { CHAIN_TEXT, failureText } from "@/lib/option-practice/wording";
import { INPUT, SECONDARY } from "./practice-ui";

/**
 * Change 174 underlying-search-plain-balance-words: one box for the underlying (WAI-ARIA combobox with a list). It shows
 * the chosen underlying; typing two letters or more suggests the listed underlyings (those with a listed option) by
 * symbol or company name. Enter on a full contract symbol opens its chain and its ticket (requirement 13 of the
 * broker-style terminal).
 */
export function UnderlyingSearch({
  symbols,
  names,
  underlying,
  onFound,
}: {
  symbols: readonly string[];
  names: Readonly<Record<string, string>>;
  underlying: string;
  onFound: (
    underlying: string,
    expiry: string | null,
    contract: { symbol: string; side: "call" | "put" } | null,
  ) => void;
}) {
  const quote = useServerFn(getPracticeQuote);
  const inputId = useId();
  const listId = useId();
  const hintId = useId();
  // Null while the box shows the chosen underlying; the typed text while the user searches.
  const [text, setText] = useState<string | null>(null);
  const [active, setActive] = useState(-1);
  const [busy, setBusy] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);

  const suggestions = useMemo(
    () => (text === null ? [] : suggestUnderlyings(text, symbols, names)),
    [text, symbols, names],
  );
  const searching = text !== null && symbolKey(text).length >= SEARCH_MIN_LETTERS;
  const open = searching && suggestions.length > 0;
  const optionId = (index: number) => `${listId}-${index}`;

  const finish = () => {
    setText(null);
    setActive(-1);
  };
  const pick = (symbol: string) => {
    finish();
    setProblem(null);
    onFound(symbol, null, null);
  };

  const lookUp = async (wanted: string) => {
    const listed = symbols.find((symbol) => sameSymbol(symbol, wanted));
    if (listed) {
      pick(listed);
      return;
    }
    if (wanted.length > 64) {
      setProblem(CHAIN_TEXT.searchMissing);
      return;
    }
    setBusy(true);
    try {
      const result = await quote({ data: { contract: wanted } });
      if (result.ok) {
        const found = result.value;
        finish();
        onFound(
          symbols.find((symbol) => sameSymbol(symbol, found.underlyingSymbol)) ??
            found.underlyingSymbol,
          found.expiry,
          { symbol: found.contractSymbol, side: found.side },
        );
      } else {
        setProblem(
          result.code === "unknown_contract" ? CHAIN_TEXT.searchMissing : failureText(result.code),
        );
      }
    } catch {
      setProblem(CHAIN_TEXT.loadFailed);
    } finally {
      setBusy(false);
    }
  };

  const search = () => {
    const wanted = (text ?? "").trim();
    if (wanted.length > 0 && !busy) void lookUp(wanted);
  };

  const onKeyDown = (event: KeyboardEvent<HTMLInputElement>) => {
    if (event.key === "ArrowDown" || event.key === "ArrowUp") {
      if (!open) return;
      event.preventDefault();
      const step = event.key === "ArrowDown" ? 1 : -1;
      setActive((current) => (current + step + suggestions.length) % suggestions.length);
    } else if (event.key === "Enter") {
      event.preventDefault();
      if (open && active >= 0 && active < suggestions.length) {
        pick(suggestions[active].symbol);
        return;
      }
      search();
    } else if (event.key === "Escape") {
      if (text === null) return;
      event.preventDefault();
      if (open) setActive(-1);
      finish();
      setProblem(null);
    }
  };

  return (
    <div className="flex min-w-0 flex-col gap-1">
      <label htmlFor={inputId}>{CHAIN_TEXT.underlying}</label>
      <div className="relative flex gap-2">
        <input
          id={inputId}
          role="combobox"
          aria-autocomplete="list"
          aria-expanded={open}
          aria-controls={listId}
          aria-activedescendant={open && active >= 0 ? optionId(active) : undefined}
          aria-describedby={hintId}
          aria-busy={busy}
          className={`${INPUT} sm:w-60`}
          value={text ?? underlying}
          placeholder={CHAIN_TEXT.searchHint}
          autoComplete="off"
          enterKeyHint="search"
          spellCheck={false}
          maxLength={80}
          onFocus={(event) => event.currentTarget.select()}
          onChange={(event) => {
            setText(event.target.value);
            setActive(-1);
            setProblem(null);
          }}
          onBlur={finish}
          onKeyDown={onKeyDown}
        />
        <button
          type="button"
          className={SECONDARY}
          disabled={busy || text === null || text.trim().length === 0}
          // Keeps the focus in the box, so its blur does not drop the typed text before the click.
          onMouseDown={(event) => event.preventDefault()}
          onClick={search}
        >
          {CHAIN_TEXT.searchGo}
        </button>
        <p id={hintId} className="sr-only">
          {CHAIN_TEXT.searchHint}
        </p>
        <ul
          id={listId}
          role="listbox"
          aria-label={CHAIN_TEXT.suggestions}
          hidden={!open}
          className="absolute inset-x-0 top-full z-30 mt-1 max-h-72 overflow-y-auto rounded-md border bg-popover p-1 text-popover-foreground shadow-md sm:w-80"
        >
          {suggestions.map((suggestion, index) => (
            <li
              key={suggestion.symbol}
              id={optionId(index)}
              role="option"
              aria-selected={index === active}
              className={`flex cursor-pointer flex-wrap items-baseline gap-x-2 rounded px-2 py-1.5 ${
                index === active ? "bg-accent text-accent-foreground" : "hover:bg-muted"
              }`}
              // Keeps the focus in the box, so its blur does not close the list before the choice.
              onMouseDown={(event) => event.preventDefault()}
              onClick={() => pick(suggestion.symbol)}
            >
              <span className="font-medium">{suggestion.symbol}</span>
              {suggestion.name && (
                <span className="text-xs text-muted-foreground">{suggestion.name}</span>
              )}
            </li>
          ))}
        </ul>
      </div>
      {searching && suggestions.length === 0 && !problem && (
        <p role="status" className="text-xs text-muted-foreground">
          {CHAIN_TEXT.noSuggestion}
        </p>
      )}
      {problem && (
        <p role="alert" className="text-xs text-destructive">
          {problem}
        </p>
      )}
    </div>
  );
}
