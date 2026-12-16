import { chargeAnswerPicture, type AnswerPictureCharge } from "@/lib/chat.functions";

/**
 * Owner 2026-12-16 (card «هر بار ۱ اعتبار»): every web answer picture (copy or share of an answer picture, the chart
 * «دانلود تصویر») costs one credit, also when the same picture was made before. Each tap has its own key, so only a
 * retry of the same tap (a network retry, or the second tap the browser asks for after refusing a slow share) is
 * charged once.
 */
export const PICTURE_CREDIT_HINT = "۱ اعتبار";

export const PICTURE_NO_CREDIT_FA = "اعتبار کافی برای ساخت تصویر نیست";

/** Thrown when the picture was not paid for; `insufficientCredit` says whether the balance was the reason. */
export class PictureChargeError extends Error {
  constructor(readonly insufficientCredit: boolean) {
    super(
      insufficientCredit
        ? "Insufficient credit for the picture."
        : "The picture could not be charged.",
    );
    this.name = "PictureChargeError";
  }
}

type Charger = (key: string) => Promise<AnswerPictureCharge>;

const defaultCharger: Charger = (pictureKey) => chargeAnswerPicture({ data: { pictureKey } });

/** A new key for one tap on a picture action: `<what>:<tap id>`, at most 200 characters. */
export function pictureTapKey(what: string): string {
  const tap = `${Date.now().toString(36)}${Math.random().toString(36).slice(2, 10)}`;
  return `${what.slice(0, 180)}:${tap}`;
}

/** Pays one credit for the tap `key`; throws {@link PictureChargeError} when it was not paid. */
export async function payForPicture(key: string, charger: Charger = defaultCharger): Promise<void> {
  const outcome = await charger(key.slice(0, 200));
  if (!outcome.ok) throw new PictureChargeError(outcome.insufficientCredit);
}

/** The picture once it is paid for: drawing and charging run together, the picture is released only when paid. */
export async function paidPicture<T>(
  key: string,
  picture: Promise<T>,
  charger?: Charger,
): Promise<T> {
  const [, result] = await Promise.all([payForPicture(key, charger), picture]);
  return result;
}
