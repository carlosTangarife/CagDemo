import type { Page } from "@playwright/test";

type ProjectType = "Mobile App" | "Web SaaS" | "Internal Tool" | "Data Pipeline";
type DetailLevel = "Summary" | "Medium" | "Detailed";
type OutputFormat = "Phases Table" | "Line Items" | "Narrative";

export const VALID_DESCRIPTION =
  "Mobile booking app with user auth, venue listings, and in-app card payments for a launch in Q3.";

interface FormOptions {
  description?: string;
  projectType?: ProjectType;
  detailLevel?: DetailLevel;
  outputFormat?: OutputFormat;
}

// Fills the description (the only field that gates submission) and optionally flips
// any of the three segmented controls. Uses accessible roles/labels — the form already
// exposes id="description" and aria-label on each radiogroup.
export async function fillForm(page: Page, opts: FormOptions = {}): Promise<void> {
  if (opts.description !== undefined) {
    await page.getByLabel("Description").fill(opts.description);
  }
  if (opts.projectType) {
    await pickOption(page, "Project Type", opts.projectType);
  }
  if (opts.detailLevel) {
    await pickOption(page, "Detail Level", opts.detailLevel);
  }
  if (opts.outputFormat) {
    await pickOption(page, "Output Format", opts.outputFormat);
  }
}

async function pickOption(page: Page, group: string, label: string): Promise<void> {
  await page.getByRole("radiogroup", { name: group }).getByRole("radio", { name: label }).click();
}

export function generateButton(page: Page) {
  return page.getByRole("button", { name: "Generate Estimation" });
}

export function resetButton(page: Page) {
  return page.getByRole("button", { name: "Reset" });
}

// Convenience: fill a valid description and submit.
export async function submitValid(page: Page, opts: FormOptions = {}): Promise<void> {
  await fillForm(page, { description: VALID_DESCRIPTION, ...opts });
  await generateButton(page).click();
}
