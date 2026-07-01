import { test, expect } from "@playwright/test";
import { mockEstimate } from "../support/mock";
import { submitValid } from "../support/form";
import type { FixtureKey } from "../support/fixtures";

// Error channel (4xx/5xx): the UI must branch on the stable `code`, never the message.
// We mock a generic message and assert the code-derived title + the code badge.
const CASES: { key: FixtureKey; code: string; title: string }[] = [
  { key: "validation", code: "validation", title: "Check your input" },
  { key: "moderation_flagged", code: "moderation_flagged", title: "Content not allowed" },
  { key: "prompt_injection", code: "prompt_injection", title: "Couldn't process your description" },
  { key: "pii_detected", code: "pii_detected", title: "Remove personal data" },
  { key: "incoherent", code: "incoherent", title: "Couldn't produce a reliable estimate" },
  { key: "degraded", code: "degraded", title: "Service temporarily unavailable" },
];

for (const { key, code, title } of CASES) {
  test(`error code "${code}" renders its rejection state`, async ({ page }) => {
    await page.goto("/");
    await mockEstimate(page, key);
    await submitValid(page);

    const card = page.getByTestId("rejection-card");
    await expect(card).toBeVisible();
    // Branch-on-code: the title comes from the code mapping, and the code is shown as a badge.
    await expect(card).toContainText(title);
    await expect(card).toContainText(code);

    // It is an error state, not a decline.
    await expect(page.getByTestId("declined-card")).toHaveCount(0);
    await expect(page.getByTestId("phases-table")).toHaveCount(0);
  });
}
