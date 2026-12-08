# Chiplet power-budget journey: blocked

Issue #1643 / PR #1672 is **not an accepted positive journey**. The tests
retain the two original controls and characterize an additional authoring blocker using the real registered headless MCP tools.
A green characterization test must not be interpreted as passing the original
misalign / align / attenuate / save-reload acceptance criteria.

## Reproduction

1. `load_example` with `{"name":"Logic Gate Across Two Chiplets.lun"}`.
2. `power_budget` with `{}` returns no paths, a null weakest path, and the warning
   `No source-to-receiver path above the transmission floor was found.`
   The test also checks that the loaded leaf matrices do not contain inner-loop
   nonlinear connections. No launchers or detectors are added to this example.
3. In a fresh session, `load_example` with
   `{"name":"Two Chiplets - Edge-Coupler Link.lun"}`.
4. Call `place_component` with:

   ```json
   {
     "type": "Photodetector",
     "pdk": "Demo PDK",
     "name": "budget_receiver",
     "attach_to": "Receiver Chiplet.b_wg_b0",
     "pin": "in",
     "gap_um": 5
   }
   ```

   The tool returns an error: `No free spot for this component on the chip.`
   The regression test requires this exact refusal and unchanged components,
   connections, and receiver die outline.

The receiver die spans x=310..540 µm and y=-25..44 µm (230 × 69 µm).
Its downstream port is at x=515 µm. The Demo PDK detector is 70 × 55 µm;
with a 5 µm attachment gap its right edge would be x=590 µm, outside the die.
The registered die authoring tools do not expose a resize operation.
The shipped examples and production code remain unchanged.

## Outstanding acceptance

The PO approved a temporary outline adaptation, exercised below. Receiver connection remains blocked by ownership handling; the same-chiplet receiver control and positive proof remain outstanding. Empty budgets do not count as success.

The intended follow-up is a **hybrid MCP/service integration journey**: real MCP
load, authoring, `power_budget`, save and reopen; nested-source power settings on
the temporary persisted model; and the existing `ChipletAlignmentService` for
Align. Nested-source settings and Align remain explicit MCP coverage gaps.
Full MCP acceptance is unmet.

Loss-sum checks, link-model loss, misalignment deltas, restored alignment,
fixed-threshold failure after −10 dB attenuation, weakest-path identity, and
report equality after native save/reload remain unverified in this journey.
Receiver sensitivity and required margin must be recorded as synthetic test
inputs, not hardware specifications, when that positive fixture is implemented.

## Approved adaptation attempted: a second authoring blocker

The PO-authorized temporary native copy was exercised through registered
`load_example`, `save_design`, `open_design`, `place_component`,
`create_connection` and `power_budget` tools. The new
`ChipletPowerBudgetAdaptedFixtureTests` is a **negative characterization**, not
completion of the positive hybrid MCP/service integration journey.

Exact adaptation: receiver `Die.WidthMicrometers` 230 → 500 and
`Die.HeightMicrometers` 69 → 300. Origin and offsets stay unchanged: the outline
becomes x=310..810 µm, y=-25..275 µm. No other persisted field is edited; the test
restores those two dimensions on its in-memory copy and requires deep equality
with the original capture. It verifies stable component identifiers across reopen (runtime GUIDs are regenerated) and
both link endpoints remain (310, 9.5) µm. Shipped files are never written.

With the same 5 µm attachment request documented above, placement now succeeds:
the 70 × 55 µm detector starts at x=520 µm and fits completely inside the outline.
However, it remains a top-level component rather than a receiver-die child.
The four existing connections remain unchanged: **the requested attachment
creates no connection despite reporting success**. An explicit follow-up:

```json
{
  "from_component": "Receiver Chiplet",
  "from_pin": "b_wg_b0",
  "to_component": "budget_receiver",
  "to_pin": "in"
}
```

returns `A waveguide cannot cross a die edge; link dies through edge couplers (link_dies).`
The report still has no receiver paths and null weakest path. This failure occurs
before save/reopen of the instrumented design, so it is an authoring/ownership
failure, not evidence of report persistence failure. The original two negative
controls remain unchanged.

The production failure was reported to the PO before expanding scope. No
production resize/ownership tool, example rewrite, runner-timeout change, or
fabricated positive assertion is included. The unexecuted remainder is still:
receiver/control paths owned by the appropriate die, independent loss oracle and
path sums, crossing-only misalignment degradation, service Align recovery,
−10 dB attenuation across a fixed synthetic threshold, weakest receiver, and
native report/identity roundtrip. No claim is made about nonlinear unsupported
results in the loaded logic example. No independent customer acceptance is
available; #1643 remains incomplete and Stage 2 stays gated.
