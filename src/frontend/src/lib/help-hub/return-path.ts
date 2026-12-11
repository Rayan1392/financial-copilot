/** BUG-146: where «بازگشت به ساپیو» on a guide or support page goes when there is no in-app page to go back to. */
export function guideBackFallback(source: "mobile" | "desktop" | undefined): string {
  return source === "mobile" ? "/m/account" : source === "desktop" ? "/chat" : "/";
}
