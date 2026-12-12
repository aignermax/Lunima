# Lunima testing guide

## Runner and SDK

`UnitTests/UnitTests.csproj` targets .NET 10 and references xUnit **2.4.2**,
`Microsoft.NET.Test.Sdk` 17.11.1 and the Visual Studio adapter. Tests run through
**VSTest**. This is a test library, not an executable xUnit v3 project; the old
`dotnet run --project UnitTests` and native CTRF instructions do not apply.
`global.json` is the SDK selection authority; there is no MTP runner configuration.
Install the SDK selected by that file and Python 3 for the checked-in helpers.

## Safe local entry point

Run from the repository root. Use one local .NET test run at a time.

```powershell
# Windows
py scripts/run_tests.py
py scripts/run_tests.py ParameterSweeperTests
```

```bash
# Linux/macOS
python3 scripts/run_tests.py
python3 scripts/run_tests.py ParameterSweeperTests
```

The helper targets `UnitTests/UnitTests.csproj`, defaults to
`Category!=Slow&Category!=Heavy`, and sets `DOTNET_PROCESSOR_COUNT=2` for the child
process, limits the default run to 15 minutes, and prevents overlapping helper
runs across worktrees with a shared lock. A positional argument matches `FullyQualifiedName` by substring while
retaining those exclusions. It writes detailed output to `TestResults/local/` and
prints its location; inspect that log when a run fails. Test collections run
serially as configured by `UnitTests/xunit.runner.json` because Avalonia headless
state is process-wide. Do not start competing test hosts in the same worktree.
Use `--timeout <seconds>` to change the overall timeout for a selected run.
If another worktree holds the lock, the helper waits up to 600 seconds before
reporting a lock timeout. Use `--lock-timeout <seconds>` to change that wait;
the test execution timeout starts after the lock is acquired. The default
combined budget is 1500 seconds for local runs.

Agent QA uses the same helper through `.agent.toml`. Keep that entry point so QA
shares the worktree lock and CPU settings. Its broad selection uses an explicit
1800-second execution budget and 2100-second lock wait, within a 4200-second outer
command timeout (including cleanup headroom). The lock wait accommodates one full
QA run plus 300 seconds of cleanup headroom; multiple queued runs can still exceed
that bounded wait. The local defaults remain 900 seconds for execution and 600
seconds for the lock wait.
The longer QA budget does not change test selection or turn timeouts into passes.
Check this wiring and budget nesting with
`python -m unittest scripts.tests.test_run_tests scripts.tests.test_run_tests_lock`.
The architecture workflow runs these checks on Windows, Linux and macOS,
including lock contention, timeout reporting and release after process termination.
Pull requests skip the macOS leg (see [Architecture guardrails on macOS](#architecture-guardrails-on-macos)).
A host-memory guard abort is
an incomplete run, not a failed assertion or a passing test result; retry after
host memory is available without lowering the guard's threshold.

Use `--filter` when you need a VSTest expression rather than a name substring.
The helper still appends the Slow/Heavy exclusions:

```bash
python3 scripts/run_tests.py --filter 'FullyQualifiedName~Routing&FullyQualifiedName!~Export'
```

On Windows, use `py` with the same arguments. Slow/Heavy suites normally run in CI;
an explicitly required local investigation should select the smallest relevant
set, add `--include-expensive`, and account for its memory and external-tool
requirements. That option requires a specific selection and removes the default
category exclusions. Passing the default
local filter is not evidence that Slow/Heavy or other platforms passed.

The processor setting reduces concurrency; it is not a CPU or memory quota.
`scripts/throttle.sh` can additionally use systemd resource limits where available,
but its fallback is unthrottled, including on systems without systemd. Do not claim
that Windows or macOS runs have a Linux cgroup memory cap.

## Results and external tools

CI uses VSTest TRX reports and per-shard logs, uploaded as `testresults-*` artifacts.
The local helper prints the path to its ignored `TestResults/local/` log. Report the exact selection, outcome
and skipped prerequisites when recording verification; do not infer success from
a build or from test discovery alone.

Some integration tests need Python packages, GDS tools or solver runtimes. CI setup
is defined in `.github/actions/setup-test-tools/`; use the relevant fixture's
requirements locally. `LUNIMA_TEST_PYTHON3` selects the interpreter used by tests.
Headless UI coverage does not replace native Windows/macOS/Linux desktop checks.

`McpProcessJourneyTests` starts the built `CAP.Desktop.dll` as `lunima mcp` and drives a
design journey over stdio. `UnitTests` includes a build-only project reference to
`CAP.Desktop`, so `python3 scripts/run_tests.py McpProcessJourney` builds the host in
the matching test configuration automatically. When using `dotnet test --no-build`,
build `UnitTests/UnitTests.csproj` first. The test is skipped when that build output
is missing and fails when it carries a different `CAP.Avalonia` build than the tests (stale).
`.github/workflows/NativeProcessTests.yaml` builds it and requires the class to execute on
Linux, both macOS runners and Windows.

## Opt-in Docker provisioning freshness journey

Run `py scripts/run_meep_provisioning_e2e.py` on Windows, or
`python3 scripts/run_meep_provisioning_e2e.py` on Linux/macOS, from the repository root.
It requires the selected .NET SDK, Python, a working Linux Docker engine capable of
privileged Docker-in-Docker containers, and registry access for `docker:29-dind`
and `python:3.12-alpine`. Missing prerequisites **fail** the command; a skip is not acceptance.

The launcher takes the shared test lock, creates a uniquely named disposable daemon,
binds its API only to a random loopback port, and verifies a random daemon label.
The test independently checks that label and an empty inventory before provisioning.
All scenario Docker commands are pinned to this daemon with a fresh temporary client
configuration, clearing inherited context/TLS/Buildx overrides.
Never set the `LUNIMA_DOCKER_TEST_*` variables manually against a personal
daemon: production cleanup enumerates all `lunima-meep` tags. The outer engine only
pulls the daemon image and creates/stops/removes the named fixture daemon and its
anonymous volumes; it never prunes or force-removes images/containers. Privileged
containers must be permitted by the host's policy. An interrupted launcher may leave
its uniquely named daemon behind; stop and remove only that fixture by name.

`MeepImageDockerJourneyTests` is both Slow and Heavy and explicitly skips without
the launcher identity. Default desktop selections exclude it. The launcher selects
only this class, uses the shared bounded test helper (600-second build/test timeout),
and refuses success without an executed passing test. Logs and
`TestResults/local/meep-provisioning.trx` retain counts, server information, tags and timing.

The tiny fixture copies every production `MeepImageIdentity.CopiedScripts` name and
uses the real `DockerFdtdSMatrixService.EnsureImageAsync` and real subprocess runner.
Only `fdtd_field_helpers.py` changes between versions. Python executes that copied
helper inside each container; an old running container remains responsive through
the update. An unchanged context issues only an inspect, with no build invocation.
After the old container stops, another changed build removes obsolete fixture tags
while a foreign reference remains executable. LF/CRLF identity stays covered by
`MeepImageIdentityTests`; `FdtdDockerContextShippedTests` still rejects any unlisted
production COPY input. Once `fdtd_setup.py` joins the production list, this fixture
copies it automatically. This is provisioning evidence only: no Meep physics,
customer discoverability, screenshots or independent customer acceptance is claimed.

See [the recorded isolated run](testing/meep-provisioning-e2e.md) for execution evidence.

## CI test pipeline

`.github/workflows/xUnitTests.yaml` runs the suite on GitHub Actions in four parts:

| Job | What it does |
|-----|--------------|
| `🧭 Select test shards` | Decides which shards this run needs (`scripts/ci/select_test_shards.py`). |
| `🧪 <shard>` | One job per shard on its own runner: build (in the background while the tools the shard needs install), one `dotnet test --filter` process. |
| `🧮 Shard partition check` | Lists the tests each filter selects and fails unless every test is in exactly one shard (`scripts/ci/check_test_shards.py`). |
| `🔍 xUnit Tests` | The required status check. Green when every selected shard and the partition check passed, or when the change needed no tests. |

**Shards** are defined once in `scripts/ci/test-shards.json`: `fast-*` (`Category!=Slow`) and
`slow-*` (`Category=Slow`), split by namespace (and, for `UnitTests.Integration` and
`UnitTests.UI`, by class-name prefix). A new top-level namespace automatically falls
into `fast-rest` / `slow-rest`. Slow UI classes (`UnitTests.UI.*` with `Category=Slow`) always
run alone in `slow-ui` — mixing them with other classes in one process deadlocked the Linux
runner. Inside a shard, tests run serially (`xunit.runner.json`). To check the partition
locally after a build: `python3 scripts/ci/check_test_shards.py` (it only lists tests, it does
not run them).

**Shard sizing.** The PR wall time is the slowest shard plus ~20 s for the selection and
aggregation jobs. Every shard pays a fixed setup of ~2.5 min (checkout, .NET, NuGet cache,
restore ~40 s, then the ~1.5 min build running in parallel with the test-tool install of
~1–1.5 min). The tool setup caches the KLayout/NGSpice `.deb` files per runner image
version, because the Ubuntu mirror sometimes trickles them for 2+ min. Splitting therefore
only pays while a shard's test step is well above that setup; aim for a test step of ~3 min
or less on a pull request (≈ 5 min per shard, ≈ 6 min wall). Keep the total at **12 shards or
fewer**. The account runs at most 20 jobs at once, and a PR also starts the partition check,
6 architecture jobs and the web smoke. A 14-shard trial left two shards waiting ~2–3 min for
a runner, which cost more than the split saved. To find
what to move, download the `testresults-<shard>` artifact of a recent run and sum the TRX
durations per namespace or class. When a shard grows past the budget, split it by namespace
or class prefix, give every new filter its complement in the remaining shard, and let the
partition check prove it.

Measured on PR runs before the December 2026 re-split, the two long poles had different
causes: `fast-rest` held ~9,300 tests from every namespace no other shard claimed (Export,
AgentBridge, Analysis, ViewModels, …; ~300 s in total, no single slow class), and `fast-ui`
was dominated by `ResponsivenessBudgetTests` (~107 s for 23 tests) plus the `UI.Flows`
journeys (~87 s). Both ran ~5.5–6 min of tests after ~3.5 min of sequential build and tool
setup. They are now split into `fast-export-agentbridge-solvers` and `fast-rest`, and into
`fast-ui-responsiveness`, `fast-ui-flows` and `fast-ui`. `fast-integration` is split the same
way into `fast-integration-examples-logic` and `fast-integration`. To stay within 12 shards,
`slow-export` and `slow-agentbridge-routing-components` (~1 min of tests each on a PR) became
one shard, `slow-export-agentbridge-routing-components`.

**Heavy tests.** Tests that take ~25 s or more carry `[Trait("Category", "Heavy")]` in addition
to their other traits. Pull requests skip them (`&Category!=Heavy` is appended to every
filter). Pushes to `dev` and `main`, release tags (also `Build_Exe.yaml`), the nightly
schedule (02:30 UTC, on `dev`) and manual `workflow_dispatch` runs execute the full suite.
Tag a new test Heavy when its TRX duration is ≥ ~25 s (`scripts/report_slowest_tests.py`).

**Test impact selection on PRs.** The changed paths (`git diff HEAD^1 HEAD` of the PR merge
commit) decide what runs:

- *Docs-only* paths (`docs/**`, root `*.md`, `.claude/**`, `.github/*.md`, issue templates,
  `Makefile`, `.agent.toml`, `run.sh`, `LICENSE`, `.gitignore`) need no tests, unless a test
  source names the file as a string literal, in which case everything runs. A PR that only
  touches docs-only paths gets a green check without running any shard.
- *Narrow rules* (`narrowRules` in `test-shards.json`) run a subset. Today there is one: other
  workflow files (e.g. `Build_Exe.yaml`) run only `fast-rest` and
  `fast-export-agentbridge-solvers`, where the tests that read workflow files live. The
  partition check fails if that stops being true.
- *Everything else* runs every shard. That includes all code, `UnitTests/**`, `*.csproj`,
  `Directory.Build.*`, `examples/**`, PDK JSON files, localization JSON, `scripts/**` and
  this workflow. All test code sits in one assembly that references every production
  project, so a code change can affect any shard.

When in doubt the selection runs everything. Each push to `dev` runs the full suite
including Heavy, so anything a PR run skipped is caught right after merge.

### Architecture guardrails on macOS

`.github/workflows/architecture.yaml` runs the `Shared test lock` and `Local architecture
hooks` jobs on Linux, Windows and macOS. macOS runners often queued 15 min or more, so pull
requests run only the Linux and Windows legs; pushes to `dev`/`main`, the nightly schedule
(02:45 UTC, checking out `dev`) and manual runs add macOS. GitHub reads `schedule` triggers
only from the default branch (`main`), so this nightly starts running after the first
`dev` → `main` release that contains it. None of these jobs is a required check (the rulesets
require only `🔍 xUnit Tests`).

## Packaged-app smoke

`scripts/smoke_published_app.py <app-binary>` starts the binary a user downloads from a
sandboxed copy of its bundle, with a sandboxed HOME/XDG/APPDATA. It checks `agent tools`,
that the bundle holds every design in `examples/examples.json` plus the ISA samples, the openEBL
scripts and the Python helper scripts (`mode_solve.py`, `parse_pdk.py`), `get_design_summary` on
a shipped design and one `simulate` run. Every stdout must be
pure JSON. `Build_Exe.yaml` runs it on each artifact before upload; osx-x64 runs through
Rosetta 2 and is skipped with a warning when Rosetta is missing.
`PackagedAppSmoke.yaml` runs the same publish scripts (`scripts/publish_desktop.sh`,
`scripts/build_macos_bundle.sh`) and the smoke on PRs that touch packaging. Locally on
Linux: `bash scripts/publish_desktop.sh portable linux-x64 /tmp/lunima` then
`python3 -I scripts/smoke_published_app.py /tmp/lunima/Lunima`.
`UnitTests/Architecture/Packaging/ShippedHelperScriptsTests` fails when production code resolves a
`scripts/…` path that `CAP.Desktop.csproj` does not publish (dev-only tools are allow-listed there).
