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
- Registers, combinational cycles, gain, field-dependent models, chiplet links,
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
