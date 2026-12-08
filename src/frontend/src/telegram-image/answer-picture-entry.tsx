// Bundle entry for the API's headless Chromium (see answer-picture.tsx). The page sets
// `window.sapioAnswerPictureRequest` and reads the result from `#result` (dump-DOM), like the statement entry.
import "@/styles.css";
import { renderAnswerPicture, type AnswerPictureRequest } from "./answer-picture";

declare global {
  interface Window {
    sapioAnswerPictureRequest?: AnswerPictureRequest;
  }
}

async function run() {
  const output = document.getElementById("result");
  if (!output || !window.sapioAnswerPictureRequest) return;
  try {
    output.textContent = `ok:${await renderAnswerPicture(window.sapioAnswerPictureRequest)}`;
  } catch (error) {
    const code = (error as { code?: string })?.code ?? "RenderFailed";
    output.textContent = `error:${code}:${(error as Error)?.message ?? String(error)}`;
  }
  document.title = "done";
}

void run();
