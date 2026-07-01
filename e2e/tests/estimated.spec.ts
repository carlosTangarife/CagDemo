import { test, expect } from "@playwright/test";
import { mockEstimate } from "../support/mock";
import { submitValid } from "../support/form";

// Success channel (200), result.status = "Estimated": renders totals + the chosen output format.
test.describe("Estimated result", () => {
  test('PhasesTable format renders the phases table and totals', async ({ page }) => {
    await page.goto("/");
    await mockEstimate(page, "estimated");
    await submitValid(page, { outputFormat: "Phases Table" });

    const table = page.getByTestId("phases-table");
    await expect(table).toBeVisible();
    await expect(table).toContainText("Core Build");

    const totals = page.getByTestId("totals");
    await expect(totals).toContainText("8 wk"); // duration
    await expect(totals).toContainText("€64,000"); // total cost
    await expect(totals).toContainText("72%"); // confidence
  });

  test("Narrative format renders the summary, not the table", async ({ page }) => {
    await page.goto("/");
    await mockEstimate(page, "estimated");
    await submitValid(page, { outputFormat: "Narrative" });

    // Totals still show; the table is replaced by the rendered markdown summary.
    await expect(page.getByTestId("totals")).toBeVisible();
    await expect(page.getByText("A mobile booking app")).toBeVisible();
    await expect(page.getByTestId("phases-table")).toHaveCount(0);
  });
});
