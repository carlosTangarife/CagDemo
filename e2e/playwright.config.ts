import { defineConfig, devices } from "@playwright/test";

// CagDemo E2E config.
//
// Two tiers (see e2e/README.md):
//   - matrix  : deterministic, mocks /api/estimate via page.route — needs only the UI.
//   - @smoke  : real stack + real provider — needs backend + a configured LLM.
//
// Mocked-only mode (E2E_MOCKED_ONLY=1, set by `./run.sh test --mocked-only`) excludes @smoke.
// The webServer only starts the Next.js UI; the backend is not needed for the matrix tier
// because the browser's call to /api/estimate is intercepted before it reaches the proxy.
const MOCKED_ONLY = !!process.env.E2E_MOCKED_ONLY;

export default defineConfig({
  testDir: "./tests",
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? "blob" : "list",
  grepInvert: MOCKED_ONLY ? /@smoke/ : undefined,

  use: {
    baseURL: "http://localhost:3000",
    trace: "on-first-retry",
  },

  projects: [
    {
      name: "chromium",
      use: { ...devices["Desktop Chrome"] },
    },
  ],

  // Auto-start the UI so `npx playwright test` works standalone for the matrix tier.
  // `./run.sh test` brings up the full stack first; reuseExistingServer then reuses it.
  webServer: {
    command: "npm run dev",
    cwd: "../ui",
    url: "http://localhost:3000",
    reuseExistingServer: true,
    timeout: 120_000,
  },
});
