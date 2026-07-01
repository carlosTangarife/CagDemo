# e2e-testing

## Purpose

Define a browser-level end-to-end (E2E) testing capability for the estimator, living in a
dedicated top-level `e2e/` Playwright project that is isolated from the `ui/` and backend
dependency trees. It provides a deterministic matrix tier (request interception, no LLM, no
tokens, no API keys) that covers every two-channel contract state plus form-validation and
interaction edge cases, and a real-stack smoke tier that proves the full browser → Next
proxy → backend → provider → cache wiring. It is driven by a `./run.sh test` subcommand that
starts (or reuses) the full stack and runs the suite, and it is wired into the OpenSpec SDD
flow as an E2E gate for any change touching `ui/`, the `/estimate` contract, or a guardrail.

## Requirements

### Requirement: Browser-level E2E harness in a dedicated `e2e/` project

The repository SHALL contain a top-level `e2e/` project, separate from `ui/`, that runs
Playwright browser tests against the running estimator UI. The harness MUST own its own
`package.json` and `@playwright/test` dependency, and MUST NOT add Playwright to the
`ui/` or backend dependency trees. Tests MUST drive the real frontend at the frontend URL
(`http://localhost:3000`).

#### Scenario: Harness lives outside the Next.js project

- **WHEN** the harness is installed
- **THEN** `@playwright/test` is a dependency of `e2e/`, not of `ui/`, and the Next.js
  build and dependency tree are unchanged

#### Scenario: Tests run against the real rendered UI

- **WHEN** a test executes
- **THEN** it navigates a real browser to the frontend served at `http://localhost:3000`
  and asserts on the rendered DOM, not on API responses in isolation

### Requirement: `./run.sh test` starts the stack and runs the suite

`run.sh` SHALL expose a `test` subcommand that brings up the full stack (Docker + backend
+ frontend, reusing the existing `start_env` and `wait_for_http` logic), then runs the
Playwright suite. The command MUST reuse an already-running stack instead of failing or
double-starting, and MUST tear down only the processes it started itself (leaving a
pre-existing developer stack running). The command's exit code MUST reflect the test
result (non-zero on any failure).

#### Scenario: One command starts everything and runs tests

- **WHEN** a developer runs `./run.sh test` with nothing running
- **THEN** the script starts Docker, backend, and frontend, waits until both HTTP
  endpoints respond, runs Playwright, and exits non-zero if any test fails

#### Scenario: Reuse an already-running stack

- **WHEN** `./run.sh test` is run while the stack is already up
- **THEN** it reuses the running services (does not double-start or error) and leaves them
  running after the tests finish

#### Scenario: Clean teardown of what it started

- **WHEN** `./run.sh test` started the stack itself and the run finishes
- **THEN** the backend, frontend, and Docker containers it started are stopped, and no
  orphaned listeners remain on ports 5000 or 3000

### Requirement: Deterministic matrix tier via request interception

The harness SHALL include a matrix tier that makes every two-channel contract state
deterministic by intercepting the browser's request to `/api/estimate` (Playwright
`page.route`) and fulfilling it with a canned status and body. The matrix tier MUST NOT
depend on any LLM, MUST NOT consume tokens, and MUST be runnable with no API keys or local
models configured. Canned response bodies MUST be centralized in a single fixtures module
so a contract change updates one place.

#### Scenario: Error channel — each code renders its rejection state

- **WHEN** `/api/estimate` is mocked to return `validation` (400),
  `moderation_flagged` (400), `prompt_injection` (400), `pii_detected` (400),
  `incoherent` (502), or `degraded` (503)
- **THEN** the UI renders the rejection state for that `code` (branching on `code`, never
  parsing the message), one assertion per code

#### Scenario: Success channel — graceful declines are not errors

- **WHEN** `/api/estimate` is mocked to return `200` with `result.status` of `OutOfScope`
  or `InsufficientInfo`
- **THEN** the UI renders a calm declined state showing the summary, NOT a red error box

#### Scenario: Success channel — estimated result across output formats

- **WHEN** `/api/estimate` is mocked to return `200` with `result.status: "Estimated"`
- **THEN** the `PhasesTable` output format renders the phases table with totals
  (duration, cost, confidence), and the narrative output formats render the summary

#### Scenario: Cache badge on a served-from-cache response

- **WHEN** `/api/estimate` is mocked to return metadata indicating `fromCache: true`
- **THEN** the UI shows the "served from cache" indicator

#### Scenario: Matrix runs without LLM access

- **WHEN** the matrix tier is run with no API keys and no local models available
- **THEN** every matrix test passes (it never reaches a real provider)

### Requirement: Edge and interaction cases are covered

The matrix tier SHALL cover form-validation bounds and the interactive controls, in
addition to the response states. It MUST assert the minimum-length gate, the
maximum-length indication, output-format switching, and the reset action.

#### Scenario: Description below minimum length blocks submission

- **WHEN** the description has fewer than 20 trimmed characters
- **THEN** the generate action is disabled and the UI indicates more characters are needed

#### Scenario: Description above maximum length is indicated

- **WHEN** the description exceeds 2000 characters
- **THEN** the UI indicates the over-limit state

#### Scenario: Reset clears the result

- **WHEN** a result is shown and the user activates reset
- **THEN** the form returns to its initial empty state with no result displayed

### Requirement: Real-stack smoke tier

The harness SHALL include a smoke tier that exercises at least one happy path against the
real running stack and real provider chain (no request interception), proving the full
browser → Next proxy → backend → provider → cache wiring. The smoke tier MUST be tagged so
it can be excluded, and the suite MUST provide a mocked-only mode (a flag or environment
variable) that skips the smoke tier so the default run needs no API keys or local models.

#### Scenario: Smoke happy path against the real stack

- **WHEN** the smoke tier runs with a working provider configured
- **THEN** a real estimation request is submitted through the UI and an `Estimated` result
  is rendered, with no `page.route` interception in effect

#### Scenario: Mocked-only mode skips smoke

- **WHEN** the suite is run in mocked-only mode
- **THEN** the smoke tier is skipped and only the deterministic matrix tier executes

### Requirement: E2E gate in the SDD flow

The OpenSpec flow SHALL require that any change whose scope touches `ui/`, the `/estimate`
response contract, or an input/output guardrail includes a final task that runs
`./run.sh test`. This rule MUST be seeded in `openspec/project.md` and in
`openspec/config.yaml` under `rules.tasks` so it is shown to the assistant when generating
a change's tasks. The gate MUST be enforced through the native OpenSpec mechanism — the
task is executed during apply and its completion is checked at archive time — and MUST NOT
require modifying any `opsx` command file.

#### Scenario: Tasks for a UI/contract change include the E2E gate

- **WHEN** a new change is proposed that touches `ui/`, the `/estimate` contract, or a
  guardrail
- **THEN** its `tasks.md` includes a final task to run `./run.sh test` (the E2E gate)

#### Scenario: Archiving warns while the gate task is unchecked

- **WHEN** such a change is archived with the E2E gate task still unchecked (`- [ ]`)
- **THEN** the archive flow warns about the incomplete task before proceeding

#### Scenario: No vendored command is modified

- **WHEN** the gate is implemented
- **THEN** the rule lives only in `openspec/project.md` and `openspec/config.yaml`, and no
  file under `.claude/commands/opsx/` is changed
