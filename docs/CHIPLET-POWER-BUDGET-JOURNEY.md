# Chiplet power-budget journey: blocked

Issue #1643 / PR #1672 is **not an accepted positive journey**. The tests
characterize two blockers using the real registered headless MCP tools.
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

Per the PO's fallback instruction, retain the exact blocker reproduction rather
than count an empty budget as success. A positive fixture first needs an approved
way to accommodate and connect the receiver, plus a same-chiplet receiver path
for the unchanged-path control.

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
