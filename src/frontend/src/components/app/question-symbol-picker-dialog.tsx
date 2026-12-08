import { HedgeQuestionForm } from "@/components/app/hedge-question-form";
import { QuestionSymbolPicker } from "@/components/app/question-symbol-picker";
import { Dialog, DialogContent, DialogDescription, DialogTitle } from "@/components/ui/dialog";
import { questionTitle, type CatalogQuestion } from "@/lib/chat/question-catalog";

/**
 * Desktop host of the symbol picker of a catalog question; the phone hosts the same picker in a bottom sheet. The
 * hedge question (slot «hedge», change 188 hedge-input-form) shows the hedge form instead.
 */
export function QuestionSymbolPickerDialog({
  question,
  slotToken,
  open,
  watchlistSymbols,
  onPick,
  onAsk,
  onClose,
  onCloseAutoFocus,
}: {
  /** The question being asked; it stays set while the dialog animates out. */
  question: CatalogQuestion | null;
  slotToken: string;
  open: boolean;
  watchlistSymbols: readonly string[];
  onPick: (symbol: string) => void;
  /** Sends a whole question built by the hedge form. */
  onAsk: (text: string) => void;
  onClose: () => void;
  /** Returns focus to the row that opened the dialog; the dialog has no trigger of its own. */
  onCloseAutoFocus: (event: Event) => void;
}) {
  return (
    <Dialog open={open} onOpenChange={(next) => !next && onClose()}>
      <DialogContent
        dir="rtl"
        className="max-w-md gap-3 px-2 pb-2 pt-5"
        onCloseAutoFocus={onCloseAutoFocus}
      >
        {/* The dialog's close button sits at the physical right, where a right-to-left title starts. */}
        <DialogTitle className="pl-4 pr-12 text-right text-base">
          {question ? questionTitle(question, slotToken) : ""}
        </DialogTitle>
        <DialogDescription className="sr-only">
          {question?.slot === "hedge"
            ? "نماد و مقدار داشته را بنویسید تا پرسش ارسال شود."
            : "نماد را جست‌وجو و انتخاب کنید تا پرسش ارسال شود."}
        </DialogDescription>
        {question?.slot === "hedge" ? (
          <HedgeQuestionForm key={question.id} onAsk={onAsk} />
        ) : (
          question && (
            <QuestionSymbolPicker
              key={question.id}
              question={question}
              slotToken={slotToken}
              watchlistSymbols={watchlistSymbols}
              onPick={onPick}
            />
          )
        )}
      </DialogContent>
    </Dialog>
  );
}
