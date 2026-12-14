# Crossing multi-selection history verification

`GroupDeleteCommand` uses the existing crossing deletion snapshot, including the owning editing scope. The crossing journal defers to commands whose first composite step owns that snapshot. Undo restores the original boundary; redo restores the captured, routing-settled deleted boundary. No new UI or interaction is introduced.

## Automated checks

- Three independent crossings: eleven box-selection deletes with routing reinsertion, then three undo sweeps and two redo sweeps, at root and inside a group.
- Shared-wire crossings, composite selection deletion, locked components, mixed component/wire selection, and switching editing scopes.
- Exact in-memory component/connection identities, crossing records, endpoints, complete segment geometry and frozen states at every boundary.
- The consistency assertion rejects unconnected crossings without records. Existing structurally managed routing chains may legitimately lack records; every pin must still have exactly one connection.
- Shipped **Logic Gate RAM 2x4**, **CELL0**: select crossings through rectangle selection, delete, undo all, redo all, save and reload both history boundaries. The untouched example also round-trips as a control.

Build: `dotnet build UnitTests/UnitTests.csproj --nologo -v q -m:1` passed with a 600-second timeout. Staged source-size and whitespace checks passed.

Targeted Windows run: **45 passed, 1 explicitly skipped**, using:

```powershell
py scripts/run_tests.py --filter 'FullyQualifiedName~CrossingUndoRedoTests|FullyQualifiedName~GroupDeleteCrossingJourneyTests|FullyQualifiedName~BoxSelectionDeleteTests|FullyQualifiedName~CrossingHistoryLifetimeTests|FullyQualifiedName~DeleteCrossingKeepsWiresTests' --timeout 900 --lock-timeout 2100
```

The baseline countercheck used unchanged production files from `977700b4` with the new tests. They were restored afterward; the final run above uses the fix.

## Existing reload limitation

On base `977700b4`, deleting CELL0 crossings and saving/reloading **without any undo** changes a straight segment from **2.5 to 5.5 micrometers**. The unchanged example round-trips correctly. This is separate from the history corruption: the baseline run failed eight new synthetic undo cases, the RAM undo journey, and this direct-delete reload check (14 passed, 10 failed).

`Cell0_DeleteWithoutUndo_SaveReloadPreservesSegmentGeometry` retains the exact reproduction as an explicitly skipped test. The active journey verifies complete geometry for every in-memory history boundary and the reloaded original/undone state. For the reloaded deleted state it verifies component poses, pin locations, connection identities/endpoints, record topology, segment counts/types and route validity flags, but does **not** claim preservation of segment coordinates. Numeric reload comparisons use the existing group-geometry tolerance of `1e-9`; runtime history assertions remain exact. Group and physical-pin runtime GUIDs are not part of the persisted identity contract.

The full reload-geometry acceptance remains open for that pre-existing defect; no unrelated loader changes are included.

## Visual walkthrough

Generated from the production container and actual shell through `UI_SHOT_DIR=artifacts/ui-screenshots/issue-1828`. Design Checks are visible. These screenshots illustrate the flow; numerical assertions establish exact preservation. The existing DRC reports no issues while hiding unconnected-pin hints (55 before/undo, 91 after delete); it is not the strengthened test consistency assertion.

![CELL0 crossings selected before deletion](01-before-delete.png)

![Settled state after selection deletion](02-after-delete.png)

![Original CELL0 restored after undo](03-after-undo.png)

Verification was performed on Windows; Linux/macOS and the full suite are left to CI.
