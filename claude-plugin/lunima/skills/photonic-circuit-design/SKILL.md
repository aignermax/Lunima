---
name: photonic-circuit-design
description: Design, route, simulate and verify a photonic integrated circuit with the Lunima MCP tools — from an empty chip or an existing .lun file to a checked, simulated, saved design. Use for MZIs, ring filters, splitter trees, switch fabrics and any component-level PIC work.
---

# Photonic circuit design with Lunima

Lunima runs headless behind the `lunima` MCP server: the same routing, S-matrix simulation and design
checks as the desktop app. Units are **µm** (positions are a component's **top-left corner**), angles
are degrees counter-clockwise, powers are linear relative to a unit laser (dB = 10·log10).

## Workflow

1. **Start**: `new_design`, `open_design {path}`, or `load_example {name}` (omit the name to list examples).
2. **Pick parts**: `list_component_types {filter, pdk}`. It returns the footprint, pins (offset from the top-left corner and facing), parameters, and whether the active process allows the part. Prefer one PDK per chip.
3. **Floorplan**:
   - Use `get_floorplan` to see free areas.
   - Use `find_free_space {width, height, near_x, near_y}` to get spots where a block fits.
   - Leave about 100–200 µm between parts that will be wired, so the router can bend.
4. **Place**: `place_component {type, x, y, rotation_deg, name}`.
   - Give every part a short `name`. You can use it as an id afterwards.
   - An occupied spot is refused with a hint; `nudge=true` accepts the hint.
5. **Wire**: `create_connection {from_component, from_pin, to_component, to_pin}`.
   - Every call waits for the router and returns `length_um`, `loss` and `blocked`.
   - Without pin names, the closest free facing pins are used.
6. **Light**: `set_light_source {id, enabled, wavelength_nm, power, power_mw}` (`power` is normalized 0..1, `power_mw` the laser's absolute output, default 1 mW). A source with `enabled=false` is an **output**. Mark the input coupler on and each output coupler off.
7. **Simulate**:
   - `simulate` returns per-output `power_db` and `transmission_db`, plus absolute `powerMw` / `powerDbm`. `open_ends` shows light escaping through unwired pins, which usually means a missing wire.
   - Then `sweep_parameter {id, parameter}` for phase/coupling transfer curves, and `sweep_spectrum {start_nm, end_nm}` for spectra (extinction ratio, FSR).
8. **Check**: `validate_design {min_severity: "problem"}` runs DRC-lite (width, spacing, bend radius per PDK process), overlaps and process checks. Fix every problem. Hints such as open fiber pins are often intended.
9. **Look**: `screenshot` (whole design or a µm region) shows the routed layout with the power overlay.
10. **Save**: `save_design {path}`. Export with `export_gds` (Nazca script plus GDS) and `export_netlist` (gdsfactory YAML, SAX, Verilog-A).

## Faster: whole designs and port-relative placement

- **Whole circuit in one call:** `apply_design {design: {instances, connections}, clear: true}`.
  - Each instance has a pose (`x`, `y`, `rotation_deg`) or is placed against an earlier part (`attach_to: "split.out1"`, `pin: "in"`, `gap_um`).
  - Instances also take `parameters` and a `light_source`.
  - The call is atomic: if one part fails, nothing changes.
  - A gdsfactory netlist YAML (`text` or `path`) is accepted too.
- **No coordinate maths:** `place_component {type, attach_to: "<part>.<pin>", pin: "<own pin>", gap_um}` turns the part to face the pin and wires it.
- **Many wires at once:** `connect_bundle {connections: [{from, to}]}` routes them together and reports the skew.
  - `match_lengths {connection_ids: ["a.out1", "a.out2"]}` adds meanders until the lengths are equal. Use it for MZI arms and phased arrays.
- **Understand a part:** `describe_component_type {type}` shows where its light goes. A 3 dB coupler, for example, gives −3 dB to both outputs with a 90° phase offset.
- **Tune:** `optimize {parameters: [{id, parameter}], objective: {maximize_ratio: ["bar", "cross"]}}` searches the parameters and applies the best values.
- **Chip I/O:** `add_fiber_array {ports: ["dev.in1", "dev.in2"], coupler: "Grating Coupler", side: "west"}` places a 127 µm-pitch row of couplers and wires it.
- **Try something risky:** wrap the steps in `batch {steps, atomic: true}`. It is undone on failure.
- **Connections across sessions:** address a connection by an endpoint such as `"a.out1"`. GUIDs change when a design is reopened.

## Fixing problems

- **Blocked wire** (`blocked: true`, `failure_reason`): move a part with `move_component {id, dx, dy}`, or call `suggest_fixes {connection_id}` and then `apply_suggestion {id: "s1"}`. Crossing wires can be cut with `list_cut_candidates` and `insert_crossing`.
- **High loss**: look at `loss.bends_db` and `min_bend_radius_um` in `list_connections`. Give the router more room.
- **Mistakes**: canvas edits are undoable with `undo`; user PDK definition saves are not.

## Verify, do not assume

- After each design step, re-read the state (`get_component`, `list_connections {blocked_only: true}`) instead of trusting the plan.
- A passive circuit can never output more power than it receives. A sum of outputs above the injected power means a modelling error, so report it.

## Repairing a user component

Keep the user's read/fix/preview goal throughout the loop. Call
`get_component_source {id}` for one placed instance, or
`get_component_source {type, pdk}` for a library definition. Inspect `source_scope`,
`source_available`, backend, pins/widths, and diagnostics. Missing source is not an
invitation to infer it from the function name.
Check `pin_diagnostics` for existing recovery errors (pin, axis, position and limit)
even before the first write. `diagnostics_available` covers these and the last write attempt.
Inspect `diagnostics.findings` after each write and subsequent read: `pin_name`,
`message`, `is_error` (error versus warning), and nullable one-based source `line`.
Locations refer to `diagnostics.attempted_code`; generated/ambiguous declarations
may have no line. A corrected preview clears these findings. Saving with findings
does not imply FDTD readiness. Attempt diagnostics are session-only and remain the
last attempt after undo/redo, so compare the attempted and current source.

Send complete replacement `code` with the same selector to `set_component_source`.
The editor preview and process/pin validation run before commit. On rejection,
read again: original source remains, while diagnostics describe the attempted code.
A bundled definition requires the normal editor fork path first. Definition writes
save the managed user PDK immediately and preserve siblings; they are not undoable.
Instance writes preserve port names, require an unlocked unrotated/unmirrored leaf,
are undoable, and need `save_design` for `.lun` persistence. Do not put source writes
in `batch`. Use the reported persistence state rather than assuming a design was saved.

Loaded instance source is readable but does not execute in automatic canvas previews.
After reviewing it, an authorized `set_component_source` call with the complete code
validates it and enables previews for that exact snapshot in the current session.
Saving and reopening never carries this execution authorization into the new design.
Pin kind, polarization and port role are preserved with the override geometry.

No paid solver is needed for this loop. Customer automation is currently disabled;
do not report the independent customer retry as accepted merely because tool tests pass.
