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
  cycles fail explicitly. Unconnected electrical contacts are permitted only when
  their model rows, columns and formula endpoints have no transfers; they are not
  electrical drives. Numeric passivity uses a maximum singular value of at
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
solution. [Automatic passive network traversal](PASSIVE-NETWORK-EVALUATION.md)
adds real wiring and splitter evaluation with the same matched-boundary assumption.
Amplifiers, registers, MCP reports and UI are outside these APIs.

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
