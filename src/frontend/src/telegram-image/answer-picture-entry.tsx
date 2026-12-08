// Bundle entry for the API's headless Chromium (see answer-picture.tsx). The page sets
// `window.sapioAnswerPictureRequest`; the API reads the outcome by awaiting `window.sapioAnswerPictureDone` over the
// DevTools protocol (real time: a capture under --virtual-time-budget could be cut short). The outcome is also written
// into `#result` for a person debugging the page.
import "@/styles.css";
import { renderAnswerPicture, type AnswerPictureRequest } from "./answer-picture";

declare global {
  interface Window {
    sapioAnswerPictureRequest?: AnswerPictureRequest;
    /** «ok:data:image/png;base64,…» or «error:Code:message». */
    sapioAnswerPictureDone?: Promise<string>;
  }
}

async function run(): Promise<string> {
  let outcome: string;
  try {
    if (!window.sapioAnswerPictureRequest) throw new Error("The page has no request.");
    outcome = `ok:${await renderAnswerPicture(window.sapioAnswerPictureRequest)}`;
  } catch (error) {
    const code = (error as { code?: string })?.code ?? "RenderFailed";
    outcome = `error:${code}:${(error as Error)?.message ?? String(error)}`;
  }
  const output = document.getElementById("result");
  if (output) output.textContent = outcome;
  document.title = "done";
  return outcome;
}

window.sapioAnswerPictureDone = run();
