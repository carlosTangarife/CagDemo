# CagDemo E2E (Playwright)

Browser-level end-to-end tests for the estimator UI. They verify the **two-channel
response contract** (errors by `code`, success by `result.status`) as it is actually
rendered in the browser.

## Two tiers

| Tier | Tag | What it does | Needs |
|------|-----|--------------|-------|
| **Matrix** | (default) | Mocks the browser's call to `/api/estimate` with `page.route`, then asserts each contract state renders. Deterministic, fast, free. | Only the Next.js UI (`:3000`). No backend, no LLM. |
| **Smoke** | `@smoke` | One real happy path with **no** interception — proves browser → Next proxy → backend → provider → cache wiring. | Full stack (`./run.sh`) + a configured/available provider. |

Why the matrix needs no backend: the client calls `/api/estimate` **from the browser**,
so `page.route("**/api/estimate")` intercepts it before it ever reaches the Next proxy or
the .NET backend.

## Running

The canonical entry point is `./run.sh test` from the repo root — it brings up the full
stack (reusing it if already running) and runs the suite:

```bash
./run.sh test                 # full suite: matrix + smoke
./run.sh test --mocked-only   # matrix only (skips @smoke) — no provider needed
```

Standalone (matrix tier; Playwright auto-starts the UI via `webServer`):

```bash
cd e2e
npm install
npm run install:browsers      # one-time: downloads Chromium
npm run test:mocked           # matrix only
npm run smoke                 # smoke only (requires the full stack up)
npm test                      # everything
npm run report                # open the last HTML report
```

`E2E_MOCKED_ONLY=1` (set by `--mocked-only`) makes the config exclude `@smoke`.

## Layout

```
e2e/
  playwright.config.ts   # baseURL :3000, chromium, webServer (UI), mocked-only switch
  support/
    fixtures.ts          # canned { status, body } for every contract state (single source)
    mock.ts              # mockEstimate(page, key) → page.route fulfillment
    form.ts              # form interaction helpers (fill description, pick options, generate)
  tests/
    errors.spec.ts       # the six error codes → RejectionCard
    declines.spec.ts     # OutOfScope / InsufficientInfo → DeclinedCard (not an error)
    estimated.spec.ts    # Estimated → PhasesTable / narrative
    cache.spec.ts        # fromCache → "served from cache" badge
    edge.spec.ts         # validation bounds, output-format switch, reset
    smoke.spec.ts        # @smoke real-stack happy path
```
