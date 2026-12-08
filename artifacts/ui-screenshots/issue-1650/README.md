# Labelled GDS port walkthrough

Source: `Tools/gds-test-data/gdsfactory_mzi_like.gds`.
The screenshots use the existing production canvas component renderer through
`CanvasLabelDeclutterSceneControl`, Avalonia headless and Skia at 1200 x 600.
No product UI surface was changed. Pin names/counts are asserted by the tests;
the canvas displays pin names only on hover, so these resting captures show glyphs.

## Reproduce the corrected frames

```powershell
$env:UI_SHOT_DIR = Join-Path (Get-Location) 'artifacts/ui-screenshots'
py scripts/run_tests.py RealGdsLabelledPortsJourneyTests
```

`Import_Save_Reopen_PreservesExactLabelledPorts` selects each real cell through
the existing black-box import service, places it, asserts the exact names/counts,
saves through `FileOperationsViewModel.SaveDesignAsCommand`, and loads through
`LoadDesignCommand` into a fresh scope and canvas. It compares pin names, absolute
positions and angles before and after reopening. The additional
`ExplodedFixture_Save_Reopen_PreservesEveryInstancePin` imports the complete top
cell in explode mode and checks every instance through the same native journey.
These assertions run even without `UI_SHOT_DIR`.

## Before-fix provenance

Frames 01 and 04 were rendered with the detector files (`GdsPinDetector.cs`,
`.EdgeScan.cs`, `.PortShapes.cs`, `.TerminusFaces.cs`) from dev commit
`f2c6b2a1630c9764b920daf65c61ff8798eee2ca`, temporarily substituted into this
worktree. The same journey captured immediately before the exact-port assertion.
Both cases then failed as expected: straight had `heur_1, heur_2, o1, o2`;
MMI had `heur_1, heur_2, o1, o2, o3`. Diagnostic log:
`TestResults/local/tests-20261208-094635-52612.log` (local, ignored).
The corrected files and normal assertions were restored before the passing runs.
Frames 02/03 and 05/06 use the corrected detector and respectively show import
and native save/reopen, with identical viewport and source geometry.

These are presentation evidence, not independent customer acceptance or a
simulation benchmark.
