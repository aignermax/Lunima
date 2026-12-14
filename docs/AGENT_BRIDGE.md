# Agent bridge (MCP)

Lunima can host a small [Model Context Protocol](https://modelcontextprotocol.io) server
inside the running desktop app. An AI agent such as **Claude Code** connects to it and can
then inspect and edit the design that is currently open — list failed (red) connections with
their reasons, move a component, cut wires with crossings, slide crossings, shift waveguide
segments, re-route, take a screenshot of a region, save — while you watch the canvas. Every
edit goes through Lunima's undo history, so **Ctrl+Z** reverts whatever the agent did.

## Headless: no window at all

The same tools also run **without the desktop app**. The `CAP.Desktop` binary (`CAP.Desktop.exe`
on Windows, `Lunima.app/Contents/MacOS/CAP.Desktop` on macOS) starts the production application
on Avalonia's headless platform when its first argument is `mcp` or `agent`: the real
view-models, routing, simulation and rendering (screenshots have real pixels), but no window, no
HTTP socket and no update check.

```bash
# MCP server over stdin/stdout — Claude Code starts it on demand:
claude mcp add --scope user lunima-headless -- /path/to/CAP.Desktop mcp

# One-shot CLI: JSON on stdout, diagnostics on stderr
CAP.Desktop agent tools                                   # every tool + argument schema
CAP.Desktop agent call get_design_summary --design chip.lun
CAP.Desktop agent call move_component '{"id":"mmi1","dx":20}' --design chip.lun --save
CAP.Desktop agent run steps.json --design chip.lun --save out.lun --images shots/
```

A script for `agent run` is a JSON array of `{"tool": "...", "arguments": {...}}` steps (`-`
reads it from stdin); it stops at the first failed step unless `--keep-going` is given. Text
results that hold JSON are printed as JSON; images are written to PNG files and reported by
path. Exit codes: `0` success, `1` a tool reported an error, `2` malformed command line.

The headless session reads a private *copy* of your preferences (PDK libraries, Python
interpreter, routing settings), so nothing it does — recent files, reopen-last-project —
changes the interactive app. Every session starts with an empty design unless `--design` is
given.

### Claude Code plugin

The repository is a Claude Code plugin marketplace (`.claude-plugin/marketplace.json` →
`claude-plugin/lunima/`). The plugin bundles the headless MCP server (started as `lunima mcp`)
and four workflow skills: `photonic-circuit-design`, `gds-layout`, `logic-and-cpu` and
`chiplet-assembly`.

```bash
CAP.Desktop agent install            # writes the `lunima` launcher (~/.local/bin, or %LOCALAPPDATA%\Lunima\bin)
# in Claude Code:
/plugin marketplace add aignermax/Lunima
/plugin install lunima@lunima
```

`agent install --register` instead registers the server directly as `lunima-headless`
(`claude mcp add --scope user lunima-headless -- <path>/CAP.Desktop mcp`). The plugin also honours
`LUNIMA_EXE` (full path of `CAP.Desktop`) when no launcher is on `PATH`.

## Connect Claude Code (one click)

**Settings → Agent bridge (MCP) → Connect Claude Code → Connect.** This turns the bridge on
and runs, for your user account:

```bash
claude mcp remove --scope user lunima        # "not found" is ignored; makes re-connecting idempotent
claude mcp add --scope user --transport http lunima http://127.0.0.1:39271/mcp
```

Start a new `claude` session (or run `/mcp`) and ask, for example: *"Use the lunima tools:
which connections are blocked and why? Repair them."* If the `claude` CLI is not found, the
page says so and shows the same command to paste into a terminal.

Other ways in:

- **Windows installer (MSI):** the *Custom Setup* page has an optional **Connect Claude Code
  (register the Lunima MCP server)** feature, checked by default. After the files are copied it
  runs `CAP.Desktop.exe --register-claude-code` as the installing user: the bridge is enabled in
  that user's Lunima preferences and registered with Claude Code if the CLI is installed (it never
  fails setup if it is not). Uninstall runs `--unregister-claude-code` (best effort); upgrades keep
  the registration. Silent install without it: `msiexec /i Lunima-Setup.msi ADDLOCAL=MainFeature`.
- **macOS (.dmg) and Linux (portable)** have no install step. On start, if the Claude Code CLI
  is installed but `lunima` is not registered yet, Lunima shows a non-modal bar *"Connect Claude
  Code to Lunima?"* with **Connect Claude Code** / **Not now** ("Not now" hides it until the next
  version). It never registers without that click.
- **Manually:** copy the command under *Or run this in a terminal*.

**The bridge must be on while Claude uses it.** A registered but disabled bridge has no
listening socket, so Claude Code gets an immediate "connection refused" (it never hangs). The
connect action always turns the bridge on; the setting is remembered across restarts.

Port: change it (1024–65535) and press **Apply** if 39271 is taken, then **Connect** again so
the registration points at the new port.

Any MCP client that speaks **Streamable HTTP** can connect to `http://127.0.0.1:<port>/mcp`.

## Tools

The bridge's own tools:

| Tool | What it does |
|---|---|
| `get_design_summary` | File name, unsaved flag, component / group / connection / blocked / crossing-piece counts, routing state, undo depth, current editing group/path, selection IDs, tool, workspace and viewport |
| `list_connections` | Every connection: `id`, endpoints as `component.pin`, the top-level start/end component, length (µm), `blocked`, `failure_reason`, `is_crossing_piece`, `locked`, and `loss` (insertion loss in dB: `total_db`, `propagation_db`, `bends_db`, `junctions_db`, `bend_count`, `junction_count`, `min_bend_radius_um`, `waveguide_family` — see BEND-LOSS-MODEL.md). Filters: `blocked_only`, `component` |
| `list_components` | Top-level components and groups: `id`, name, type, position, rotation, group, child count, lock state, bounds. Filter: `name_filter` |
| `move_component` | Move by `dx`/`dy` or to absolute `x`/`y` (µm). Refuses overlapping moves unless `force=true`. Undoable; waits for re-routing and returns the blocked connections |
| `reroute_connections` | Run the router, wait for it, report blocked state (all, or the given `ids`) |
| `delete_component` | Delete a component/group with its connections. Deleting a crossing component restores the two crossed nets. Undoable |
| `delete_connection` | Delete one connection (a crossing piece dissolves its crossing). Undoable |
| `undo` / `redo` | Undo the most recent step of the shared history (the same step Ctrl+Z would undo), or redo it |
| `get_history` | Read bounded undo/redo descriptions and recent editing events, with affected IDs, UTC timestamps, scopes and depths |
| `get_routing_timings` | Phase timings of the last routing pass (`LastRoutingPassTimings`) |
| `screenshot` | PNG of the whole design, or of a µm region (`x`, `y`, `width`, `height`), returned as MCP image content; `width_px` up to 4096 |
| `load_example` | Open a shipped example (e.g. `Logic Gate Counter 2-bit.lun`) as an untitled copy; without a name it lists the examples. Lunima still asks you about unsaved changes |
| `save_design` | Save the open design: to its current file, an absolute `path`, or a bare file name into the examples folder (how repaired examples are persisted). Replacing an existing file outside the examples folder needs `overwrite=true` |
| `get_connection_geometry` | One connection's segments (straights with `straight_index`/`shiftable`, arcs with centre/radius/sweep), pins (position, facing), blocked state, and the components and wires within `radius_um` |
| `list_cut_candidates` | Where a crossing can be inserted: `wire_intersection` (two wires cross; a blocked wire's placeholder line counts) and `pin_guide` (the Cut tool's pin guide lines), with the wire to cut, the wire that would pass through, and whether a crossing fits |
| `insert_crossing` | Cut `connection_id` at `x`,`y` with the PDK crossing (the Cut tool's own command; crossing pieces may be cut too); with `through_connection_id` that wire is re-docked through the crossing's free ports. One undo step |
| `move_crossing_along_axis` | Slide a crossing `delta_um` along its `horizontal` or `vertical` wire (the wire along the axis keeps its route, the other re-routes). Refusals carry the reason. One undo step |
| `shift_segment` | Shift straight `straight_index` of a routed wire perpendicular to itself by `offset_um` (the in-canvas segment-shift handle). Freezes that wire's route. One undo step |
| `suggest_fixes` | For one blocked wire: try repair candidates on the live design, undo each, return them ranked (see below) |
| `apply_suggestion` | Apply suggestion `s1`, `s2`, … of the last `suggest_fixes`. Refused if the design changed since, or if its trial ended with more blocked wires (unless `allow_worse=true`). One undo step (two for `reorder_neighbour`) |

### Current editing context (`get_design_summary`)

Call this before diagnosing or changing a wire: counts and selections describe the
**currently displayed scope**, which may be inside a nested group. Existing summary
fields and their meanings are unchanged. The additional read-only fields are:

- `editing_group`: `{id, name}` for the group being edited, or `null` at the design root.
- `group_path`: ordered `{id, name}` entries from the outermost group to the edited
  group (inclusive); `[]` at root. There is no synthetic root entry. IDs use the same
  component identifiers as `list_components`/`get_component`; duplicate display
  names such as `CELL0` are distinguished by IDs and their ordered ancestor path.
- `selection`: `component_ids`, `connection_ids`, and `frozen_path_ids` arrays for
  selected objects in the displayed scope, including components on editable die
  surfaces at the assembly root. Connection IDs match `list_connections`;
  frozen-path IDs are the model's `PathId`. Empty arrays mean no current selection.
  Each array holds at most 100 IDs; `component_count`, `connection_count` and
  `frozen_path_count` give the full totals and `truncated` is `true` when any list
  was cut.
- `active_tool`: the current interaction mode's enum name, such as `Select`, `Connect`
  or `Cut`; `active_workspace`: the current workspace's enum name, such as `Layout`.
  These reflect the live view-model state, including in the headless application.
- `viewport`: `{zoom, pan_x_px, pan_y_px, width_px, height_px}` from the live viewport.
  Zoom is logical pixels per µm; pan and dimensions use Avalonia logical pixels.
  Canvas coordinates map to viewport coordinates as `screen = canvas * zoom + pan`.
- `unavailable_fields`: names of fields returned as `null` because their host state
  is unavailable. A windowless session has no attached viewport and reports
  `viewport: null`, `unavailable_fields: ["viewport"]`. A session without a main
  view-model also reports `active_tool` and `active_workspace` unavailable. Root
  `editing_group: null` means root scope, not unavailable state.

Each call reads current state, including after document replacement. It does not
change selection, navigate groups, reroute, or add undo history. Use `list_windows`
for app-owned windows/dialogs and `get_log` for logs; neither is duplicated here.
No recursive design export or interaction history is included.

Independent customer acceptance is **pending** (customer automation disabled):
Mirko can identify exactly which scope Peter is editing before diagnosing or
changing a wire. Worker dispatch tests verify state fidelity, not discoverability.

### Reading editing history

Call `get_history {"limit":20}` to reconstruct recent work without changing the document,
the undo/redo stacks or the event log. `undo` and `redo` list the next operation first;
`events` lists the newest retained window in chronological order. Each event has a
monotonic `sequence`, UTC `timestamp`, `action`, `entry`, `undo_depth`, `redo_depth`,
and `scope_after`. Use sequence for ordering; wall-clock time can change.

Entries contain the command's `description`, `kind`, `component_ids`, `connection_ids`,
`edit_scope`, `metadata_status`, and `truncated`. Component IDs, connection IDs and scope path elements are complete GUIDs; component
GUIDs are accepted by the existing bridge lookups. Descriptions retain readable component identifiers.
Scopes run from outermost to innermost group; `[]` means root, `null` means unobserved.
The recorded IDs describe direct command targets and known removed/replaced wires,
not derived routing changes or a complete geometry diff. Move/connect/delete commands
provide metadata, including UI group drags and multi-component deletion. Composite
commands aggregate and deduplicate known IDs; their kind is the shared child kind
or `composite` for mixed kinds. A composite with unsupported child commands reports
`partial_unknown`: its known IDs are incomplete, even if those lists are empty.
Other commands are explicitly `legacy_unknown`: empty ID lists in
these entries do **not** prove that nothing changed. Known ineffective commands are
`no_change`. Commands that throw, refused tool requests and canceled asynchronous
reservations do not produce completed-command events.

Move and group-navigation undo events observe the undo's direct effect separately from
execution. An undo outside the moved component's visible scope, or an enter-group undo
after a direct exit to root, reports `no_change` with empty affected-ID lists. The original
stack entry and its edit scope remain intact; a no-change undo still advances the undo/redo
stacks according to the existing command semantics. Derived route restoration is excluded
from direct-edit metadata.

Events observe the shared production command manager, so UI and bridge edits both appear.
Merged moves remain one undo entry but retain separate execution events. Direct group
navigation produces `enter_group`/`leave_group` events for each crossed level; an undoable
navigation command also produces its command-completion event. Navigation event depths
are measured at the transition; command event depths are measured after stack updates.
New/open and history clearing discard observations and change `history_generation`.
There is no persistence, telemetry, source attribution or new history UI.

Limits: `limit` defaults to 20 and must be an integer from 1 to 100 for **each** list.
The event buffer retains 100 events independently of the existing 100-entry undo cap.
Each identifier list/scope is capped at 100 complete GUIDs; description text is capped at 256 characters;
`truncated=true` flags shortened entry fields (including an event's resulting scope).
`undo_omitted`, `redo_omitted`, and `events_omitted` count retained items outside the requested
window. `events_evicted` and `undo_entries_evicted` expose retention losses since reset.
Limits are also returned as `event_retention_limit`, `identifier_limit`, and `text_limit`.
Issue #1812 did not prescribe numeric thresholds; the product owner approved these
technical bounds, including the requirement that IDs remain complete.

Independent customer acceptance is **pending**: Mirko reconstructs Peter's recent
move/delete/undo sequence without guessing (rungs 0/3, #537 E/G4). Customer automation
is disabled; worker tests are not evidence of discoverability or customer acceptance.

Authoring — build a design from nothing (all undoable):

| Tool | What it does |
|---|---|
| `new_design` / `open_design` | Start an empty untitled design, or open a `.lun` file by path (waits for routing) |
| `list_component_types` | The loaded PDK libraries: type name, PDK, category, footprint, pins (local offset from the top-left corner, facing angle, domain), tunable parameters, and whether the active process allows it. Filters: `filter`, `pdk`, `category` |
| `place_component` | Place a type with its top-left corner exactly at `x`,`y`, rotated `rotation_deg` counter-clockwise; refuses an occupied spot unless `nudge=true`; optional display `name` (usable as id). Returns the component with absolute pin positions. Supersedes the assistant's centred variant |
| `create_connection` | Wire `from_component`[`.from_pin`] to `to_component`[`.to_pin`]; without pin names the closest free facing pair is used. Waits for routing; returns length, loss, blocked + reason. Supersedes the assistant's variant |
| `get_component` | One component: type, PDK, pose, every pin's absolute position / facing / wired-to pin, parameters, light-source settings. For a cell, each pin also names the inner gate pin and the logic `signal` it carries; `pins=signals|connected|free` filters large cells |
| `rotate_component` | Rotate by 90/180/270° counter-clockwise; refused when locked or the rotated footprint collides |
| `set_parameter` | Set a tunable parameter by name (e.g. `splitting_ratio`) or slider number, clamped to its range |
| `set_light_source` | Laser on (input) / off (output), `wavelength_nm`, `power` (normalized 0..1), `power_mw` (absolute laser output power in mW, default 1 mW = 0 dBm; the source emits `power` × `power_mw`); `mark_as_source` turns any optical part into a source |
| `place_component` + `attach_to` | Port-relative placement: `attach_to="<component>.<pin>"`, `pin=<own pin>`, `gap_um` — rotation and position are solved so the pins face each other, and the wire is created (`connect=false` to skip) |
| `connect_bundle` | Many wires (`[{from, to}]`) as one undo step, routed in one joint pass; reports each wire plus min/max length and skew |
| `match_lengths` | Equalise the lengths of two or more wires with meanders (the Length Equalisation panel); `target_length_um`, meander radius limits |
| `apply_design` | Build a whole circuit declaratively — Lunima JSON (instances with pose or `attach_to`, parameters, light sources; connections) or a gdsfactory netlist YAML (`instances`/`placements`/`connections`/`routes`; types matched by Lunima name, Nazca or gdsfactory function). Atomic; `clear=true` starts empty. Round-trips `export_netlist format=gdsfactory_yaml` |
| `batch` | Several tool calls in one request; `atomic` (default) undoes the batch's edits when a step fails |
| `describe_component_type` | What a part does, from its own model: transmission (dB, phase) from every input to every output at a wavelength, modelled wavelengths, pins, parameters, Nazca/gdsfactory cell |
| `add_fiber_array` | Bring ports out to a row of couplers at `pitch_um` (default 127) on a side of the device, turned to face it, ordered so wires do not cross, wired as one bundle. Atomic |

Connections can be addressed by GUID or by an endpoint `component.pin` — GUIDs are regenerated
when a design is loaded, endpoints stay stable across sessions.

Analysis — structured results instead of a canvas overlay:

| Tool | What it does |
|---|---|
| `simulate` | S-matrix simulation: enabled sources, every output (a light source with its laser off) with received power (normalized: `power` linear and `power_db`; absolute: `powerMw` and `powerDbm`, each source scaled by its laser power in mW; zero power has `powerDbm: null` because JSON cannot encode negative infinity; `transmission_db` relative to the injected power; phase), `open_ends` where light leaves through an unwired pin, and with `include_connections` the power on every wire. Also refreshes the power overlay (visible in screenshots) |
| `sweep_parameter` | Step one parameter (`id`, `parameter` or `slider`, `from`, `to`, `steps`), simulate each value and return every output's power curve with the values of maximum and minimum power. The parameter is restored afterwards |
| `sweep_spectrum` | Wavelength sweep `start_nm`..`end_nm`: per output the transmission (dB) per sample, maximum/minimum with wavelength, extinction ratio and free spectral range |
| `validate_design` | The Checks tab: DRC-lite per PDK process (width, spacing, bend radius), overlaps, unconnected pins, chip bounds, PDK/process compatibility, chiplet interfaces, die assembly. Each finding with severity (`problem`/`hint`), kind, position and wire; `min_severity=problem` skips hints |
| `power_budget` | Read-only source-to-receiver path margins, itemized component/waveguide/chiplet losses and model provenance. `required_margin_db` defaults to 3; `minimum_transmission` defaults to 1e-8. See the response schema below |
| `cascade_check` | Read-only stage-2 passive logic verdict: failure depth, weakest output, compact per-gate margins, causes, coverage and explicit launch/bias/reference assumptions. See below. |
| `optimize` | Tune parameters (`[{id, parameter, min, max}]`) server-side for `{maximize: out}`, `{minimize: out}` or `{maximize_ratio: [a, b]}` — coarse scan plus golden-section per parameter, repeated `rounds` times; the best values are applied as one undo step |

### `cascade_check` stage-2 verdict

Runs `PassiveLogicReportSnapshot` on the open design, without changing its gates,
routes or normalized simulation. Capture occurs on the document owner; evaluation
runs off-thread with document cancellation. Requires passive linear models and
feed-forward **logic**; the core solves optical feedback exactly. Registers,
nonlinear models, invalid topology, and empty designs return `isError: true` with
an explanation, never a successful partial verdict. Document retirement returns
a cancellation tool error. Request/transport cancellation retains the bridge's
existing cancellation contract: the request is cancelled and no verdict is published.

All inputs are optional. `wavelength_nm` is a positive integer (default 1550).
`input_power_mw` is the high-state power independently launched at **each physical
primary port** (default 1); low-state power is 0. `bias_power_mw` applies independently
to every bias (default 1). All fields have zero phase. Named-signal copies share a
Boolean bit, not a split power budget. These explicit experiment settings do not
inherit canvas laser settings. `reference_power_mw` (positive, default 1) scales
the stored normalized thresholds; it is **not measured receiver sensitivity**.
Receiver selection and dBm inputs are not supported in this slice.

Optional `primary_inputs` entries override high-state power by exact
`gate_id`, `pin_name`, and `power_mw`; unspecified ports retain `input_power_mw`.
Names are those returned in `primary_inputs[].pin` (nested gate IDs use `/`).
Negative/nonfinite powers, unknown ports, duplicate overrides and unknown arguments
are errors. At most 512 overrides are accepted.

The operational bound is 64 exhaustive named-signal combinations. Larger experiments
are rejected, not sampled. The reply reports `evaluated_combinations`,
`possible_combinations` (decimal string to preserve arbitrary integer precision),
`exhaustive`, `sampling`, defaults and every resolved primary/bias field and power.
`outputs` has one compact entry per gate output: pin, depth, normalized/absolute
threshold, expected-zero/one power ranges, worst margins and `dominant_cause`.
Causes come directly from core controls; `unknown/mixed` is preserved.
Per-vector details and coefficient lists are omitted, not sampled.
Responses exceeding 512000 characters return a tool error instead of truncation.
These are adapter resource limits, not physical thresholds.

All model quantities carry `source` and `assumption`; currently these experiments
use `generic` models, with no foundry qualification. Margins use
`{value, state, source, assumption}`: finite values are JSON numbers, while
`positive_infinity`, `negative_infinity` and `undefined` have `value: null`.
A missing expected class is a null `zero` or `one`, never a fabricated margin.
`first_failure_depth: null` means no failure in evaluated coverage, not hardware
signoff. There is no gain or level restoration.

Example call for the unchanged shipped **Logic Gate Full Adder**:

```json
{"name":"cascade_check","arguments":{"wavelength_nm":1550,"input_power_mw":0.25,"bias_power_mw":1,"reference_power_mw":2}}
```

For a synthetic unit-transmission gate `G` with input `X`, output `Y` and stored
threshold 0.5, this call puts the high output exactly on its 1 mW threshold:

```json
{"name":"cascade_check","arguments":{"input_power_mw":0,"reference_power_mw":2,"primary_inputs":[{"gate_id":"G","pin_name":"X","power_mw":1}]}}
```

Response excerpt (remaining fields described above are also present):

```json
{"source":"generic","exhaustive":true,"sampling":"none","weakest_output":{"gate_id":"G","pin_name":"Y"},"weakest_margin_db":{"value":0,"state":"finite","source":"generic","assumption":"10 log10(P/T) for expected one; 10 log10(T/P) for expected zero. Exact zero retains infinity."},"first_failure_depth":null}
```

The equality fixture and Full Adder registry integration test compare against the
core API. Equality passes an expected one; an expected zero at equality fails.

### `power_budget` response schema

Works on a loaded `.lun` in desktop or headless mode, without running `simulate` first.
Arguments are optional finite numbers: `required_margin_db` (dB, default 3) and
`minimum_transmission` (relative power, strictly greater than 0 and at most 1).
The default floor reuses the simulation report's −80 dB dark threshold; it is not
a fabrication qualification limit. An empty design, absent enabled sources,
geometry-only models, field-dependent transmission, or nonzero laser linewidth
produce an MCP tool error explaining the unsupported input.

The result is a text content block containing this JSON object. All fields are required;
numbers are finite and unrounded. Identifiers are scoped to one report, element UUIDs to
the loaded document. `weakest_path` is the minimum-margin entry in `paths`, or `null`.

| Object | Fields and types |
|---|---|
| Report | `required_margin_db: number`, `minimum_transmission: number`, `method: string`, `paths: Path[]`, `weakest_path: Path \| null`, `warnings: string[]`, `link_breakdown: Link[]` |
| Path | `id: string`, `source: string` (component.pin), `detector: string`, `wavelength_nm: integer`, `launch_power_dbm: number`, `total_loss_db: number`, `received_power_dbm: number`, `sensitivity: Detector`, `margin_db: number`, `status: "pass" \| "fail"`, `breakdown: Loss[]` |
| Loss | `kind: "component" \| "waveguide_propagation" \| "waveguide_bends" \| "waveguide_junctions" \| "chiplet_link"`, `element: string`, `element_id: string` (UUID), `loss_db: number`, `source_label: "foundry" \| "literature" \| "generic"`, `source: string` |
| Link | `wavelength_nm: integer`, `contribution: Loss` (one nonzero-transmission chiplet link, deduplicated across directions) |
| Detector | Existing photodetector JSON contract: `responsivityAmpsPerWatt: number`, `darkCurrentNa: number`, `sensitivityDbm: number`, `bitRateHz: number`, `ber: number`, `wavelengthNm: number`, `provenance: "foundry" \| "literature" \| "generic" \| "custom"`, `source: string` |

For every path, `total_loss_db = sum(breakdown[].loss_db)`,
`received_power_dbm = launch_power_dbm - total_loss_db`, and
`margin_db = received_power_dbm - sensitivity.sensitivityDbm`.
`status` is `pass` exactly when `margin_db >= required_margin_db`.
Launch includes both normalized source power and absolute laser mW. Zero-power sources
and paths below the relative transmission floor are omitted, independently of launch power.

`method` is `simple-path; no coherent interference or repeated round trips`:
paths never revisit a flow node, and each component's wavelength-dependent S-matrix
coefficient contributes its power loss, including splitting. Reconverging paths remain
separate; their margins are **not** a coherent total received-power or system-signoff result.
Cycles and wavelength-mismatched receiver assumptions are reported in `warnings`.
Use `simulate` for combined power. Receiver sensitivity retains its reference wavelength,
bit rate, BER and source; no new sensitivity curve is inferred.

Nested groups are transparent. Non-source single-optical-port sinks are interpreted as
receivers, with their PDK process detector description or the labelled generic −20 dBm
receiver assumption. Known, unchanged literature bend presets retain `literature`;
unqualified component/propagation models and modified bend models remain `generic`,
with source descriptions. Loading a PDK never silently promotes its loss data to `foundry`.
Chiplet links use the existing Gaussian gap/offset/mode-mismatch model. No separate fiber
propagation model exists; any modeled fiber/coupler component contributes through its S-matrix.

The shipped **Two Chiplets - Edge-Coupler Link** example has an open waveguide output,
not a detector: its `paths` is empty and `weakest_path` is null, with a warning.
Its chiplet loss is still visible in `link_breakdown`. The shipped **Mach-Zehnder
Interferometer** example contains detectors and returns full path margins.
The tool does not add detectors, mutate routes, or update the simulation overlay.

Exchange — GDS, layout scripts and netlists:

| Tool | What it does |
|---|---|
| `export_gds` | Write the Nazca script (`path` ending in `.py`) and, unless `generate_gds=false`, run it with the configured Python+Nazca to produce the GDS beside it. Reports skipped blocked routes, unresolved crossings and placeholder geometry |
| `export_netlist` | `gdsfactory_yaml` (inline or to `path`), `sax` and `photontorch` Python scripts, or `verilog_a` (modules + top-level netlist + SPICE test bench into a folder). Parametric components export their S-matrix at the current parameter values |
| `analyze_gds` | Read a GDS without importing: library, top-cell candidates with their sub-cell instances, and the layer census (polygons / paths / texts per layer/datatype) |
| `import_gds` | Import a cell like the GDS-import dialog: `explode` (sub-cells become components, abutments and drawn routes become connections) or `black_box`; layer roles as `"layer,datatype;..."`; optional `reroute`, `auto_connect`, `group` |
| `check_foundry_drc` | Sign-off DRC: a foundry KLayout deck (`deck`: a shipped name from `scripts/drc`, e.g. `cornerstone_sin300_drc`, or a `.lydrc` path) on `gds_path` or on the open design (exported first). Every rule with its count, plus markers in the canvas frame with the component they lie on. Needs KLayout (`$KLAYOUT` or on `PATH`) |
| `compare_netlist` | LVS-style: the open design (e.g. after `import_gds`) against a reference netlist (gdsfactory YAML or Lunima design JSON) — component counts per type, wires missing or extra as `Type.pin — Type.pin`, and per-instance wire differences when names match |

Hierarchy and logic — from optical gates to a processor:

| Tool | What it does |
|---|---|
| `create_group` / `ungroup` | Group components into a cell (internal wires move inside; open pins and leaving wires become external pins), or dissolve one level. Undoable |
| `make_gate` | Make a group a logic gate: name external pins as `inputs` (≤ 4), `outputs`, `bias`; the optical truth table is simulated and returned with output powers. Without `threshold` it is put into the widest gap between the output powers (reported with its noise margin). `register=true` for clocked registers. Undoable |
| `rename_signals` | Rename logic signals inside one placed cell (recursively), e.g. `{"S": "S1", "A": "A1"}` — so several instances of one library cell form one network (output names must be unique; same-named inputs merge). Undoable |
| `save_as_prefab` / `delete_prefab` | Store a group or gate in the user's component library (refuses an existing name unless `replace=true`), or remove it. `list_component_types` lists library groups under `groups`; `place_component` places them by name |
| `logic_build` | Build the logic network from the gates and the wires between them (Logic panel → Build): network inputs/outputs, gates, registers, critical-path delay, fan-out warnings |
| `logic_evaluate` / `logic_truth_table` | One input combination, or all 2ⁿ (n ≤ 12 free inputs) as compact bit strings — by default over the named primary outputs; `fixed` holds inputs constant (e.g. `{"Cin": 0}`) |
| `logic_step` | One clock cycle: settle, commit every register, settle again; `reset=true` clears the registers first |
| `isa_run` | Assemble and run a program for the 4-bit learning ISA (docs/ISA.md) in the ISA playground: final ACC/PC/RAM, halt state and a step trace. `photonic=true` executes the operations the built network implements (e.g. ADD on the 4-bit adder chip), with the light's propagation time |

Floorplan and chiplets:

| Tool | What it does |
|---|---|
| `get_floorplan` | Chip bounds, the box the design uses, utilisation (parts with clearance + routed waveguides), dies, and the largest free rectangles |
| `find_free_space` | Top-left spots for a `width` × `height` block, clear of parts and waveguides, nearest to `near_x`/`near_y` first |
| `set_chip_size` | Resize the chip (placement area); not for multi-die assemblies |
| `delete_die` | Delete a die with its parts and links (the die tools above create, bind, move and link dies) |

All other tools of the in-app **AI assistant** (`get_grid_state`, `run_simulation`, `get_light_values`, `inspect_group`, `copy_component`,
`create_group`, `ungroup`, `save_as_prefab`, `clear_grid`, `fit_to_view`,
`get_available_types`) are exposed as well — the tool list is generated from the same
registry, so a new assistant tool appears here automatically. Note that these assistant
tools are not all undoable (e.g. `clear_grid`).

Coordinates are micrometres; positions are a component's top-left corner; angles are degrees
with 0 = +x and 90 = +y (down).

## Reading and repairing component source

`get_component_source` takes exactly one selector: `{ "id": "instance-id" }` or
`{ "type": "component-name", "pdk": "user-pdk" }` (`pdk` is optional for unique types).
It returns `code`, `backend`, `pins` with `width_um`, and `source_scope` (`definition`
or `instance_override`). `source_available: false` explicitly means no stored code;
the tool never invents source from a function name or executes Python on read.

`set_component_source` takes the same selector plus complete replacement `code`.
The backend stays unchanged. Preview and the editor's process/pin checks run before
commit. Preview/validation rejection retains source, identity and PDK bytes. The next read
includes the last bridge attempt's `diagnostics` (`attempted_code`, `accepted`,
`message`, `findings`). Each finding uses the shared editor model: `pin_name`
(null for non-pin failures), `message`, `is_error` (true = error, false = warning),
and nullable one-based `line` in `attempted_code`. Generated or ambiguous pin
declarations have no source line. A successful correction replaces the findings
with an empty array when the checker reports none. Findings do not change the
editor's save-versus-FDTD policy: a saved component can still have pin errors.
Existing recovery pin failures are returned separately as
`pin_diagnostics` (`pin`, `axis`, `position`, `limit`, in micrometers), including
on the first read before any write. `diagnostics_available: false` means neither
recovery failures nor a bridge attempt are available, not that preview passed.
Bridge attempt diagnostics are not persisted and describe the last attempted
write, even after undo/redo; compare `attempted_code` with the current `code`.

- **Definition:** only a uniquely loaded managed user PDK is writable. Saving uses
  the component editor and its validated PDK store, preserving sibling definitions.
  Bundled definitions must first use the editor's normal fork path. The response
  says `persistence: "user_pdk_saved"`; this file save is not canvas-undoable.
- **Instance:** an unlocked top-level leaf gets its own source and geometry; other
  instances and the definition remain unchanged. Preserve pin names and restore
  an unrotated, unmirrored pose before editing. The footprint must fit. `undo` and
  `redo` retain the existing pin objects and restore geometry/model state. Changed
  geometry clears stale S-matrices. `persistence: "design_save_required"` means
  use `save_design` to persist the override in the normal `.lun` file.
- Source writes use the existing bridge admission, authorization and cancellation
  gates. They execute user Python through the configured preview backend. They
  are excluded from `batch`, since definition saves cannot be rolled back there.

Read the source, retain the requested read/fix/preview goal, submit the correction,
inspect diagnostics and re-read. Missing renderers, invalid selectors, failed
previews and validation errors are returned explicitly. No log or window tool is
required. Both definition and instance writes return the shared editor pin findings.
The independent customer retry goal is recorded in
[issue-1783-source-retry.md](testing/issue-1783-source-retry.md); automation is disabled
and customer acceptance has not been claimed.

## Repairing blocked wires

Most red wires in the dense logic examples end at a gate input whose neighbour pin is only
8 µm away (the two inputs of a 2×2 MMI), often coming from 4 µm-pitch splitter outputs:
whichever wire was routed first bent around the other pin and sealed it in
(`failure_reason: contention`). A person fixes that by letting two wires swap order through a
crossing, by sliding crossings, by shifting a waveguide segment, or by nudging a component.
The agent gets the same moves:

1. `list_connections` with `blocked_only=true` — the red wires and why.
2. `get_connection_geometry` on one — its pins, its placeholder line, the wires and components
   around it; `screenshot` of that region to see it.
3. `suggest_fixes` with its id. Lunima generates candidates, tries each on the live design —
   execute → full re-route → measure → undo → put every wire's original route back → re-route —
   and ranks them by **blocked count**, then **crossings added**, then **geometry change**
   (each with `improves`, plus a one-line `summary`):
   - `cut_through`: a crossing where a wire in the way crosses the blocked wire's straight
     placeholder line (or one of its pin guide lines), with the blocked wire routed straight
     through it — the "swap order" fix;
   - `reorder_neighbour`: take out a pin-neighbour wire, let the blocked wire route, then
     reconnect the neighbour so it routes around (two undo steps) — the manual pin-pair swap;
   - `move_crossing`: crossings within 80 µm of the blocked wire's pins slid ±10 / ±20 µm along
     each axis (only moves `MoveCrossingAlongAxisCommand.Validate` accepts);
   - `shift_segment`: the two shiftable straights of pin-neighbour wires (pins within 12 µm)
     nearest to the blocked pins, ±10 / ±20 µm;
   - `nudge_component`: the component (group) at either end moved ±10 / ±20 µm across its pin
     direction, where it does not overlap anything.

   Each trial costs two to three routing passes (≈ 40–60 s on *Logic Gate Counter 2-bit*), so
   the call is bounded by `time_budget_s` (default 240, max 1800) and lists what it did not get
   to (`not_tried`). Every suggestion carries `equivalent` — the direct tool call — so the agent
   can replay or vary it (e.g. a different offset).
4. `apply_suggestion` with `s1` (or your own edit with the direct tools); `undo` reverts it.
5. Repeat for the next blocked wire, then `save_design` with the example's file name (e.g.
   `"Logic Gate Counter 2-bit.lun"`) to persist the repaired example.

Notes:

- The sandbox runs on the open design (only the real joint routing pass knows whether a wire
  routes) and clears the redo history. After every trial it checks that the blocked and crossing
  counts are back where they started; if not, it stops and reports `sandbox_problem`.
- There is no "route this wire through waypoints" tool: the router has no waypoint API (A* goes
  pin to pin; the hierarchical pathfinder's portals are internal). Crossings, segment shifts and
  moves are the supported ways to steer a route.

## Security model

- **Loopback only.** The server binds a socket to `127.0.0.1`, never to a network interface,
  so other machines cannot reach it.
- **DNS-rebinding / browser guard.** Requests whose `Host` is not a loopback name, or that
  carry a browser `Origin` other than a loopback origin, are rejected with `403` — a web page
  in your browser cannot drive Lunima, token or not.
- **No token by default.** Any program running on this computer *as you* can call the bridge
  while it is on. A bearer token would not change much against such a program: it is stored in
  your user preferences (`user-preferences.json` in Lunima's app-data folder), which that same
  program can read. **Require access token** (Settings) turns it on — 256 random bits per
  installation, sent as `Authorization: Bearer <token>`; requests without it get `401`; the
  connect command then includes the header; **Regenerate** invalidates every connected agent.
  Useful on machines shared with other local users, or as defence in depth.
- **Opt-in.** Nothing listens until the bridge is enabled (by you, the connect button, or the
  installer feature you left checked).
- **Undoable edits.** Design edits run as the same undoable commands the UI uses, on the UI
  thread. A connected agent can still replace the open design (`load_example`, `clear_grid`)
  and write `.lun` files with `save_design` (it never replaces a file outside the examples
  folder without `overwrite=true`).

## Limits

- Requests are answered with a single JSON body; the optional server-to-client SSE stream
  (`GET /mcp`) is not offered (`405`), which the MCP spec allows. No sessions.
- Routing always routes all nets jointly; `reroute_connections` with `ids` only scopes the
  report.
- Tool calls run on the UI thread one after another; long routing passes are awaited off
  the UI thread (the UI stays responsive) and time out after 5 minutes with
  `routing_complete: false`. `suggest_fixes` can therefore occupy the bridge for minutes.

## Implementation notes

`CAP.Avalonia/Services/AgentBridge/` (vertical slice, DI via `AddAgentBridgeFeature`):

- `Transport/` — loopback `TcpListener` HTTP/1.1 server (`McpHttpServer`), request parser,
  `/mcp` endpoint with the Host / Origin gates and the optional token check.
- `Protocol/` — JSON-RPC 2.0 + MCP `initialize`, `ping`, `tools/list`, `tools/call`.
- `Tools/` — one class per tool, the `AgentToolCatalog` (bridge tools + assistant-registry
  adapters, marshalled to the UI thread), and the `AgentDesignSession`. `Tools/Repair/` holds the
  repair tools: `Cut/` (cut spots via the Cut tool's `ManualCrossingCandidateFinder`,
  `CutAtPoint` + `RouteThroughCrossingCommand`, crossing slides), `Geometry/` (geometry,
  segment shift), `Suggest/` (candidate generator, sandbox, route snapshot, ranking).
- `Registration/` — `ClaudeCliLocator` (PATH first, then the native / npm install locations;
  finds the Windows npm `claude.cmd`), `ClaudeCodeRegistrar` (runs `claude mcp …` through
  `ProcessLaunchFactory`, 30 s timeout per call), `ClaudeCodeConnector` (enable + register) and
  the installer switches `--register-claude-code` / `--unregister-claude-code`.
- `Hosting/` — `AgentBridgeHost` (start/stop per settings) and the UI dispatcher.
- `Headless/` — the windowless host: `HeadlessAgentProgram` (headless Avalonia platform +
  dispatcher loop), `HeadlessAgentSession` (production container over a preferences copy),
  `AgentCliCommand` / `AgentCliRunner` (CLI verbs) and `AgentScript`. `Transport/McpStdioServer`
  is the stdio transport over the same `McpJsonRpcDispatcher` the HTTP server uses.

The server is hand-written instead of using ASP.NET Core / Kestrel: the Windows MSI is a
framework-dependent build that only requires the .NET *Desktop* runtime, so adding the
ASP.NET Core shared framework would break existing installs, and `HttpListener` on Windows
goes through http.sys (URL ACLs, Host-header based routing). A raw loopback socket behaves
the same on Windows, macOS and Linux and needs no admin rights.

## Receiver noise budget (`noise_budget`)

Call `noise_budget` with `{"bit_rate_hz": 10000000000}` after opening and configuring a
design. The rate is required, finite and positive. The tool runs a fresh detached simulation;
it does not reuse stale displayed results. Both `power_budget` (path losses and sensitivity
margins) and `noise_budget` (received-power noise, SNR, Q and BER) are registered.

The result has `assumption: "ideal_ook_zero_space"`, `bit_rate_hz`, `bandwidth_hz`,
`temperature_kelvin: 300`, `load_resistance_ohm: 50`,
`rin_assumption: "independent_lasers_common_intensity_across_each_lasers_spectrum"`,
and an `outputs` array. Every output contains:

- `component` and `component_instance_id`: receiver identity, including nested receivers.
- `detector`: `responsivityAmpsPerWatt`, `darkCurrentNa`, `sensitivityDbm`, `bitRateHz`,
  `ber`, `wavelengthNm`, `provenance` and `source`. These camel-case detector keys are
  the native persisted schema; the surrounding report uses snake case. Missing detector
  data resolves to explicitly labelled `generic` assumptions, never foundry qualification.
- `rin_db_per_hz`: effective RIN density at this receiver, or `null` for zero RIN.
- `budget`: `mark_power_watts`, `snr`, `q_factor`, `ber`, `mark` and `space`.
  Each noise object contains `shot_ampere`, `thermal_ampere`, `dark_current_ampere`,
  `rin_ampere` and `total_ampere` (RMS, not variances).

The simulated absolute CW received power is the ideal OOK mark `P1`; space `P0 = 0`.
Laser launch power is `power * power_mw / 1000` W, and field amplitude scales with its
square root. With responsivity `R`, electrical bandwidth `B = 0.75 * bit_rate_hz`,
load `RL = 50 ohm`, temperature `T = 300 K`, electron charge `q = 1.602176634e-19 C`
and Boltzmann constant `k = 1.380649e-23 J/K`, each level uses:

```text
I = R * P
shot variance    = 2*q*I*B
thermal variance = 4*k*T*B/RL
dark variance    = 2*q*(darkCurrentNa*1e-9)*B
RIN variance     = 10^(effective_RIN_dB/10)*I^2*B
sigma            = sqrt(shot + thermal + dark + RIN variances)
SNR              = I1^2 / sigma1^2                 (linear, not dB)
Q                = (I1-I0)/(sigma1+sigma0)
BER              = 0.5*erfc(Q/sqrt(2))
```

RIN is propagated per laser through the solved fields: for each laser `s`, its received
intensity response is `Ds = Re(conj(Etotal)*Es)` (summed across that laser's spectrum
and the receiver pins). Independent lasers contribute `sum(10^(RINs/10)*Ds^2)`;
dividing by total received power squared gives the equivalent RIN density. A disconnected
laser therefore contributes zero, regardless of its launch power or RIN setting. Pins of
the same laser share intensity fluctuations. Sensitivity qualification metadata is reported
for inspection; it is not substituted for this noise calculation. This is a Gaussian,
direct-detection estimate, without extinction, ISI or electronics penalties.

The Eye / BER analysis uses the actual PRBS waveform and the captured detector. Its
receiver-specific equivalent RIN is calculated with the same transient impulse responses
and phase realization as the signal, including each Monte Carlo sample's perturbed matrix.
For the legacy incoherent transient mode `Ds(t)` is the sum of that laser's received pin
powers; for coherent mode it is `Re(conj(Etotal(t))*Es(t))`. The scalar noise model uses
`sum_t,sum_s(10^(RINs/10)*Ds(t)^2) / sum_t(P(t)^2)`: a waveform-energy-weighted equivalent
white RIN density, exact for proportional source waveforms, an approximation when source
waveforms differ in time. It is not a time-resolved stochastic intensity-noise simulation.
The Eye surface shows received mean/peak power, receiver provenance, responsivity,
dark current, bandwidth, equivalent RIN, temperature and load alongside waveform Q/BER.

### Reproducible loaded-design journey

`UnitTests/AgentBridge/Headless/NoiseBudgetJourneyTests.cs` invokes the production registered
catalog for every step: `open_design` (bundled Mach-Zehnder Interferometer),
`set_light_source` (`power=0.5`, `power_mw=0.02`, `wavelength_nm=1550`), `simulate`,
`noise_budget` (`bit_rate_hz=1e10`), `save_design` (temporary native `.lun`), `new_design`,
`open_design`, `simulate`, `noise_budget`. It asserts nonzero received power and byte-for-byte
identical complete reports after reopening, including receiver identities and assumptions.
Run `py scripts/run_tests.py NoiseBudgetJourneyTests` on Windows, or
`python3 scripts/run_tests.py NoiseBudgetJourneyTests` on Linux/macOS.
