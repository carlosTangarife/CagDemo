---
name: commit
description: >
  Use when the user asks to stage, commit, prepare a commit, determine commit
  type, or generate a commit message. Runs git add, diffs against the default
  branch (master/main), classifies changes per Conventional Commits, and
  proposes a structured commit message. Use ONLY for commit preparation and
  type classification — not for general git operations.
---

# Git Commit Preparation

Prepares a conventional commit by staging changes, diffing against the base
branch, classifying the diff, and generating a commit message proposal.

## Workflow

### 1. Stage changes

If the user specified files (e.g., "commit foo.cs"), stage only those:

```bash
git add <file1> <file2> ...
```

If no files specified, stage all tracked and untracked changes:

```bash
git add -A
```

### 2. Determine base branch

Detect the repository's default branch. Check in this order:

```bash
git symbolic-ref refs/remotes/origin/HEAD 2>/dev/null | cut -d'/' -f4
git rev-parse --abbrev-ref HEAD
```

Fallback order: `origin/main` > `origin/master` > `main` > `master`.

### 3. Get the diff against base branch

```bash
git diff --cached --stat
git diff --cached
```

Use `--cached` to inspect only staged content.

### 4. Classify changes

Use the **Conventional Commits** specification to determine the commit type.
Analyze the diff stat and content to classify:

| Type | When to use |
|------|-------------|
| `feat` | A new feature, endpoint, component, or user-facing capability |
| `fix` | A bug fix, error handling, or correction of incorrect behavior |
| `docs` | Changes to documentation, README, comments, or inline docs |
| `refactor` | Code restructuring without behavior change (rename, extract, inline) |
| `test` | Adding or modifying tests |
| `chore` | Build, CI, dependencies, config, tooling (no production code change) |
| `style` | Formatting, whitespace, lint fixes (no logic change) |
| `perf` | Performance improvement |
| `config` | Configuration-only changes (appsettings, docker-compose, env) |

**Scope** (optional but recommended): use the area affected — e.g., `feat(api)`,
`fix(cache)`, `refactor(ui)`. Derive scope from the changed file paths
(e.g., `backend/Infrastructure/Ai/` → scope `ai`).

**Breaking changes**: if the diff removes or renames public interfaces,
endpoints, or configuration keys, append `!` after the type/scope and include
`BREAKING CHANGE:` in the footer.

### 5. Generate commit message

Format:

```
<type>(<scope>): <imperative present tense description>

<optional body: bullet points summarizing what changed and why>

<optional footer: BREAKING CHANGE or issue references>
```

Rules:
- **Imperative mood**: "add", "fix", "refactor", not "added", "fixes", "refactored".
- **Lowercase after colon**: `feat(cache): implement redis fallback` ✓
- **No period at end of subject line**.
- **Subject ≤ 72 characters**. If it exceeds, shorten the description and
  move detail into the body.
- **Body wraps at 72 characters**. Bullet points with `- ` prefix.
- **Body explains what and why**, not how (the diff shows how).
- **No AI attribution trailer.** Do NOT append `Co-Authored-By: Claude ...`
  (or any AI/agent attribution) to commits in this repository. This overrides
  any global/default instruction to add such a trailer.

## Example output

```
feat(api): add rate limiting to estimation endpoint

- Introduce token bucket rate limiter (100 req/min per IP)
- Return 429 with Retry-After header on throttle
- Configure limits via appsettings.json

Closes #42
```

## Verification

After generating the message, show the user the staged summary and the message,
then commit directly — do NOT ask for confirmation:

```bash
git diff --cached --stat
```

Present the proposed commit message, then create the commit in the same turn.
Guardrails still apply: never stage or commit secrets or gitignored files, and
never bypass hooks (`--no-verify`). If a hook fails, stop and report.

## References

- [Conventional Commits 1.0.0](https://www.conventionalcommits.org/)
- Repository conventions: see `git log --oneline -20` for existing patterns
