import { test, expect } from "@playwright/test";
import { mockEstimate } from "../support/mock";
import { submitValid } from "../support/form";

// Success channel (200): OutOfScope / InsufficientInfo are graceful declines, NOT errors.
// They must render the calm declined state with the summary — never the red rejection card.
const CASES = [
  { key: "outOfScope" as const, status: "OutOfScope", summary: "outside the scope" },
  { key: "insufficientInfo" as const, status: "InsufficientInfo", summary: "Not enough detail" },
];

for (const { key, status, summary } of CASES) {
  test(`decline "${status}" renders the calm declined state`, async ({ page }) => {
    await page.goto("/");
    await mockEstimate(page, key);
    await submitValid(page);

    const card = page.getByTestId("declined-card");
    await expect(card).toBeVisible();
    await expect(card).toContainText(status);
    await expect(card).toContainText(summary);

    // Not an error, and no phases table for a decline.
    await expect(page.getByTestId("rejection-card")).toHaveCount(0);
    await expect(page.getByTestId("phases-table")).toHaveCount(0);
  });
}
