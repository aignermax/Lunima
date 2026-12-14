# Crossing multi-selection history verification

`GroupDeleteCommand` uses the existing crossing deletion snapshot, including the owning editing scope. The crossing journal defers to commands whose first composite step owns that snapshot. Undo restores the original boundary; redo restores the captured, routing-settled deleted boundary. No new UI or interaction is introduced.

## Automated checks

- Three independent crossings: eleven box-selection deletes with routing reinsertion, then three undo sweeps and two redo sweeps, at root and inside a group.
- Shared-wire crossings, composite selection deletion, locked components, mixed component/wire selection, and switching editing scopes.
- Exact in-memory component/connection identities, crossing records, endpoints, complete segment geometry and frozen states at every boundary.
- The consistency assertion rejects unconnected crossings without records. Existing structurally managed routing chains may legitimately lack records; every pin must still have exactly one connection.
- Shipped **Logic Gate RAM 2x4**, **CELL0**: select crossings through rectangle selection, delete, undo all, redo all, save and reload both history boundaries. The untouched example also round-trips as a control.

Build: `dotnet build UnitTests/UnitTests.csproj --nologo -v q -m:1` passed (existing warnings, zero errors). Staged source-size and whitespace checks passed.

Targeted Windows run: **72 passed, 0 skipped**, using:

```powershell
py scripts/run_tests.py --filter 'FullyQualifiedName~CrossingUndoRedoTests|FullyQualifiedName~GroupDeleteCrossingJourneyTests|FullyQualifiedName~BoxSelectionDeleteTests|FullyQualifiedName~CrossingHistoryLifetimeTests|FullyQualifiedName~DeleteCrossingKeepsWiresTests|FullyQualifiedName~GroupRouting|FullyQualifiedName~GroupSerialization' --timeout 900 --lock-timeout 2100
```

The baseline countercheck used unchanged production files from `977700b4` with the new tests. They were restored afterward; the final run above uses the fix.

## Reload geometry preservation

Deleting a boundary crossing changed CELL0's computed routing-grid origin from -457 to 0 micrometers on reload. With 4-micrometer cells, that shifts obstacle sampling relative to the unchanged routes and triggers rerouting (including the reproduced straight-segment change from 2.5 to 5.5 micrometers).

Each ordinary group now retains its initial routing-grid reference in the native design. Rebuilt bounds stay on that same cell lattice, including the content-only and memory-clamped cases. Files without the optional reference initialize it when the group is first edited; group copies retain it.

Both saved history states now always compare complete segment coordinates, lengths, radii, angles, component poses and sizes, pin locations, wire identities/endpoints, route validity flags, and reconstructed crossing-record topology. The direct-delete reproducer runs without a skip. Numeric reload comparisons use the existing group-geometry tolerance of `1e-9`; runtime history assertions remain exact. Group and physical-pin runtime GUIDs are not part of the persisted identity contract.

With these comparisons enabled before the reload fix, both deletion journeys failed while the untouched control passed. All three pass with the fix. Additional tests cover lattice preservation after deleting a boundary component, the allocation budget, native JSON compatibility, and copying.

## Visual walkthrough

Generated from the production container and actual shell through `UI_SHOT_DIR=artifacts/ui-screenshots/issue-1828-review`. Design Checks are visible. These screenshots illustrate the flow; numerical assertions establish exact preservation. The existing DRC reports no issues while hiding unconnected-pin hints (55 before/undo, 91 after delete); it is not the strengthened test consistency assertion.

![CELL0 crossings selected before deletion](01-before-delete.png)

![Settled state after selection deletion](02-after-delete.png)

![Original CELL0 restored after undo](03-after-undo.png)

Verification was performed on Windows; Linux/macOS and the full suite are left to CI.
