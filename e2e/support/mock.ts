import type { Page } from "@playwright/test";
import { FIXTURES, type FixtureKey } from "./fixtures";

// Intercepts the browser's call to /api/estimate and fulfills it from a canned fixture.
// Because the client calls /api/estimate from the browser, this never reaches the Next
// proxy or the .NET backend — the matrix tier needs neither.
//
// Must be called BEFORE the action that triggers the request (i.e. before clicking Generate).
export async function mockEstimate(page: Page, key: FixtureKey): Promise<void> {
  const fixture = FIXTURES[key];
  await page.route("**/api/estimate", async (route) => {
    await route.fulfill({
      status: fixture.status,
      contentType: "application/json",
      body: JSON.stringify(fixture.body),
    });
  });
}
