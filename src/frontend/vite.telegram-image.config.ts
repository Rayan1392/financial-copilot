// Feature 191: one self-contained script with the web's statement picture code, for the API's headless
// Chromium (docker/api.Dockerfile copies the output folder to /app/telegram-images/). No React app, no network.
// The Dastkhat face the canvas draws with is copied next to the script; the API inlines it as a data URL.
import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { defineConfig, type Plugin } from "vite";

const fontFiles = ["dastkhat-main.woff2", "dastkhat-OFL.txt"];

function copyFonts(): Plugin {
  return {
    name: "telegram-image-fonts",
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
  plugins: [copyFonts()],
  build: {
    outDir: "dist-telegram-image",
    emptyOutDir: true,
    target: "es2022",
    minify: true,
    sourcemap: false,
    lib: {
      entry: fileURLToPath(new URL("./src/telegram-image/entry.ts", import.meta.url)),
      name: "SapioStatementImages",
      formats: ["iife"],
      fileName: () => "statement-images.js",
    },
  },
});
