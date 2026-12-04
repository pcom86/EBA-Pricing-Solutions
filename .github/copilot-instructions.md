# Copilot Instructions

## Project Guidelines

- Read and follow the repository-wide AI guardrails at `Documentation/AI-GUIDELINES.md`
  and project context at `Documentation/CLAUDE.md` before making changes.
- Do not add Python libraries unless demonstrably required; reuse existing tooling.
- Keep the repository root uncluttered; maintain canonical AI entry points in
  recognized locations.

## Repository Layout

- `BackendEngine/` — batch pricing engine (`polars`) + canonical backend implementation
- `Frontend/gap_pricing_gui/` — frontend copy of the GUI; keep intended GUI changes synchronized with `BackendEngine/gap_pricing_gui/`, but verify diffs because the copies are not currently byte-for-byte mirrors
- `BackendEngine/compose.yaml`, `BackendEngine/Dockerfile`, `BackendEngine/run-docker-app.ps1` — container entry points
- `tests/unit/` + `BackendEngine/tests/` — pytest suites

## Environment

- Virtual env at repo root: `.\.venv\Scripts\python.exe` — not inside `BackendEngine/`
- Dev tools pinned: `.\.venv\Scripts\python.exe -m pip install -r requirements-dev.txt`
- Do not bump ruff/mypy/pytest versions casually — isort classification changed between versions

## critique-notes
-Pruning recommendation
Keep the file focused on orientation and executable facts:
Mandatory documentation pointers.
Environment setup.
Repository map and source-of-truth rules.
Validation commands.
Test categories and golden baseline.
Data and worktree cautions.
Brief approval boundary.-
## Checks

- `.\run_checks.ps1` — ruff + mypy; also Vulture, Bandit, and pytest unless `-SkipTests` is supplied
- `ruff` runs from repo root
- `mypy` runs only from `BackendEngine/` — namespace-package layout requires `explicit_package_bases`
- Default pytest targets: `tests/unit` + `BackendEngine/tests`
- Use `.\run_tests.ps1` for coverage or opt-in smoke/Docker tests; use `-Golden` for the golden gate, `-Smoke` for real pricing smoke testing, and `-Docker` for Docker runtime testing

## Docker

- Run Docker commands from `BackendEngine/`; `compose.yaml` is there
- `pricing` service = headless batch: `docker compose run --rm -T pricing`
- GUI container runs `QT_QPA_PLATFORM=offscreen` by default on Windows — no window on Windows; visible GUI is native only unless running X11 on a Linux host
- Launcher: `BackendEngine\run-docker-app.ps1` (from the repository root, use `.\BackendEngine\run-docker-app.ps1`; Execution Policy may require `-ExecutionPolicy Bypass`)

## Conventions

- Numeric coercion uses `ctr_loader.ctr_coerce.as_float` / `to_float` — no inline `try/float/except` blocks
- `as_float` returns a default on bad input; `float()`/`_num()` must still raise where bad data is a real error
- GUI edits go in both `BackendEngine/gap_pricing_gui/` and `Frontend/gap_pricing_gui/` when the change is intended to apply to both distributions; review existing file differences before copying
- `noqa` comments only work for rules ruff enables; suppressions for tools that do not have a ruff rule (for example `ARG001`) need `--ignore-names` in `run_checks.ps1`, not an inline noqa
- `setattr()` used where a Qt attribute does not exist on the stub (mypy) — intentional, not a typo
- `pyproject.toml` disables mypy `attr-defined` for the listed `gap_pricing_gui` modules only (PySide6 enum stubs); do not add modules to that list
- Branch names use `feature/US-{id}-{kebab-case-title}`
- Conventional commit messages use `feat(US-{id}): description` or the matching conventional type for non-features

## Out of scope

- Architecture tour → start with `Documentation/HandoverDocument.md` and follow applicable local code paths; do not infer missing requirements
- Style rules — ruff already enforces applicable Python style
- Governance/approval chain → `Documentation/AI-GUIDELINES.md` + `Documentation/CLAUDE.md`