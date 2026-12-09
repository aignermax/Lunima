# MCP chiplet attachment regression

The registered-tool fixture is `ChipletAttachmentTests`, adapted from
`ChipletPowerBudgetAdaptedFixtureTests` at `8af4f6ea` (PR #1672). It loads
`Two Chiplets - Edge-Coupler Link.lun`, saves a temporary native file, changes
only Receiver Chiplet's outline from 230×69 to 500×300 µm, and reopens it through
the production catalog. Shipped examples and simulation equations are unchanged.

## Before/after registered-tool transcript

Requests below are executed through `HeadlessAgentSession.Catalog.InvokeAsync`.
Results are summarized; generated identifiers and temporary paths are omitted.

```json
{"tool":"place_component","arguments":{"type":"Photodetector","pdk":"Demo PDK","name":"budget_receiver","attach_to":"Receiver Chiplet.b_wg_b0","pin":"in","gap_um":5}}
```

Before: success, detector at x=520 µm but outside the receiver's membership;
four connections. Explicit `create_connection` returned:
`A waveguide cannot cross a die edge; link dies through edge couplers (link_dies).`
`power_budget` had no receiver path. Restoring the original placement tool while
keeping the new tests makes both positive cases fail at receiver membership.

After: success, detector belongs to Receiver Chiplet, its input is exactly 5 µm
from `b_wg_b0`, and exactly one new wire joins those pins (five connections total).
The receiver process and existing link coordinates remain unchanged. The unrelated
last-worked die does not receive the detector.

```json
{"tool":"power_budget","arguments":{}}
{"tool":"undo","arguments":{}}
{"tool":"redo","arguments":{}}
{"tool":"save_design","arguments":{"path":"<temporary-native-file>","overwrite":true}}
{"tool":"open_design","arguments":{"path":"<temporary-native-file>"}}
```

`power_budget` contains a source-to-detector path with a `chiplet_link` contribution.
One undo removes the attached detector and its wire, leaving four connections and
no dangling detector endpoints. Redo restores both. Native save/reopen retains
membership, process, PDK identity, five connections and receiver reachability.

With `connect:false`, placement creates the owned detector and leaves four wires.
The following explicit request then creates the fifth connection:

```json
{"tool":"create_connection","arguments":{"from_component":"Receiver Chiplet","from_pin":"b_wg_b0","to_component":"budget_receiver","to_pin":"in"}}
```

The same request from the transmitter die is rejected by the existing die-edge
guard. The unmodified small receiver outline is rejected even with `nudge:true`:
an attachment must preserve its requested pin gap. An incompatible receiver
process is rejected. A synthetic vertical target port forces attachment failure
after placement and naming; the result explicitly reports rollback, and component
identities, wires and undo/redo counts remain unchanged.

## Scope and verification

The implementation reuses `PlaceComponentInDieCommand`, `CreateConnectionCommand`
and the shared undo manager. Only wiring endpoint lookup includes die-surface
parts; general edit lookup is unchanged. Existing desktop placement behavior is
unchanged, so no UI or screenshots are introduced.

Targeted Windows verification uses `scripts/run_tests.py` with its standard
Slow/Heavy exclusions and 900-second timeout. Coverage includes attachment,
authoring, layout, die boundaries/processes, wire homing, undo, native load,
power budget and normalized/absolute power tools. Linux/macOS and full-suite
coverage belong to CI; a targeted run does not establish that gate.

Windows results (2026-12-09): `dotnet build UnitTests/UnitTests.csproj --nologo -v q -m:1`
completed with zero errors; the targeted selection passed 74/74 tests. A final
`py scripts/run_tests.py ChipletAttachmentTests --timeout 900` passed 5/5.
The original-tool countercheck failed both positive cases (2/2), as expected.
`py scripts/check_source_size.py` and `git diff --check` passed.

This is automated engineering evidence, not independent customer acceptance.
After merge, #1672/#1643 can replace the ownership-bug characterization with
successful authoring assertions while retaining no-receiver and small-outline
controls. Full loss/margin proof and the stage-2 gate remain in that journey.
