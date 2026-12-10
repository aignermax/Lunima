# Unfinished: Passive network fields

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

`result.Gates` lists every gate in topological order, with raw complex input, bias
and output fields and their powers. `PrimaryOutputs` contains unconnected gate
output ports; intermediate gate outputs remain readable in `Gates`. All powers
are mW and fields sqrt(mW), at one coherent wavelength and shared phase reference.
No thresholds or restored bits are used.

## Physical scope

- Connected gate ports retain both optical flow directions and all actual gate transfers.
  The global optical graph is validated before any field propagation or gate result.
  Unassigned, unwired gate ports and unused intermediate ports are matched loads.
  A wire on an unassigned gate port is rejected. All declared biases remain explicit.
- Real splitter and crossing components retain their actual S-matrix coefficients,
  including phase, reflection and crosstalk. A pin with multiple wires is unsupported,
  including inside gates; no field is silently copied onto multiple wires.
- Ordinary and wrapper-internal wires use `ConnectionLossCalculator.Compute`, the
  same geometry, propagation, bend and excess-loss source as `PowerBudgetCapture`.
  Loss is evaluated at the requested wavelength, independently of cached display
  loss. `OpticalConnectionSnapshot` supplies coherent propagation phase and the
  existing effective-index fallback. No geometry means the existing zero-length,
  zero-loss connection convention. Gate-internal physics retains the isolated
  snapshot contract.
- Registers, combinational cycles, optical feedback, gain, field-dependent models,
  chiplet links, electrical wires and mismatched imported endpoints fail explicitly.
  The optical flow graph includes gate internals and intermediate components; the Boolean tracer's
  straight-through simplification is not used to erase their physics.
- A gate may contain unconnected electrical contacts only when they have no
  numeric or formula transfer entries. This supports the Demo phase shifter's
  static phase slider. Electrical control simulation remains unsupported.
- Results carry `Source = "generic"`: configured passive models with matched
  boundaries, not measured/foundry-qualified levels or a cascadability verdict.
  The existing wavelength interpolation/fallback and numerical passivity tolerance
  apply; this feature introduces no new optical coefficients or decision thresholds.

## Full-adder acceptance blocker

The **unchanged** `examples/Logic Gate Full Adder.lun` is not an optical DAG.
At **1550 nm**, the Demo PDK crossing model (`CAP-DataAccess/PDKs/demo-pdk.json`,
source **generic**) contains reflection `S(port 3 out, port 3 in) = -0.01`
at each of these persisted component/port IDs:

- `Waveguide Crossing_1506 / port 3`
- `Waveguide Crossing_1507 / port 3`

A persisted, frozen waveguide joins those ports. Its nonzero complex transmission
`t` applies in both directions. The concrete directed cycle is:

```text
1506.port3.in --(-0.01)--> 1506.port3.out
             --(t)-----> 1507.port3.in
             --(-0.01)--> 1507.port3.out
             --(t)-----> 1506.port3.in
```

The crossing's through coefficient is `0.978 exp(i*pi/4)` and cross-axis coupling
is `0.02`. Even without cross-axis coupling, the two reflections already create
feedback. Component identifiers and port names above are persisted; runtime GUIDs
are also emitted by the reproduction test. The regression pins both reflection
entries and the actual connecting wire, then asserts an explicit unsupported-cycle
exception and no successful/partial result.

The Product Owner confirmed on 2026-12-10 that coefficients and the example must
remain unchanged and that a forward-only approximation is **not authorized**.
The full-adder completion criterion, finite outputs for every gate of that network,
and therefore full acceptance of #1685 remain **blocked**. A green rejection test
documents the limitation; it does not satisfy that criterion. A feedback-capable
solver or validated approximation requires separate scope.

## Headless verification

`PassiveNetworkSnapshotTests` covers a three-gate half-power chain, the contrasting
restored Boolean answer (synthetic 0.3 threshold), tiny nonzero levels, a shipped
1x2 MMI at explicitly configured zero insertion loss, a quadrature coupler,
coherent biases, route loss/phase, nested frozen-path dispersion, and detached
snapshot reuse. Validation tests cover cycles, direct fan-out, registers,
nonlinearity, exact finite fields, matched unused ports, electrical isolation and
cancellation. Existing isolated passive and logic/truth-table tests are retained.

```powershell
py scripts/run_tests.py PassiveNetwork --timeout 240 --lock-timeout 60
py scripts/run_tests.py PassiveNetworkFullAdder --timeout 180 --lock-timeout 60
```

Use `python3` on Linux/macOS. No UI, MCP tool, hardware access, or shipped-example
modifications are part of this slice.

Recorded on Windows, 2026-12-10:

- `dotnet build Connect-A-Pic-Core/CAP-Core.csproj --nologo -v q -m:1` passed
  with a 180-second timeout (existing repository warnings).
- The combined filter for `PassiveNetwork`, `PassiveGate`, `TruthTable`,
  `LogicGateModel`, `LogicNetwork`, `Analysis.Snapshots`,
  `ArchitectureRepositoryManifest` and `WavelengthInterpolator` passed **523/523**
  with a 300-second timeout. Log:
  `TestResults/local/tests-20261210-103643-43748.log`.
- After tightening unused-port alias validation, the final `PassiveNetwork|PassiveGate`
  filter passed **52/52**, including all **18 new network cases**, with a 240-second
  timeout. Log: `TestResults/local/tests-20261210-103801-47164.log`.
- The Full Adder test is a passing **unsupported-cycle reproduction**, not successful
  network evaluation. Full acceptance remains blocked as described above.
- Linux/macOS, Slow/Heavy tests and the complete suite were not run locally.

PR review follow-up on Windows, 2026-12-10:

- Gate internals and both wire directions now participate in the global optical
  traversal. Isolated matrix validation is shared with the single-gate evaluator.
- Connected-port regression: two individually acyclic generic gates, attenuated
  by 0.5 in field with 0.1 reflection at each connected port, fail explicitly with
  no result. Both endpoint orientations are covered; removing the driver reflection
  yields a supported acyclic network with analytically checked output power.
- Logical cycles remain unsupported even with completely attenuated transfers.
- The combined filter listed above passed **529/529** after these corrections.
  Log: `TestResults/local/tests-20261210-111349-49208.log`.
- The PR title and description are marked **Unfinished:**. Full-adder completion
  remains an acceptance blocker requiring separately agreed solver scope.
