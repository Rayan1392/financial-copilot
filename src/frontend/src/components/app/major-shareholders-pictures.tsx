import { MajorShareholdersCard } from "@/components/app/major-shareholders-card";
import { MajorShareholdersPoster } from "@/components/app/major-shareholders-poster";
import { majorShareholdersImageFileName } from "@/lib/chat/answer-image";
import {
  POSTER_SIZE,
  changeSetOf,
  type MajorShareholdersCard as MajorShareholdersCardData,
  type MajorShareholdersWindow,
} from "@/lib/chat/major-shareholders";
import type { AnswerImageFormat } from "@/lib/chat/use-answer-image";

/** Width of the two pictures that show the card itself: the phone layout, as for the fund cards. */
const CARD_PICTURE_WIDTH = 560;

export const NO_CHANGE_FOR_PICTURE = "تغییری برای تصویر نیست";

/**
 * Feature 182 requirement 19: the four pictures of a major shareholders answer, for the period on screen. The changes
 * come first, so they are the picture a tap without a choice would send; without a change in that period the three
 * change pictures are offered disabled with the reason.
 */
export function majorShareholdersPictures(
  card: MajorShareholdersCardData,
  window: MajorShareholdersWindow,
): AnswerImageFormat[] {
  const set = changeSetOf(card, window);
  const noChange = !set || set.items.length === 0 ? NO_CHANGE_FOR_PICTURE : undefined;
  // Another period is another picture.
  const variant = set?.window ?? "none";
  const fileName = (kind: Parameters<typeof majorShareholdersImageFileName>[2]) =>
    majorShareholdersImageFileName(card.symbol, card.asOf.jalali, kind);
  const poster = (format: "post" | "story") =>
    set ? <MajorShareholdersPoster data={card} set={set} format={format} /> : null;
  return [
    {
      id: "changes",
      label: "فقط تغییرها",
      hint: "خلاصه و فهرست تغییرها",
      disabledReason: noChange,
      source: {
        content: <MajorShareholdersCard data={card} view="changes" window={window} />,
        width: CARD_PICTURE_WIDTH,
        fileName: fileName("changes"),
        variant,
      },
    },
    {
      id: "card",
      label: "کل کارت",
      hint: "خلاصه و فهرست کامل سهامداران",
      source: {
        content: <MajorShareholdersCard data={card} view="list" window={window} />,
        width: CARD_PICTURE_WIDTH,
        fileName: fileName("card"),
        variant,
      },
    },
    {
      id: "post",
      label: "پست اینستاگرام",
      hint: "۴:۵ · ۱۰۸۰ × ۱۳۵۰ · فقط تغییرها",
      disabledReason: noChange,
      source: { content: poster("post"), ...POSTER_SIZE.post, fileName: fileName("post"), variant },
    },
    {
      id: "story",
      label: "استوری اینستاگرام",
      hint: "۹:۱۶ · ۱۰۸۰ × ۱۹۲۰ · فقط تغییرها",
      disabledReason: noChange,
      source: {
        content: poster("story"),
        ...POSTER_SIZE.story,
        fileName: fileName("story"),
        variant,
      },
    },
  ];
}
