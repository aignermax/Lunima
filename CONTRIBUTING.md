# Contributing to Lunima

Changes go through reviewed pull requests. `dev` is the integration branch;
`main` receives reviewed releases.

## Workflow

1. Branch off `dev` (`feat/...`, `fix/...`, `docs/...`) and target `dev` with the PR.
2. Keep the PR **small and focused — one concern per PR.** Big, mixed PRs are the
   main thing that makes review painful; split them.
3. Open the PR. To merge you need the **`🔍 xUnit Tests`** check green and
   **1 approval**.
4. After review and passing checks, merge and delete the feature branch.

Releases promote `dev` to `main`; follow [docs/RELEASE.md](docs/RELEASE.md).
Product plans live in [docs/ROADMAP.md](docs/ROADMAP.md).

## Build & test

Install the .NET SDK selected by `global.json` and Python 3. The project targets
.NET 10. Run from the repository root:

```powershell
# Windows
dotnet build
py scripts/run_tests.py
py scripts/install_hooks.py
```

```bash
# Linux/macOS
dotnet build
python3 scripts/run_tests.py
python3 scripts/install_hooks.py
```

The checked-in test helper excludes Slow and Heavy tests by default, sets
`DOTNET_PROCESSOR_COUNT=2`, and saves detailed output to an ignored local log.
A positional substring selects test names while keeping those exclusions;
`--filter` supplies a VSTest expression while retaining exclusions. Only a
specifically selected run with `--include-expensive` removes them. Run local .NET checks
serially. See [docs/TESTING.md](docs/TESTING.md) for examples and CI coverage.

## Source-size checks

Prefer 250 lines or fewer for new files. Authored source and documentation have a hard ceiling of
999 physical lines per file, including tests, AXAML, scripts, CI configuration, Markdown, reStructuredText and text notes.
Separate responsibilities into focused collaborators; do not add partial-class
fragments, minify/encode source or delete assertions to bypass the ceiling.
Data, fixture and generated-artifact scope remains pending clarification.

`scripts/install_hooks.py` installs the local pre-commit guard for a fresh clone.
Check the whole tree or only staged source explicitly:

```bash
python3 scripts/check_source_size.py
python3 scripts/check_source_size.py --staged
```

On Windows use `py` in place of `python3`. The staged check reads the Git index,
so unstaged edits cannot hide what is being committed. CI must also check the
whole tree independently. Local hooks can be bypassed and do not replace CI.
During hardening, a whole-tree failure identifies remaining decomposition work;
it is not grounds for a permanent allowlist.

## Local architecture hooks

`scripts/arch_guards/` holds cheap text mirrors of rules the build and CI already
enforce, so agents and humans hear about a violation when the file is written rather
than after a build. Each message names the check it mirrors; that check stays the
authority. The guards cover: namespace ownership (`LUN002`), forbidden module imports
such as Avalonia, MVVM or the DI container in lower layers (`LUN001`), `App.Services`
outside composition roots (`LUN001`), direct process launches
(`CrossPlatformProcessLaunchTests`), cross-feature reach-ins
(`VerticalSliceConventionTests`), hex colors and tiny fonts in views
(`DesignTokenGuardTests`), literal `/tmp/` writes in tests (`HardcodedTempPathTests`)
and the 999-line ceiling. The ownership inventory, allowlists, feature tables and
baselines are read from those analyzer and test files at runtime. The few constants
that live in C# code (project roots, the vertical-slice exemptions) are copied and
covered by drift tests. The import guard reads `using` directives, so it is stricter
than `LUN001` for an unused forbidden `using`; delete the unused directive. The hooks
need Python 3.6+ and git, plus a POSIX `sh` for Claude Code and for Codex outside
Windows.

- **Claude Code:** `.claude/settings.json` runs the guards after `Write`/`Edit`/`MultiEdit`
  and feeds a violation back to the agent. Nothing to enable. Personal hooks or
  overrides belong in `.claude/settings.local.json`.
- **Codex:** `.codex/hooks.json` runs them after `apply_patch`. Codex only loads hooks
  from a trusted project and only runs a hook after it has been reviewed: trust the
  project when asked, then approve the hook in `/hooks`. Re-approve after the hook
  definition changes. In a linked worktree Codex reads `.codex/hooks.json` from the main
  checkout, while the hook runs the guards of the worktree it was started in. On Windows
  the Codex hook needs the `py` launcher; elsewhere `python3`, `python` or `py` on PATH.
- **Git:** `py scripts/install_hooks.py` (Windows) or `python3 scripts/install_hooks.py`
  sets `core.hooksPath=.githooks`; the pre-commit hook then runs the guards over staged
  files after the size check.

A file is always judged by the checkout it lives in: an edit in another worktree (nested
under `.claude/worktrees/` or a sibling) runs that worktree's own runner and rules, and a
worktree without guards is skipped with a note. `--staged` reads the rules from the index,
like the code it checks.

Run them by hand with `python3 scripts/arch_guards/run_guards.py <files>`, `--staged`
or `--all`. Emergency bypass: set `LUNIMA_ARCH_HOOKS=0` for the session, or
`git commit --no-verify`. A bypass only defers the failure to the build and CI, which
remain authoritative. A guard that cannot run (missing Python, unreadable inventory,
internal error) reports it and lets the edit through.

## Architecture (the bar that matters)

Keep the layering and MVVM clean — this is what we look at in review:

- **Core is UI-free.** `Connect-A-Pic-Core` (domain, simulation, S-matrix) must not
  depend on Avalonia, ViewModels, or Views. UI/ViewModels live in `CAP.Avalonia`,
  data access in `CAP-DataAccess`.
- **MVVM** (CommunityToolkit): logic and state go in ViewModels
  (`ObservableObject`, `[ObservableProperty]`, `[RelayCommand]`); Views only bind.
  No business logic in code-behind.
- One responsibility per class; add tests for new logic.
- **Cross-platform parity.** Lunima targets macOS, Linux, and Windows *together* — don't let
  one OS fall behind. Never call `Process.Start` directly or hardcode OS shell commands: use
  `ProcessLaunchFactory` for external tools (python/docker) and `IUrlLauncher` for opening
  URLs/files. Use `Path.Combine` and `InvariantCulture` for machine output; condition
  Windows-only `.csproj` properties; and keep the release matrix (Windows MSI + portable,
  Linux tarball, macOS `.dmg`) in sync. Details: [CLAUDE.md §1.2](CLAUDE.md).

Full rules: [CLAUDE.md](CLAUDE.md).

The canonical agent instructions are [CLAUDE.md](CLAUDE.md).
`.claude/CLAUDE.md` links there; Windows checkouts with `core.symlinks=false`
should read the root file directly instead of the Git symlink placeholder.
