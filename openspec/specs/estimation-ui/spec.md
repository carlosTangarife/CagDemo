# estimation-ui

## Purpose

Define the estimator's frontend presentation contract: a design-token system in `@theme` (Tailwind v4, deterministic dark theme), a library of reusable presentational components in `components/ui/` that compose every conditional class through the `cn()` utility, the rendering of each backend-contract state as a distinct visual state (preserving the two-channel contract: branching on `result.status` for `200` and on `code` for `4xx`/`5xx`), and a responsive two-panel composition (form + result in the main column, CAG context in the sidebar) that collapses to a single column on narrow viewports. The branching logic does not regress; only its presentation changes.

## Requirements

### Requirement: Design token system in `@theme`

The UI SHALL define its palette, typography, radii and shadows as design tokens inside the `@theme` block of `ui/app/globals.css` (Tailwind v4, no `tailwind.config.js`), not as loose utility classes scattered across the components. The set MUST include a scale of dark surfaces (`surface-0/1/2`), a border token, a text scale (`fg`/`fg-muted`/`fg-subtle`) and an indigo/violet brand accent (`brand`/`brand-hover`/`accent`). The dark theme MUST be applied deterministically (without depending on `prefers-color-scheme`). The Geist sans and Geist mono fonts already provided by `next/font` MUST be preserved, with the mono as the token for all numerals.

#### Scenario: The tokens exist as utilities

- **WHEN** a component needs a surface, a text color or the accent
- **THEN** it uses a utility derived from the token (`bg-surface-1`, `text-fg-muted`, `text-brand`) instead of a hex or an arbitrary `gray-NNN`

#### Scenario: The theme is deterministic

- **WHEN** the app renders with any operating-system scheme setting
- **THEN** the designed dark theme is shown, without toggling by `prefers-color-scheme`

### Requirement: Reusable component library with `cn()`

The UI SHALL expose a library of reusable presentational components in `ui/components/ui/` (at least `Button`, `Card`, `Badge`, the form controls `Textarea`/`Select`/`SegmentedControl`, `Field` and `PhasesTable`), one component per file, props typed with `interface` and named exports. Every conditional composition of classes MUST go through the `cn()` utility defined in `ui/lib/utils.ts` (clsx + tailwind-merge). This MUST align the code with `.claude/docs/frontend-standards.md`, which already prescribes `cn()`, `components/ui/` and the tokens in `@theme`.

#### Scenario: The screens consume the library, not inline classes

- **WHEN** the estimation form or the result is rendered
- **THEN** they are composed from the `components/ui/` components (Card, Field, SegmentedControl, Button, PhasesTable), not from inline blocks of utility classes

#### Scenario: Conditional classes go through `cn()`

- **WHEN** a component toggles classes according to a variant or a state
- **THEN** it combines them with `cn(...)`, not by manual string concatenation

### Requirement: Each backend state renders as a distinct visual state

The UI SHALL present each backend-contract state as a legible and differentiated visual state, preserving the two-channel contract described in `frontend-standards.md`. For a `200`, it MUST branch on `result.status`: `Estimated` is shown as the phases table (`PhasesTable`) with monospaced numerals and aligned currency; `OutOfScope` and `InsufficientInfo` are shown as a calm `DeclinedCard` (a graceful decline, NOT a red error box). For a `4xx`/`5xx`, it MUST branch on the `code` of the `{ error, code }` payload and show a `RejectionCard`, without parsing the message. The redesign MUST preserve this branching logic without regression; only its presentation changes.

#### Scenario: A valid estimate shows the phases table

- **WHEN** the response is `200` with `result.status == Estimated`
- **THEN** `PhasesTable` is rendered with the numerals in monospace and the `€` right-aligned, and a confidence `Badge` per row

#### Scenario: A graceful decline is not shown as an error

- **WHEN** the response is `200` with `result.status` equal to `OutOfScope` or `InsufficientInfo`
- **THEN** a calm `DeclinedCard` is rendered with the explanatory `Summary`, not a red error box

#### Scenario: An API error branches on `code`

- **WHEN** the response is `4xx`/`5xx` with `{ error, code }`
- **THEN** `RejectionCard` is rendered with the copy corresponding to the `code` (without parsing the `error`)

### Requirement: Responsive two-panel composition

The page SHALL present a two-panel composition: a main column with the input form and the result, and a sidebar with the CAG context (`systemPrompt` and `cacheFiles`) coming from `/estimation-context`. The layout MUST collapse to a single column on narrow viewports (below the `lg` breakpoint) without overflow.

#### Scenario: Two panels on a wide screen

- **WHEN** the app is viewed on a wide viewport (≥ `lg`)
- **THEN** the form and the result occupy the main column and the CAG context is shown in the sidebar

#### Scenario: One column on a narrow screen

- **WHEN** the app is viewed below the `lg` breakpoint
- **THEN** the panels stack into a single column without horizontal overflow
