# Contributing, Commits & Pull Requests

This guide defines the branching, commit, and Pull Request standards for TenantForge.

## Branching Rules

- **`main`**: Protected release branch. **Never** open feature/fix/docs PRs directly against `main` and **never** push directly to `main`.
- **`develop`**: Integration branch. **All** feature, bugfix, refactoring, and documentation PRs must target `develop`.
- **Working branches**: Branch off `develop` using a descriptive prefix:
  - `feat/<short-name>` (e.g., `feat/atomic-target-claim`)
  - `fix/<short-name>` (e.g., `fix/lease-heartbeat-cancellation`)
  - `docs/<short-name>` (e.g., `docs/runbook-commands`)
  - `test/<short-name>` (e.g., `test/zombie-worker-fencing`)
  - `chore/<short-name>` (e.g., `chore/ci-postgres-matrix`)

Only maintainer-approved release PRs promote `develop` -> `main`.

## Commit Best Practices

1. **Keep commits atomic and focused.** Do **not** commit all unrelated changes in one giant commit. Split work logically (e.g., domain model, persistence configuration, tests, and docs in separate focused commits).
2. **Use Conventional Commits:**
   ```text
   <type>(<scope>): <imperative summary>
   ```
   - **Types**: `feat`, `fix`, `docs`, `refactor`, `test`, `chore`, `ci`, `perf`
   - **Scopes** (optional): `domain`, `persistence`, `postgres`, `worker`, `api`, `cli`, `tests`, `docs`
   - **Examples**:
     - `feat(worker): add fenced heartbeat renewal loop`
     - `fix(postgres): quote tenant schema in search_path`
     - `test(domain): add FsCheck state machine property tests`
     - `docs(data-model): document drift_findings waiver fields`
3. **Subject line rules**: imperative mood, lowercase after prefix, no trailing period, <= 72 characters.
4. **Verify before committing**: run `dotnet build` and relevant `dotnet test` suites before pushing.

## Pull Request Style

- **Target branch**: Always `develop` (never `main`).
- **PR Title**: Follow the same Conventional Commit format as commits:
  ```text
  <type>(<scope>): <concise summary> [#<issue-number>]
  ```
  Example: `feat(persistence): add partial claim and reclaim indexes #14`
- **PR Body**: Use [.github/pull_request_template.md](../../.github/pull_request_template.md). Every PR must state:
  - **Summary** of what changed and why.
  - **Related Task / Issue** (`Closes #<id>` or `Refs #<id>`).
  - **Invariants & Safety Impact** (`I1`–`I8` affected, error sanitization, lease/lock safety).
  - **Verification** (exact `dotnet test` / `dotnet build` commands run and observed results).
