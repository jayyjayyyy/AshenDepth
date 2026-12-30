import { defineConfig } from "@playwright/test";

// Opens the finished build (run `npm run build` first) in a phone-sized window and looks at it.
//   npm run test:browser              check
//   npm run test:browser -- -u        save new pictures after a change you meant to make
// The saved pictures are made on GitHub's machines (see .github/workflows/check.yml), so a
// computer with different fonts or graphics can show small differences.
export default defineConfig({
  testDir: "tests/browser",
  snapshotPathTemplate: "{testDir}/pictures/{arg}{ext}",
  timeout: 120_000,
  workers: 1,
  retries: process.env.CI ? 1 : 0,
  reporter: [["list"], ["html", { open: "never" }]],
  expect: { timeout: 30_000, toHaveScreenshot: { maxDiffPixelRatio: 0.02 } },
  use: {
    baseURL: "http://localhost:4173",
    viewport: { width: 844, height: 390 }, // a phone held sideways
    hasTouch: true,
    screenshot: "only-on-failure",
    launchOptions: {
      executablePath: process.env.CHROMIUM_PATH || undefined,
      args: ["--use-angle=swiftshader", "--enable-unsafe-swiftshader", "--ignore-gpu-blocklist"],
    },
  },
  webServer: { command: "node node_modules/vite/bin/vite.js preview --port 4173 --strictPort", url: "http://localhost:4173", reuseExistingServer: !process.env.CI },
});
