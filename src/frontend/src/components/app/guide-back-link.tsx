import { useRouter } from "@tanstack/react-router";
import { ArrowRight } from "lucide-react";
import type { MouseEvent, ReactNode } from "react";
import { SapioMark } from "@/components/app/sapio-mark";

const isPlainClick = (event: MouseEvent<HTMLAnchorElement>) =>
  event.button === 0 && !event.metaKey && !event.ctrlKey && !event.shiftKey && !event.altKey;

/**
 * BUG-146: the «بازگشت به ساپیو» control of the public guide and support pages. A plain click goes one step back
 * when the reader came from inside Sapio, so the phone account page's own back button (which also goes back) cannot
 * bounce between the two pages; otherwise it replaces the guide with `fallback`. The `href` stays a real address for
 * crawlers, new tabs and modified clicks.
 */
export function GuideBackLink({
  fallback,
  children = "بازگشت به ساپیو",
}: {
  fallback: string;
  children?: ReactNode;
}) {
  const router = useRouter();
  const back = (event: MouseEvent<HTMLAnchorElement>) => {
    if (!isPlainClick(event)) return;
    event.preventDefault();
    if (router.history.canGoBack()) router.history.back();
    else void router.navigate({ href: fallback, replace: true });
  };
  return (
    <a
      href={fallback}
      onClick={back}
      className="flex min-h-11 items-center gap-2 rounded-xl text-sm font-semibold focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
    >
      <ArrowRight className="size-4" aria-hidden="true" />
      <SapioMark className="size-8 text-emerald" />
      {children}
    </a>
  );
}
