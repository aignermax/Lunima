# RAM CELL0 move/undo evidence

Captured on Windows with the headless Avalonia/Skia **production DesignCanvas renderer**. These are rendered canvas captures, not diagrams or generated illustrations.

Reproduce:

```powershell
$env:CAP_UPDATE_PR_MEDIA='1'
py scripts/run_tests.py GroupEditContentionTests --include-expensive --timeout 1200
```

The test loads the shipped `Logic Gate RAM 2x4.lun` through the real file-load path, enters `CELL0`, attaches crossing maintenance and its undo journal, and moves `H00` from x=13600 to x=13620 micrometers. It then undoes that command. Captures wait for the pending grid rebuild and the routing semaphore, then flush queued UI callbacks. Waiting neither cancels work nor initiates another routing operation. Explicitly requesting a fresh reroute after Undo is a separate user action and is not part of this journey.

## Results

| State | Connections | Crossings | Blocked wires | DRC problems | Open-pin hints |
| --- | ---: | ---: | ---: | ---: | ---: |
| Before | 110 | 33 | 0 | 0 | 55 |
| H00 moved +20 µm | 110 | 33 | 0 | 0 | 55 |
| Undo, pending work finished | 110 | 33 | 0 | 0 | 55 |

All connection IDs, component/pin identities, crossing poses, and crossing pin-to-wire topology survive. Only the three wires touching H00 change shape. The other 107 routes retain every segment type, endpoint, angle, arc center, radius, and sweep within 1e-9 µm/degrees. Four existing sampled S-curves are recomputed with floating-point differences no larger than 7.28e-12; this is the reason for the numerical tolerance, not a geometric simplification. Segment counts and identities have no tolerance. Undo restores every captured route value and every route freeze flag exactly, both immediately and after pending work finishes. Endpoint identities are checked even for the three wires whose geometry may change. Before and Undo PNGs are pixel-identical.

The test also checks that affected endpoints reach their moved pins and all H0→REG0 straight connections remain routable. The moved H00→REG00 wire must contain exactly one horizontal straight segment of length 260 µm. The detail below shows the moved H00→REG00 corridor: 280 µm before, 260 µm after the +20 µm move.

DRC uses `DesignValidator.Validate(connections, groups, components)`, including nested frozen-path, overlap and footprint checks. This is DRC-lite, not foundry sign-off. The 55 existing findings are `UnconnectedPin` hints (spare optical and phase-control pins, plus scope interfaces); no hint is newly introduced or removed. The three hints inside H00 move with it and return on Undo. Hint comparison uses pin identity rather than its coordinate suffix. No blocked wire, invalid geometry, route overlap, or component-footprint problem is newly reported. The diagnostic `ComponentCollision` field in the JSON is a router occupancy probe, not a DRC finding; existing padded-obstacle contacts must not be interpreted as new design errors.

The adjacent JSON files contain the full segment snapshots, crossing topology, group positions, blocked IDs, and individual DRC descriptions/coordinates for each stage.

## Before

![CELL0 before moving H00](before.png)

[Before geometry and DRC](before.json)

## Move

![CELL0 after moving H00 20 micrometers](move.png)

[Move geometry and DRC](move.json)

## Straight corridor detail after the move

![Unobstructed H00 to REG00 straight corridor](straight-corridor.png)

## Undo

![CELL0 after Undo and completion of pending work](undo.png)

[Undo geometry and DRC](undo.json)

## Verification

- `dotnet build --no-restore -v quiet`: passed (existing warnings remain).
- `py scripts/run_tests.py GroupEditContentionTests --include-expensive --timeout 1200`: 3 passed.
- Targeted RoutingOrchestrator, MoveRouteRestoration, GroupMoveCommand, AgentUndoDerivedWork and ComponentGroupMovement tests: 37 passed.
- `py scripts/check_source_size.py` and `git diff --check`: passed.
- Full suite and Linux/macOS execution were not run locally.
