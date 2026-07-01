import { test, expect } from "@playwright/test";
import { submitValid } from "../support/form";

// @smoke — real stack, real provider, NO interception. Proves the full wiring:
// browser → Next proxy → backend → provider failover → cache. Excluded by --mocked-only.
// Skipped automatically when E2E_MOCKED_ONLY is set (see playwright.config.ts grepInvert).
test("@smoke happy path renders an Estimated result from the real stack", async ({ page }) => {
  test.setTimeout(90_000); // a real LLM call is slow

  await page.goto("/");
  await submitValid(page, { outputFormat: "Phases Table" });

  // The loading indicator should appear, then a real estimate.
  // Totals only render for result.status === "Estimated".
  await expect(page.getByTestId("totals")).toBeVisible({ timeout: 75_000 });
  await expect(page.getByTestId("phases-table")).toBeVisible();
});
