import { fileURLToPath, URL } from "node:url";
import { defineConfig } from "vite";
import vue from "@vitejs/plugin-vue";
import { mkdir, rename, rm } from "node:fs/promises";
import { createRequire } from "node:module";

const localRequire = createRequire(import.meta.url);
const { createDisplayNames } = localRequire("../EtheriT.Coker.Application.Shared/Company/AddressDisplayNames.cjs");
const addressDisplayNames = createDisplayNames(fileURLToPath(new URL(".", import.meta.url)));

const privateManifestDirectory = fileURLToPath(new URL("./FrontendResources", import.meta.url));
const generatedManifestDirectory = fileURLToPath(new URL("./wwwroot/dist/.vite", import.meta.url));

export default defineConfig(({ mode }) => ({
  root: fileURLToPath(new URL("./ClientApp", import.meta.url)),
  base: "/dist/",
  define: { __COKER_ADDRESS_DISPLAY_NAMES__: JSON.stringify(addressDisplayNames) },
  plugins: [vue(), {
    name: "private-backend-manifest",
    async closeBundle() {
      await mkdir(privateManifestDirectory, { recursive: true });
      await rename(`${generatedManifestDirectory}/manifest.json`, `${privateManifestDirectory}/manifest.json`);
      await rm(generatedManifestDirectory, { recursive: true, force: true });
    }
  }],
  publicDir: false,
  resolve: {
    alias: {
      "@": fileURLToPath(new URL("./ClientApp/src", import.meta.url))
    }
  },
  build: {
    outDir: fileURLToPath(new URL("./wwwroot/dist", import.meta.url)),
    emptyOutDir: true,
    manifest: true,
    minify: mode === "production",
    sourcemap: mode !== "production",
    cssCodeSplit: true,
    // Keep published filenames stable for the deployment repository.
    // Program.cs requires clients to revalidate /dist responses before reuse.
    rolldownOptions: {
      output: {
        entryFileNames: "assets/[name].js",
        chunkFileNames: "assets/[name].js",
        assetFileNames: "assets/[name][extname]"
      }
    }
  }
}));
