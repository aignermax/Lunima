# Isolated passive gate fields

`CAP_Core.Analysis.LogicAnalysis.PassiveGateEvaluation.PassiveGateSnapshot` evaluates
one isolated group through the existing `OpticalCircuitSnapshot` and `SMatrix` solver.
It does not classify logic or restore optical levels. `LogicGateModel` and normalized
truth tables retain their existing behavior.

Call `Capture(group, inputs, outputs, biases, wavelengthNm, token)` on the thread
that owns the design, with exclusive access for the duration of capture. Capture
copies the interface, component definitions and frozen route physics without
materializing group pins. `EvaluateAsync(inputFields, biasFields, token)` copies
the supplied dictionaries before scheduling all matrix reconstruction, validation
and solving on the thread pool. The snapshot can be reused concurrently after
the live design is changed or disposed. There are no live component references or
live model delegates in the worker data.

## Units and assumptions

- Complex fields are in **sqrt(mW)**; absolute power is **|field|² in mW**.
  For example, `new Complex(0, Math.Sqrt(0.1))` is 0.1 mW at +90 degrees.
- All input and bias fields are coherent at the specified positive integer
  wavelength in nanometers, with a shared phase reference at the exposed ports.
  Component phase and frozen-route propagation phase are retained. The existing
  wavelength interpolation and nearest-sample fallback rules apply; this API does
  not create new wavelength calibration data. Route dispersion uses the existing
  captured model or the solver's generic effective-index fallback.
- Every exposed port must be assigned exactly once as input, output or bias.
  All declared inputs and biases require explicit values on every solve, including
  zero. Other unexposed ports and output incident fields are zero: **matched loads**.
  External connections outside the captured group are excluded.
- Fields and their squared magnitudes must be finite. Names are case-sensitive;
  missing, unknown, duplicated, aliased or disconnected boundary specifications fail.
- Only optical, linear, passive, acyclic flow graphs are accepted. Parameter-only
  formulas are evaluated on private data. Field-dependent formulas (including
  normalized switching models), registers, gain, malformed paths and feedback
  cycles fail explicitly. Numeric passivity uses a maximum singular value of at
  most one, with `1e-12` floating-point tolerance, not an optical threshold.
- The existing iterative solver runs enough steps for the verified acyclic graph,
  with no absolute convergence cutoff that could erase a low field. Cancellation
  is checked before capture, during preparation and after solving; canceled work
  never returns partial outputs. Individual numeric library operations such as
  matrix factorization are not interruptible, but their results are discarded if
  cancellation was requested.
- `PassiveGateResult.Outputs` contains immutable named complex fields and absolute
  powers. `Source` is **generic**. These are model results, not measured hardware
  levels or a claim that a logic gate is cascadable.

Passing one output field as the next snapshot's input preserves loss and phase
for a **matched feed-forward control**. It is not a general reflective-network
solution. Network traversal, fan-out budgeting, amplifiers, registers, MCP reports
and UI belong to later slices.

## Headless evidence

`PassiveGateSnapshotTests` uses independent analytic coupler equations for
1 mW, 0.1 mW, a nonzero low level, 1e-24 mW and zero. Two coherent inputs exercise
different phases and explicit bias amplitudes. A frozen internal route checks
propagation phase and a tiny field that an absolute convergence cutoff would lose.
The tests also check captured-state isolation and concurrent reuse.

`PassiveGatePersistenceTests` writes two grouped couplers to a temporary native
`.lun` file using `NativeGroupCapture` and `NativeDesignFileStore`, then reloads
with `NativeDesignCodec` and `NativeGroupLoader`. Stage A's raw complex output is
passed explicitly into B. Each stage has power transmission 1/2, so the final
power is input/4. The pinned inputs are 0.01 mW and 1 mW. The fixed **illustrative**
threshold is 0.3 mW: the high input ends at 0.25 mW despite the ideal Boolean
lookup chain returning true. The low input remains nonzero at 0.0025 mW despite
ideal lookup returning false. The threshold is a synthetic test choice, not a
receiver specification. This journey does not claim inter-stage connection or MCP
coverage.

`PassiveGateValidationTests` covers invalid specifications and nonfinite fields,
nonfinite model transfers, field-dependent models, private parameter-only formula
evaluation, gain, feedback, missing physics, registers and cancellation.

### Persisted connected cascade

`PersistedPassiveCascadeTests` constructs a temporary outer `Cascade` containing
two nested passive coupler stages A and B, a separate explicit coupler splitter,
and two unity-through output components. All couplers use through coefficient
`t = 1/sqrt(2)` and cross coefficient `k = i/sqrt(2)`; the unity components have
coefficient 1 and introduce no additional phase or loss. The real straight frozen
paths join A → B (100 µm), B → splitter (150 µm), splitter → `reference` (200 µm),
and splitter → `lossy` (1200 µm). Endpoint coordinates agree with route geometry.
Each route has 20 dB/cm propagation loss, no bends, and generic effective index
2.45 at 1550 nm. No dispersion or reflected loads are modeled.

The fixed input fields are `exp(i*0.67)` and `0.1*exp(i*0.67)` sqrt(mW), giving
1 mW high and 0.01 mW nonzero low. `biasA`, `biasB`, and `biasSplit` are explicitly
zero sqrt(mW). Unexposed stage outputs and all external outputs are matched loads
with zero incident fields. The source label is `generic`, without hardware
certification. The fixed illustrative decision threshold is **0.1 mW** on both
outputs, chosen before solving; it is synthetic, not a receiver specification.

The independent analytical oracle, with length L in µm and loss α in dB/cm, is:

```text
H(L, α) = 10^(-α*L/(10000*20)) * exp(-i*2π*2.45*L/1.55)
E_split = E_in * t² * H(100,20) * H(150,20)
E_reference = E_split * t * H(200,20)
E_lossy     = E_split * k * H(1200,20)
P_reference = P_in/8 * 10^(-0.9/10)
P_lossy     = P_in/8 * 10^(-2.9/10)
```

For high input the powers are 0.10160381452051241 mW (pass) and
0.0641076729989206 mW (fail). For low input both are exactly 1/100 of those
values, remain nonzero, and fail the threshold. Complex fields and powers are
checked independently before and after the native journey. Summed output power
is less than power incident on the splitter; input power is not duplicated and
neither stage restores Boolean levels.

The journey uses `NativeGroupCapture` → `NativeDesignFileStore.WriteAsync` →
`ReadAsync` → `NativeDesignCodec.Parse` → `NativeGroupLoader.LoadGroups`.
Each model version is captured once at the outer group with `PassiveGateSnapshot`
and solved as a connected circuit, with no intermediate field injection. Results
are compared by stable endpoint names, not runtime pin GUIDs. The reopened model
must retain two nested groups and all four frozen connections.

Only the saved `lossy` branch propagation loss is then changed to 40 dB/cm,
written and reopened again. Its field ratio must be `10^(-2.4/20)` with **zero
phase change**, since geometry and effective index are unchanged. Its high power
becomes 0.036890115333329816 mW; `reference` remains identical. Removing that
saved connection and reopening must yield zero at `lossy` while preserving
`reference`. Thus an absent route cannot masquerade as the intact result.

This complements the isolated/manual-handoff tests and normalized Boolean proofs.
It covers a supported acyclic passive boundary only; unsupported physics retain
the existing explicit rejection tests. Automatic network traversal, chiplet-link
cascading, failure-depth reporting and MCP remain later slices. Shipped examples
and desktop surfaces are untouched. Customer automation is disabled and no
independent acceptance is claimed.

Verification for the connected cascade on Windows, 2026-12-09:

- `dotnet build UnitTests/UnitTests.csproj --no-restore --nologo -v q -m:1`
  passed with 0 errors and 453 repository warnings, `DOTNET_PROCESSOR_COUNT=2`,
  and a 300-second timeout. Log: `TestResults/local/cascade-build.log`.
- The command below passed **486/486**, with zero failures or skips, including
  both new input-level cases. Log: `TestResults/local/tests-20261209-140344-474660.log`.
- The initial cold `PersistedPassiveCascade` run reached its 300-second limit
  during compilation after NuGet transport retries; no tests ran in that attempt.
- Diff review, `git diff --cached --check`, and
  `py scripts/check_source_size.py --staged` passed (new source: 171 lines).
- Full PR CI, Slow/Heavy tests, and Linux/macOS execution remain unverified locally.

```powershell
py scripts/run_tests.py --filter 'FullyQualifiedName~PassiveGate|FullyQualifiedName~TruthTable|FullyQualifiedName~LogicGateModel|FullyQualifiedName~LogicNetwork|FullyQualifiedName~Analysis.Snapshots|FullyQualifiedName~NativeDesignFileStore|FullyQualifiedName~ComponentGroupSerialization' --timeout 300 --lock-timeout 60
```

Focused local commands (Windows; replace `py` with `python3` on Linux/macOS):

```powershell
py scripts/run_tests.py PassiveGate --timeout 300 --lock-timeout 60
py scripts/run_tests.py --filter 'FullyQualifiedName~PassiveGate|FullyQualifiedName~TruthTable|FullyQualifiedName~LogicGateModel|FullyQualifiedName~LogicNetwork|FullyQualifiedName~Analysis.Snapshots|FullyQualifiedName~ArchitectureRepositoryManifest' --timeout 300 --lock-timeout 60
```

The helper builds the affected .NET projects and retains the standard Slow/Heavy
exclusions. The full suite and cross-platform runs remain CI responsibilities;
local focused results do not imply they passed. Customer automation is disabled
for this core-only slice; no screenshots or customer acceptance claim apply.

Recorded on Windows, 2026-12-09:

- `dotnet build Connect-A-Pic-Core/CAP-Core.csproj --nologo -v q` passed
  (240-second timeout, 0 errors; 157 repository warnings).
- The combined focused command above passed **488/488**, including **28 new
  cases**, with zero failures or skips. Detailed local log:
  `TestResults/local/tests-20261209-091446-63476.log`.
- Mutation check: temporarily restoring the default absolute convergence epsilon
  caused `FrozenRouteRetainsPropagationPhaseAndTinyFields` to fail with a lost
  `5e-13` output amplitude. The zero-cutoff implementation was restored before
  the successful combined run.
- `git diff --check` and the staged source-size guard passed; every new source
  file is below 250 lines. No dependencies were introduced.
- Normal-suite CI for baseline `f84fa774af323cfd4a6c977c1bc27ed440bf62c5` was
  [still running](https://github.com/aignermax/Lunima/actions/runs/48257082545)
  when checked; the baseline
  [architecture guardrails passed](https://github.com/aignermax/Lunima/actions/runs/48257082551).
  Neither is evidence for this change's PR head. Full-suite PR CI, Slow/Heavy
  coverage and Linux/macOS execution remain unverified locally.

### Review follow-up: process fixture startup budgets

The Windows review run reached the local helper's 900-second overall deadline.
Its log also recorded failures in the GDS comparison and Windows batch CLI
process-lifetime fixtures: a success invocation exceeded five seconds, and a
700 ms timeout expired before the controlled Python child published its PID.
An isolated rerun reproduced the success failure; a standalone Python startup
with standard-library imports took 5.57 seconds on the fully loaded host.

These fixtures now allow 30 seconds for successful shell/interpreter startup
and completion, ten seconds for deliberate timeout cases, and a 45-second
outer guard. The child watchdog and sleeping descendants last 60 seconds, beyond
the service deadlines and outer guards. Success, timeout, cancellation, PID
retirement and descendant retirement assertions remain mandatory. The GDS
closed-stream case additionally requires a marker written after both output
streams close, so terminating a child before it exercises that state cannot pass.
Production process deadlines and optical evaluation code are unchanged.

The follow-up `dotnet build -m:1 --nologo -v q` passed with zero errors and
454 repository warnings. The focused command below passed **8/8**, without skips
(log `TestResults/local/tests-20261209-145356-533484.log`). Earlier 300-second
combined and 180-second focused attempts exhausted their overall budgets;
a diagnostic run completed and identified startup-deadline failures, not a
stuck test. These incomplete/failed attempts are not passing evidence.

```powershell
py scripts/run_tests.py --filter 'FullyQualifiedName~GdsComparisonProcessLifetimeTests|FullyQualifiedName~ClaudeBatchCliLifetimeTests' --timeout 600
```

The snapshot/persistence/logic selection also passed **486/486**, without skips
(log `TestResults/local/tests-20261209-145836-511496.log`):

```powershell
py scripts/run_tests.py --filter 'FullyQualifiedName~PassiveGate|FullyQualifiedName~PersistedPassiveCascade|FullyQualifiedName~TruthTable|FullyQualifiedName~LogicGateModel|FullyQualifiedName~LogicNetwork|FullyQualifiedName~Analysis.Snapshots|FullyQualifiedName~NativeDesignFileStore|FullyQualifiedName~ComponentGroupSerialization' --timeout 600
```

The normal local selection (`py scripts/run_tests.py --timeout 1800`, unchanged
Slow/Heavy exclusions) was started with a larger diagnostic budget, then stopped
under sustained 100% host CPU after the product owner advised against further
runs under unchanged load. Log: `TestResults/local/tests-20261209-150402-491908.log`.
This run is **incomplete: verification blocked by host load**, not passing
full-suite evidence. No unrelated process was stopped, and the repository's
normal helper/QA timeouts were not increased. Full CI on the follow-up commit
and Linux/macOS coverage must be checked separately.

### Second review: verification remains blocked

The review of `39a85b397a89ee90a56ef0f72db968d45d8bf793` again returned
exit 124 from the normal `.agent.toml` command, `python scripts/run_tests.py`
(900-second helper deadline; 1800-second outer command deadline). The retained
log is `TestResults/local/tests-20261209-151835-557160.log`. It contains a
30-second `McpProcessJourneyTests` failure awaiting the first `initialize`
response, with empty stderr, followed by further test activity. There is no
completed suite summary. This is a startup timeout plus an incomplete suite,
not evidence of an optical assertion failure or proof of a server deadlock.

During follow-up diagnosis on 2026-12-09, three one-second Windows processor
counter samples were 99.94%, 99.94%, and 100%. In accordance with the product
owner's instruction against unchanged-load retries, no additional local build
or .NET test run was started. No process belonging to another task was stopped.
The local gate remains **verification blocked by host load**; causality of the
MCP startup timeout remains unproven. No timeout or test exclusion was changed.

CI evidence for the same head is more specific:

- [fast-rest passed](https://github.com/aignermax/Lunima/actions/runs/48321660472/job/148365654063).
- The native process workflow, which requires the MCP journey to execute,
  passed on [Windows](https://github.com/aignermax/Lunima/actions/runs/48321660614/job/148365536096),
  [Linux](https://github.com/aignermax/Lunima/actions/runs/48321660614/job/148365535518),
  and [Intel macOS](https://github.com/aignermax/Lunima/actions/runs/48321660614/job/148365536145).
  The macOS arm64 job was cancelled, so coverage is incomplete.
- [fast-integration failed during tool setup](https://github.com/aignermax/Lunima/actions/runs/48321660472/job/148365654235):
  Ubuntu 26.04 could not locate the `klayout` apt package, including after the
  mirror fallback (exit 100). Tests in that shard did not execute. Saved local
  diagnostic: `TestResults/local/review-fast-integration.log`.

The blocking review is not resolved by these partial successes. Once host
capacity is available, first run `py scripts/run_tests.py McpProcessJourney
--timeout 300 --lock-timeout 60`, then the focused snapshot/persistence/logic
selection above and the normal `py scripts/run_tests.py`, serially. Full CI also
needs a successful integration setup and completion of the cancelled platform.
