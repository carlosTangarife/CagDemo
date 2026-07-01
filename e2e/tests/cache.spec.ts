import { test, expect } from "@playwright/test";
import { mockEstimate } from "../support/mock";
import { submitValid } from "../support/form";

// A 200 whose metadata.fromCache is true must surface the "served from cache" indicator.
test("served-from-cache response shows the cache badge", async ({ page }) => {
  await page.goto("/");
  await mockEstimate(page, "cached");
  await submitValid(page);

  await expect(page.getByTestId("cache-badge")).toBeVisible();
  await expect(page.getByTestId("cache-badge")).toContainText(/served from cache/i);
});
