import { CaretDown, CircleNotch } from "@phosphor-icons/react";
import type { ScreenPaging } from "@/components/app/use-screen-paging";
import { nextPageRows, SCREEN_PAGE_FAILURE_FA } from "@/lib/chat/screen-paging";
import { toPersianDigits } from "@/lib/format/persian";

/*
 * Feature 210: «X نماد بعدی (۲ اعتبار)» under a filter answer. Each tap opens the next ten saved rows of the same answer
 * and appends them to the same card: no new message, no model call, no new run. A failed or refused page appends
 * nothing and says why; the key of a retried tap is the same, so a retry is charged once.
 */

export function ScreenPager({ paging }: { paging: ScreenPaging<unknown> }) {
  const { page, pending, failure, openNext } = paging;
  if (!page) return null;
  const more = nextPageRows(page);
  return (
    <div className="space-y-1.5" data-testid="screen-pager">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <span className="font-fanum">
          {toPersianDigits(1)}–{toPersianDigits(page.rowsShown)} از{" "}
          {toPersianDigits(page.totalMatches)} نماد
        </span>
        {page.hasMore && !page.expired && openNext && (
          <button
            type="button"
            onClick={openNext}
            disabled={pending}
            aria-busy={pending}
            className="inline-flex items-center gap-1.5 rounded-full bg-emerald-soft px-3 py-1 text-xs font-medium text-emerald ring-1 ring-emerald/20 transition hover:bg-emerald/15 disabled:cursor-wait disabled:opacity-70"
          >
            {pending ? (
              <CircleNotch className="size-3.5 animate-spin" aria-hidden />
            ) : (
              <CaretDown weight="bold" className="size-3.5" aria-hidden />
            )}
            <span className="font-fanum">
              {/* Not «·»: beside a digit it reads as the Persian zero «۰». */}
              {toPersianDigits(more)} نماد بعدی ({toPersianDigits(page.creditsPerPage)} اعتبار)
            </span>
          </button>
        )}
      </div>
      {page.hasMore && page.storedRows < page.totalMatches && !page.expired && (
        <p className="font-fanum">
          {toPersianDigits(page.storedRows)} نماد اول این فیلتر برای صفحه‌های بعدی نگه داشته شده
          است.
        </p>
      )}
      {!page.hasMore && page.storedRows < page.totalMatches && (
        <p className="font-fanum">
          {toPersianDigits(page.storedRows)} نماد اول نشان داده شد؛ برای بقیه، فیلتر را دقیق‌تر
          بپرسید.
        </p>
      )}
      {(failure || page.expired) && (
        <p role="status" className="text-amber-600 dark:text-amber-400">
          {SCREEN_PAGE_FAILURE_FA[failure ?? "expired"]}
        </p>
      )}
    </div>
  );
}
