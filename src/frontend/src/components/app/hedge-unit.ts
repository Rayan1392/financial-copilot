import { createContext, useContext } from "react";
import { unitText } from "@/lib/chat/option-hedge-insight";

/**
 * Change «hedge-answer-clarity» D4: the hedge answer's underlying class (`underlyingClass` of the payload), so every
 * part of the card, the charts included, says «واحد صندوق» for a fund and «سهم» for a share.
 */
export const HedgeUnitContext = createContext<string>("share");

export function useUnitText(): (text: string) => string {
  const underlyingClass = useContext(HedgeUnitContext);
  return (text) => unitText(text, underlyingClass);
}
