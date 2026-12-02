import { useServerFn } from "@tanstack/react-start";
import { useState } from "react";
import {
  requestPracticeExercise,
  withdrawPracticeExercise,
  type PracticeExercise,
  type PracticePosition,
  type PracticeResult,
} from "@/lib/option-practice.functions";
import { PRACTICE_TEXT, failureText } from "@/lib/option-practice/wording";
import { usePracticeWrite } from "./practice-queries";
import { BUTTON, Notice, SECONDARY, Signed } from "./practice-ui";

/** Days before expiry from which the reminder to exercise or sell is shown. */
export const REMINDER_DAYS = 7;

/** The request to exercise, its withdrawal, the warning before a loss, and the reminder near expiry. */
export function Exercise({ position, soon }: { position: PracticePosition; soon: boolean }) {
  const request = useServerFn(requestPracticeExercise);
  const withdraw = useServerFn(withdrawPracticeExercise);
  const [loss, setLoss] = useState<number | null | undefined>(undefined);
  const { mutation, notice } = usePracticeWrite<
    { action: "request" | "withdraw"; acceptLoss: boolean },
    PracticeExercise
  >(
    async ({ action, acceptLoss }): Promise<PracticeResult<PracticeExercise>> => {
      if (action === "withdraw") return withdraw({ data: { positionId: position.id } });
      const result = await request({ data: { positionId: position.id, acceptLoss } });
      setLoss(
        !result.ok && result.code === "loss_not_accepted" ? (result.estimate ?? null) : undefined,
      );
      return result;
    },
    (value) => (value.exerciseRequested ? null : "درخواست اعمال پس گرفته شد."),
  );

  if (position.exerciseClosed)
    return (
      <p role="note">
        {position.exerciseRequested && `${PRACTICE_TEXT.exerciseRequested} `}
        {PRACTICE_TEXT.exerciseClosed}
      </p>
    );
  return (
    <div className="space-y-2">
      {position.exerciseRequested ? (
        <p role="note">{PRACTICE_TEXT.exerciseRequested}</p>
      ) : (
        soon && (
          <p role="note" className="rounded-lg border border-gold/50 px-3 py-2">
            {PRACTICE_TEXT.lapses}
          </p>
        )
      )}
      {loss !== undefined && !position.exerciseRequested ? (
        <div role="group" aria-label="نتیجهٔ برآوردی اعمال" className="space-y-2">
          <p role="alert">
            {loss === null ? (
              PRACTICE_TEXT.lossUnknown
            ) : (
              <>
                {failureText("loss_not_accepted")} نتیجهٔ برآوردی اعمال: <Signed amount={loss} />
              </>
            )}
          </p>
          <div className="flex flex-wrap gap-2">
            <button
              type="button"
              className={BUTTON}
              disabled={mutation.isPending}
              onClick={() => mutation.mutate({ action: "request", acceptLoss: true })}
            >
              با این حال ثبت شود
            </button>
            <button type="button" className={SECONDARY} onClick={() => setLoss(undefined)}>
              انصراف
            </button>
          </div>
          <Notice notice={mutation.isError ? notice : null} />
        </div>
      ) : (
        <>
          <button
            type="button"
            className={SECONDARY}
            disabled={mutation.isPending}
            onClick={() =>
              mutation.mutate({
                action: position.exerciseRequested ? "withdraw" : "request",
                acceptLoss: false,
              })
            }
          >
            {position.exerciseRequested ? "پس گرفتن درخواست اعمال" : "ثبت درخواست اعمال"}
          </button>
          <Notice notice={notice} />
        </>
      )}
    </div>
  );
}
