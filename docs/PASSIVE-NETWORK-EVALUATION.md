# Passive network fields

`CAP_Core.Analysis.LogicAnalysis.PassiveNetworkEvaluation.PassiveNetworkSnapshot`
automatically evaluates a captured network of persisted logic gate groups and
intermediate passive optical components. It reuses `PassiveGateSnapshot` for gate
physics. It does not change `LogicGateModel`, normalized simulation or truth tables.

## Calling contract

On the design's owning thread, with exclusive read access:

```csharp
var snapshot = PassiveNetworkSnapshot.Capture(components, connections, 1550, token);
var fields = snapshot.PrimaryInputs.ToDictionary(pin => pin, _ => Complex.One);
var biases = snapshot.BiasInputs.ToDictionary(pin => pin, _ => Complex.Zero);
var result = await snapshot.EvaluateAsync(fields, biases, token);
```

The example explicitly launches **1 sqrt(mW) at every independent primary pin**
and leaves every bias dark. Choose these fields for the experiment; there is no
automatic unit-power bias. Keys are `LogicPinRef(GateId, PinName)`, using the same
wrapper/group path convention as `LogicNetworkAssembler`. Primary inputs are
physical launch ports, even if several carry the same Boolean signal name. Giving
each such port 1 sqrt(mW) requires independent 1 mW launches; this is not power
split from one laser.

Capture freezes model definitions, roles, endpoints and wire coefficients without
materializing pins, rerouting or modifying matrices. `EvaluateAsync` copies both
field dictionaries synchronously, then reconstructs and solves private models on
the thread pool. Snapshots can be reused concurrently after live edits. Cancellation
throws and never publishes partial gate results. Numeric-library operations may
finish before observing cancellation, but their results are discarded.

`result.Gates` lists every gate in logical topological order, with raw complex input, bias
and output fields and their powers. `PrimaryOutputs` contains unconnected gate
output ports; intermediate gate outputs remain readable in `Gates`. All powers
are mW and fields sqrt(mW), at one coherent wavelength and shared phase reference.
No thresholds or restored bits are used.

## Physical scope

- The fields are the exact steady state of the whole linear network: every component,
  gate-internal and wire coefficient enters one single-hop matrix M, and
  (I - M) x = b is solved by LU factorization through `TransitiveSMatrixCalculator`,
  the same solver as the main simulation. Reflections, crossing crosstalk and other
  optical feedback are summed to all orders; nothing is truncated or dropped. A lossless
  loop exactly on resonance has no steady state and fails with
  `NonConvergentCircuitException`. Transfers from a launch port to a primary output
  above unit magnitude are rejected as fabricated energy.
- Large systems use a sparse coefficient matrix and exact block substitution in
  strongly connected component order, with pivoted LU inside each feedback block.
  Within large blocks, equations `x_i + a_ij x_j = b_i` are substituted exactly
  into their consumers before LU; every eliminated field is reconstructed afterward.
  Only exact unit diagonals with one dependency qualify, avoiding small-pivot division.
  The partition uses exact nonzero coefficients, without a magnitude cutoff.
  All feedback terms remain in the solve; the original global residual, singularity,
  passivity and energy checks still apply. Permuted complex block systems are
  regression-tested against a full dense LU solve, including reconvergence,
  self-feedback and isolated nodes; resonant and energy-fabricating loops still fail.
- Logical order and cycle checks are separate from the optical solve. Gate B depends on
  gate A when light leaving an output of A reaches an input or bias of B through wires
  and supported signal paths of intermediate components. Every nonzero splitter or
  coupler branch orders its consumer, including unequal taps, regardless of amplitude
  or phase. Same-port reflections and gate internals are never logic wiring.
  A cycle in that graph fails before solving or publishing fields, even with zero biases.
- Crossing semantics are captured from the existing crossing catalog function or the
  persisted `TemplateName = "Waveguide Crossing"`. The latter also supports crossings
  with custom, uncatalogued export functions. A declared crossing must have four ports
  with exactly one antiparallel partner per port (angles differ by 180 degrees modulo
  360). Only those axes order gates; all reflection and crosstalk coefficients still
  enter the exact optical solve, even if they exceed the through coefficient.
- Other intermediate components conservatively treat **all** non-reflection transfers
  as signal paths. Their port graph must be two-sided (bipartite after identifying each
  port's incoming/outgoing flows): splitters, combiners, two-port links and two-bank
  couplers are supported without a strength cutoff. An odd port cycle, including a
  dense undeclared four-port crossing, is ambiguous and throws `NotSupportedException`
  naming the component. It never falls back to choosing the strongest path. Models
  with additional inter-bank parasitics may conservatively acquire extra dependencies;
  models with intra-bank coupling may be unsupported. Explicit general-purpose port
  role metadata is outside this API's current scope.
- A wired gate input that no gate output reaches at all (its wire ends at an open port,
  e.g. a grating coupler) fails with a message naming the gate pin and the component
  pin. Launching into open component ports is not modelled; unwired gate inputs are
  the launch ports. A resonant-loop failure names the components and gates of the loop.
- Unassigned, unwired gate ports and unused intermediate ports are matched loads.
  A wire on an unassigned gate port is rejected. All declared biases remain explicit.
- Real splitter and crossing components retain their actual S-matrix coefficients,
  including phase, reflection and crosstalk. A pin with multiple wires is unsupported,
  including inside gates; no field is silently copied onto multiple wires.
- Ordinary and wrapper-internal wires use `ConnectionLossCalculator.Compute`, the
  same geometry, propagation, bend and excess-loss source as `PowerBudgetCapture`.
  Loss is evaluated at the requested wavelength, independently of cached display
  loss. `OpticalConnectionSnapshot` supplies coherent propagation phase and the
  existing effective-index fallback. No geometry means the existing zero-length,
  zero-loss connection convention.
- Cross-chiplet facet links use the existing captured Gaussian coupling model at the
  requested wavelength. The facet overlap replaces on-chip route attenuation and phase;
  edge-coupler component insertion loss remains in the component matrices.
- Registers, combinational cycles, gain, field-dependent models,
  electrical wires and mismatched imported endpoints fail explicitly. Every component
  and gate matrix must be passive (largest singular value at most 1 within floating
  point tolerance).
- A gate may contain unconnected electrical contacts only when they have no
  numeric or formula transfer entries. This supports the Demo phase shifter's
  static phase slider. Electrical control simulation remains unsupported.
- Results carry `Source = "generic"`: configured passive models with matched
  boundaries, not measured/foundry-qualified levels or a cascadability verdict.
  The existing wavelength interpolation/fallback and numerical passivity tolerance
  apply; this feature introduces no new optical coefficients or decision thresholds.
- The single-gate `PassiveGateSnapshot.EvaluateAsync` keeps its feed-forward contract;
  only the network evaluation accepts feedback inside and between gates.

## Shipped full adder

The **unchanged** `examples/Logic Gate Full Adder.lun` is not an optical DAG. At
**1550 nm** the Demo PDK crossing (`CAP-DataAccess/PDKs/demo-pdk.json`, source
**generic**) reflects `S(port 3 out, port 3 in) = -0.01`, and a frozen waveguide joins
`Waveguide Crossing_1506 / port 3` and `Waveguide Crossing_1507 / port 3`, so light
bounces between the two crossings. Crossing crosstalk (0.02) also couples signal lines
in both directions. The exact solve includes these paths; no coefficient or example is
changed or suppressed.

With 1 sqrt(mW) at every independent primary input and every bias, traversal finishes
and all 32 gates have finite raw levels, for example `H1SUM1.Y = 0.801943 mW`,
`H2SUM.Y = 0.444228 mW`, `H2CARRY.Y = 0.453578 mW` and `OROUT.Y = 0.331949 mW`.
`PassiveNetworkFullAdderTests` prints every gate output and pins 15 of them (relative 1e-6). These are raw levels of a
generic model with independent launches, not a statement that the adder works as logic.

## Headless verification

`PassiveNetworkSnapshotTests` covers a three-gate half-power chain, the contrasting
restored Boolean answer (synthetic 0.3 threshold), tiny nonzero levels, a shipped
1x2 MMI at explicitly configured zero insertion loss, a quadrature coupler,
coherent biases, route loss/phase, nested frozen-path dispersion, and detached
snapshot reuse. `PassiveNetworkSplitterTests` captures the shipped 1x2 MMI at
90/10, 10/90 and 73/27, checks driver-before-consumer order and analytical complex
fields/powers, reverses wire endpoints and enumeration, and rejects a loop closed
through the weak branch without publishing a result. `PassiveNetworkTopologyTests`
also covers ambiguous undeclared models, malformed crossing axes and crossing
through transmission weaker than crosstalk. `PassiveNetworkValidationTests` covers the analytic Fabry-Perot
result of reflections at connected gate ports (s / (1 - rA rB)), a lossless resonant
loop failing without a result, logical cycles (also fully attenuated), direct fan-out,
registers, nonlinearity, exact finite fields, matched unused ports, electrical
isolation and cancellation. Existing isolated passive and logic/truth-table tests are
retained.

```powershell
py scripts/run_tests.py PassiveNetwork --timeout 300 --lock-timeout 60
```

Use `python3` on Linux/macOS. No UI, MCP tool, hardware access, or shipped-example
modifications are part of this slice.

## Failure-depth and weakest-point report

`PassiveLogicReport.PassiveLogicReportSnapshot.Capture` captures the same network
and detached `TruthTableSnapshot` inputs. `EvaluateAsync` uses the existing
`LogicGateModel` lookup for ideal expectations and the exact passive network solver
for raw fields. No physical output is restored to a Boolean level.
Within one report, the existing solver's exact closure is calculated once and
applied to each launch vector and extinction control. Matrix coefficients and
solver checks are identical to individual evaluations; both use the exact
feedback-block solve described above.

The caller supplies a finite list of distinct named-signal vectors, a sourced
low/high complex field for **every physical primary port**, every bias field, and
an explicitly sourced positive reference power in mW. `AllCombinations(maximum)`
enumerates the distinct named signals only if the caller's bound permits it.
Shared signal names share bits, not optical power. The returned report retains
these assumptions, every evaluated vector, possible/evaluated counts and an
`Exhaustive` flag. Sampled results never establish exhaustive correctness.

Threshold conversion is an explicit **generic assumption**:
`T_mW = stored_normalized_threshold * reference_power_mW`. The reference represents
the physical power assigned to a normalized output level of one; it need not equal
the actual launch power. Normalized extraction does not establish that calibration.
This API does not silently reinterpret normalized thresholds as measured detector
sensitivities. The explicit reference must be chosen by the experiment owner.

For each output and vector, the margin is `10 log10(P/T)` for expected one and
`10 log10(T/P)` for expected zero. Classification preserves the lookup convention:
one passes at equality, zero **fails** at equality. Zero output power has negative
infinite margin when one is expected and positive infinite margin when zero is
expected. There is no artificial power floor. Empty expected-bit classes are null,
not zero-valued measurements. Consumers serializing IEEE infinities must choose an
explicit representation; the core record does not fabricate finite dB values.
The existing solver's passivity, residual and numerical-zero tolerances still
apply; the report adds no further truncation or normalization.

Depth counts gates, starting at one for primary gates; wires, crossings and splitters
do not increment it. Reconvergent paths use the longest predecessor depth. The
first failure and weakest output are over the evaluated vectors only. Ties for
weakest output are resolved by ordinal gate/pin name. Multiple ideal drivers at
one input are unsupported because no Boolean combining rule has been specified.
Cancellation, invalid topology and solve failures throw without a partial report.

Every numeric result is a `ReportValue<T>` with `Source = generic` and an explicit
assumption, including reference power, complex fields, thresholds, depths, coverage,
control results and contribution losses. These are configured models, not foundry
qualification. No coefficient or hardware limit is introduced.

Cause evidence is deliberately bounded:

- For expected-zero failures, a control sets low primary launches to exact zero
  while preserving all high launches, biases and model coefficients. A failure
  cured by this comparison is attributed to finite-extinction zero-level creep.
  The control output power is retained; an absent control entry means not evaluated.
- A unique scalar path without coherent sums or feedback additionally provides
  an additive coefficient-loss breakdown, checked against the exact output power.
  Its largest loss category can establish splitter fan-out (including the stored
  branch insertion loss), wire or link loss. Gate/other attenuation remains unknown.
  The launch must itself meet the output threshold; otherwise attenuation alone
  does not explain the deficit. No loss-removal counterfactual is applied to a
  multipath network: changing loss there can also change interference and resonance.
  An empty `SinglePathLossDb` means no qualifying path proof, not zero network loss.
- Coherent cancellation, intrinsic gate extinction, ambiguous multipath causes and
  unproven combinations remain `unknown/mixed`. In particular, a high expected-zero
  output alone does not prove extinction creep. Contributions do not imply causality.

The contribution inventory records each directed wire/link and splitter branch;
reverse directions are separate entries, **not losses to add together**. Chiplet
loss is `-20 log10(ChipletEdgeCouplerCoupling.FieldFactor(...))`, included once in
each direction. Component insertion loss remains distinct. Coherent multipath
inventories are not an additive power budget.

Headless analytic checks cover chain depth/attenuation, wire-loss removal, finite
launch extinction, real splitter fan-out, exact zeros, missing classes, reference
conversion, named-signal coverage, snapshot isolation, cancellation and cycles.
The two-chiplet fixture compares the report to both the existing model and the
independent Gaussian formula at a 5 µm gap and 1.5 µm offset (generic assumptions).

```powershell
py scripts/run_tests.py PassiveLogicReport --timeout 300 --lock-timeout 30
```

### Unchanged 4-bit adder experiment

`UnchangedFourBitAdderReportsMeasuredSampleBaseline` loads the shipped
`Logic Gate 4-Bit Adder.lun` and its actual connections without modification.
The file's SHA-256 is
`a6be7d39bc3c077385bc1c9093e8310f93a08d5ef8c9a8c272285297467e6a43`.
It evaluates all-low and all-high vectors for A0–A3, B0–B3 and Cin: **2 of 512**
combinations, not exhaustive coverage. The generic experiment uses 1550 nm,
independent coherent primary fields of zero/one sqrt(mW), unit bias fields,
and a 1 mW normalized reference with the stored thresholds. These are explicit
test assumptions, not calibrated launch powers or receiver specifications.

The heavy test prints the measured first failure depth, weakest output and margin,
and representative failing gates. Its assertions require a completed report with
344 outputs and a failure; they deliberately do not prescribe a target depth.

```powershell
py scripts/run_tests.py UnchangedFourBitAdderReportsMeasuredSampleBaseline --include-expensive --timeout 1800 --lock-timeout 30
```

**Measured baseline, 2026-12-10: completed and passed.** The unchanged journey
produced all **344 output reports**, with two samples per output, in **42.1307317 s**
on the Windows worker (20:53:26–20:54:08 CET). These are measurements, not targets:

| Quantity | Measured result |
|---|---|
| First failure depth | **1** |
| Weakest output | **`T0H1N313.Y`** |
| Weakest margin | **−21.20793522976733 dB** |
| Evaluated coverage | **2 / 512**, all-low and all-high; not exhaustive |
| Representative depth-one failure | `T0H1N1A1.Y`, all-high margin **−3.13420598175582 dB** |
| Cause at that representative output | **unknown/mixed**; no unsupported loss attribution |

Every reported number retains its generic source label and assumption. The depth
applies to the stated launches, reference and stored thresholds, not calibrated
hardware or unevaluated input combinations. The test asserts completion and the
existence of failure, without fixing the measured depth or margin as a target.

Evidence: `TestResults/local/tests-20261210-205316-37776.log` and
`UnitTests/TestResults/adder-final-review.trx` (outcome `Passed`). The TRX records
the measured output above. It was captured through the unchanged repository
helper, retaining its lock, processor cap and timeout, with an additional logger:

```powershell
py -c "from scripts import run_tests as r; original = r.run; r.run = lambda command, environment, timeout: original(command + ['--logger', 'trx;LogFileName=adder-final-review.trx'], environment, timeout); raise SystemExit(r.main(['UnchangedFourBitAdderReportsMeasuredSampleBaseline', '--include-expensive', '--timeout', '1800', '--lock-timeout', '30']))"
```

Earlier 300-, 900- and 1800-second runs did not complete and remain non-passing
evidence. Profiling located the dense global LU factorization and incremental
sparse closure construction as bottlenecks. Exact feedback-block substitution,
unit-diagonal equation reduction and MathNet bulk sparse construction now allow
completion. The transfer graph has 14,440 nodes, including a 5,784-node feedback
component; no feedback coefficients, shipped design or physical models were
changed. Regression tests compare the algebra with full dense LU, reconstruct
internal fields and retain resonant-loop and energy-fabrication rejection.

Review-correction verification on Windows:

- `dotnet build -m:1 --nologo -v q`: succeeded, zero errors (621 warnings);
  log `TestResults/local/review-final-build.log`.
- `py scripts/run_tests.py --filter 'FullyQualifiedName~PassiveLogicReport|FullyQualifiedName~PassiveNetwork|FullyQualifiedName~PassiveGate|FullyQualifiedName~GateViewClassificationSnapshotSlicing|FullyQualifiedName~LightCalculation|FullyQualifiedName~VerticalSliceConvention' --timeout 600 --lock-timeout 30`:
  **590 passed**, zero failed/skipped; log `TestResults/local/tests-20261210-205249-8552.log`.
- `py scripts/run_tests.py LogicAnalysis --timeout 600 --lock-timeout 30`:
  **490 passed**, zero failed/skipped, including normalized logic-model and
  truth-table tests; log `TestResults/local/tests-20261210-205417-34076.log`.
- The separate Heavy journey above passed. Source-size and diff checks passed.
  The full default suite and Linux/macOS were not rerun for this correction.

### QA timeout investigation (2026-12-10)

The broad review run at `77ac1414` exhausted the helper's 900-second execution
budget (`TestResults/local/tests-20261210-190513-60564.log`). Its minimal log
contained no assertion failure and did not identify a hanging test. A diagnostic
run kept the same `Category!=Slow&Category!=Heavy` filter, processor setting,
shared lock and 900-second limit, adding normal console verbosity and VSTest
`--blame-hang-timeout 120s --blame-hang-dump-type none`. It recorded **6,418 passed
tests**, no reported failures and continuing progress up to the overall timeout;
the inactivity detector did not fire. Evidence:
`TestResults/local/tests-20261210-192120-18952.log`. This establishes an insufficient
overall budget on this worker, not a failing report assertion or proof of host
overload. Neither incomplete run counts as a pass.

Automated QA now explicitly allows 1800 seconds for the same selection, plus a
600-second shared-lock wait and cleanup headroom in the outer 2700-second limit.
The helper's local default stays at 900 seconds. Runner regression tests verify
the unchanged filter, processor cap, local default and nested QA budgets. This
did not include the separate Heavy adder measurement; its subsequent completed
measurement is recorded above.

Verification on Windows after the budget correction:

- `dotnet build -m:1 --nologo -v q`: succeeded, zero errors and two existing browser
  warnings (CA1822 and unlinked native WebAssembly references).
- `py -m unittest scripts.tests.test_run_tests scripts.tests.test_run_tests_lock`:
  18 passed.
- `py scripts/run_tests.py --filter 'FullyQualifiedName~PassiveLogicReport|FullyQualifiedName~PassiveNetwork|FullyQualifiedName~PassiveGate|FullyQualifiedName~VerticalSliceConvention' --timeout 300 --lock-timeout 30`:
  100 passed, zero failed/skipped; log `TestResults/local/tests-20261210-193739-42224.log`.
- `python scripts/run_tests.py --timeout 1800 --lock-timeout 600` (the QA command):
  **11,681 passed, 12 skipped, zero failed**, exit 0. Reported test duration:
  **16 minutes 53 seconds**, exceeding the old 15-minute execution budget.
  Log: `TestResults/local/tests-20261210-193807-18516.log`.
- `py scripts/check_source_size.py` and `git diff --check`: passed.

Slow/Heavy tests and Linux/macOS execution were not included in this verification.
