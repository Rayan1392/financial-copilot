// Feature 191 change «valuation-gauge-images»: the second self-contained script for the API's headless Chromium. It
// carries the React share picture of a gauge answer (`answer-pictures.js`) and the app's Tailwind stylesheet
// (`answer-pictures.css`). It runs after vite.telegram-image.config.ts into the same folder (an IIFE build has one
// entry), so that folder is not emptied here. The stylesheet keeps the app's `/fonts/…` URLs; the API replaces them
// with data URLs of the font files copied next to the script, so the page loads nothing from the network.
import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import tailwindcss from "@tailwindcss/vite";
import { defineConfig, type Plugin } from "vite";

const fontFiles = ["dastkhat-fanum-variable.woff2"];

function copyFonts(): Plugin {
  return {
    name: "telegram-answer-picture-fonts",
    generateBundle() {
      for (const fileName of fontFiles)
        this.emitFile({
          type: "asset",
          fileName,
          source: readFileSync(
            fileURLToPath(new URL(`./public/fonts/${fileName}`, import.meta.url)),
          ),
        });
    },
  };
}

export default defineConfig({
  resolve: {
    alias: { "@": fileURLToPath(new URL("./src", import.meta.url)) },
  },
  publicDir: false,
  define: { "process.env.NODE_ENV": JSON.stringify("production") },
  plugins: [tailwindcss(), copyFonts()],
  build: {
    outDir: "dist-telegram-image",
    emptyOutDir: false,
    target: "es2022",
    minify: true,
    sourcemap: false,
    cssCodeSplit: false,
    lib: {
      entry: fileURLToPath(
        new URL("./src/telegram-image/answer-picture-entry.tsx", import.meta.url),
      ),
      name: "SapioAnswerPictures",
      formats: ["iife"],
      fileName: () => "answer-pictures.js",
      cssFileName: "answer-pictures",
    },
  },
});
