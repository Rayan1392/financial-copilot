// Bundle entry for the API's headless Chromium (see statement-image.ts). The page sets
// `window.sapioStatementImageRequest` and reads the result from `#result` (dump-DOM).
import { renderStatementImage, type StatementImageRequest } from "./statement-image";

declare global {
  interface Window {
    sapioStatementImageRequest?: StatementImageRequest;
    sapioRenderStatementImage: typeof renderStatementImage;
  }
}

window.sapioRenderStatementImage = renderStatementImage;

async function run() {
  const output = document.getElementById("result");
  if (!output || !window.sapioStatementImageRequest) return;
  try {
    output.textContent = `ok:${await renderStatementImage(window.sapioStatementImageRequest)}`;
  } catch (error) {
    const code = (error as { code?: string })?.code ?? "RenderFailed";
    output.textContent = `error:${code}:${(error as Error)?.message ?? String(error)}`;
  }
  document.title = "done";
}

void run();
