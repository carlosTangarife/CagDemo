import { test, expect } from "@playwright/test";
import { mockEstimate } from "../support/mock";
import { fillForm, generateButton, resetButton, submitValid, VALID_DESCRIPTION } from "../support/form";

// Validation bounds and interactions — pure UI, mostly no request involved.
test.describe("Edge & interaction cases", () => {
  test("below minimum length disables generate and shows the hint", async ({ page }) => {
    await page.goto("/");
    await fillForm(page, { description: "Too short note" }); // 14 chars < 20

    await expect(generateButton(page)).toBeDisabled();
    await expect(page.getByText(/more characters/i)).toBeVisible();
  });

  test("above maximum length is indicated and blocks submission", async ({ page }) => {
    await page.goto("/");
    await fillForm(page, { description: "a".repeat(2001) }); // > 2000

    await expect(page.getByText("2001/2000")).toBeVisible();
    await expect(generateButton(page)).toBeDisabled();
  });

  test("reset clears the result", async ({ page }) => {
    await page.goto("/");
    await mockEstimate(page, "estimated");
    await submitValid(page);

    await expect(page.getByTestId("totals")).toBeVisible();

    await resetButton(page).click();

    await expect(page.getByLabel("Description")).toHaveValue("");
    await expect(page.getByTestId("totals")).toHaveCount(0);
    await expect(page.getByTestId("phases-table")).toHaveCount(0);
  });
});
