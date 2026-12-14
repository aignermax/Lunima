# Independent customer retry: component source repair

Status: recorded for a future independent retry; customer automation is disabled.
Unit/integration test evidence is not customer acceptance of #537 A/C.

Goal for Mirko/Priya: read a user-authored component through the bridge, identify
the preview/pin-check failure, correct its source and inspect the new preview
without manually copying source into chat. Retain this goal across a rejected edit.

1. Load a managed user PDK with a reproducible source error and place two instances.
2. Read by type/PDK and by instance ID; distinguish definition from instance override.
3. Submit an invalid correction. Inspect diagnostics and confirm source, identity
   and PDK file bytes remain unchanged.
4. Correct the definition; inspect pins including widths and preview diagnostics.
   For misplaced, inward and width-mismatched pins, confirm `diagnostics.findings`
   identifies the pin, severity and source line where available. Read the same
   finding back, correct the source, then confirm a second read has no findings.
   Start a fresh library session, place it, and save/reopen the normal `.lun` design.
5. Correct one instance, undo and redo. Confirm the other instance and definition
   stay unchanged, then save/reopen the instance override.
   Repeat the finding/read/correct/read loop for this instance selector.
   Check electrical/TM pins and port roles after reopening. Loaded overrides must
   not execute during automatic canvas preview, even after retry or a cache hit.
   Review the source and submit an authorized source write to enable its preview
   for this session; a rejected write must leave it unapproved.
6. Confirm bundled-definition writes direct the user to the existing fork path;
   missing source, invalid selectors, backend errors and cancellation are explicit.

Use the configured local Nazca/gdsfactory preview backend. No paid/live FDTD,
console access (#1792), or window capture (#1793) is required. Both source tools
reuse the editor diagnostics from the shared pin checker.

## Local implementation evidence (Windows)

- `dotnet build CAP.Desktop/CAP.Desktop.csproj --nologo -v q -m:1`: passed.
- `py scripts/run_tests.py CustomPdkSaveJourneyTests --timeout 900 --lock-timeout 60`:
  25 passed, including real MCP dispatch, rejected updates, cancellation/admission
  closure, connected-instance undo/redo, fresh library and `.lun` persistence.
- Focused editor/bridge/export/solver regression selection: 135 passed.
- Focused preview/native persistence/model isolation/export selection: 301 passed.
- `py scripts/run_tests.py VerticalSliceConventionTests --timeout 900 --lock-timeout 60`:
  12 passed. `py scripts/check_source_size.py --staged`: passed.

Preview renderers are deterministic test doubles; no live Python renderer or FDTD
solve was run. Export tests check emitted scripts, not a new live GDS render.
macOS/Linux and the complete suite remain CI responsibilities. No new UI surface
was introduced; the interaction is the documented bridge response/error contract.

## QA blocker regression evidence (Windows)

- Desktop build passed with the command above.
- `py scripts/run_tests.py --filter 'FullyQualifiedName~CustomPdkSaveJourneyTests|FullyQualifiedName~GdsPreviewKeyTests|FullyQualifiedName~GdsPreviewRenderServiceTests|FullyQualifiedName~VerticalSliceConventionTests' --timeout 900 --lock-timeout 2100`:
  80 passed, zero failed/skipped. Includes both backends, top-level/grouped `.lun`
  loads, tampered source, forged trust flags, retry, rejected writes and undo/redo.
  Pin kind, TM polarization and port roles survive changed library definitions;
  legacy snapshots retain their historical defaults.
- Whole-tree and staged source-size checks passed; `git diff --check` passed.

Automatic preview authorization is session-only and keyed by snapshot reference,
not serialized data or code equality. Loaded source remains readable; re-submitting
reviewed code through an authorized, validated bridge write enables its preview.
No live Python/FDTD run or macOS/Linux execution was performed for this correction.

## Shared pin-diagnostic integration evidence (Windows)

- `dotnet build CAP.Desktop/CAP.Desktop.csproj --nologo -v q -m:1`: passed
  with a 300-second timeout.
- `py scripts/run_tests.py --filter 'FullyQualifiedName~CustomPdkSaveJourneyTests|FullyQualifiedName~PythonDiagnosticLocationTests|FullyQualifiedName~PreviewPinGeometryTests|FullyQualifiedName~VerticalSliceConventionTests' --timeout 900 --lock-timeout 60`:
  72 passed, zero failed/skipped. Eight new dispatch cases cover misplaced,
  inward and width-mismatched pins in both scopes, read/repair/read, rejected
  updates, nullable source locations, instance undo/redo and normal persistence.
- The tests use deterministic preview renderers and the production shared
  checker/editor diagnostic model. Existing preview warning, process validation,
  explicit-preview trust, isolation and cancellation journeys remain selected.
- Source-size and whitespace checks passed. No UI changed, no live/paid solver
  ran, and macOS/Linux remain unverified locally. Independent customer acceptance
  remains pending while automation is disabled.

## Continuation verification (Windows, 2026-12-13)

- `dotnet build UnitTests/UnitTests.csproj --nologo -v q`: passed, zero errors
  (745 warnings); includes the desktop host and affected production projects.
- `py scripts/run_tests.py --filter 'FullyQualifiedName~CustomPdkSaveJourneyTests|FullyQualifiedName~PythonDiagnosticLocationTests|FullyQualifiedName~PreviewPinGeometryTests|FullyQualifiedName~VerticalSliceConventionTests|FullyQualifiedName~GdsPreviewKeyTests|FullyQualifiedName~GdsPreviewRenderServiceTests' --timeout 900 --lock-timeout 600`:
  104 passed, zero failed/skipped. Includes source repair/persistence journeys,
  shared diagnostics and loaded-preview authorization regressions.
- `py scripts/check_source_size.py` and `git diff --check`: passed.
- No production correction was needed after this verification. Preview renderers
  remain test doubles; live Python/FDTD and macOS/Linux were not run.
