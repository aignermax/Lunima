# Issue #1741 evidence

Captured from the production Avalonia dialog by `ComponentSettingsViewerTests` on Windows with `UI_SHOT_DIR=docs/pr-media`. The test opens the viewer through the editor's wired action and asserts editor ownership, activation, and minimized-window reuse. Synthetic matrix fixtures avoid running a solver or accessing hardware.

The focused component-settings, composition, importer, format and architecture tests pass: 169 passed, zero failed or skipped. Removing the ownership, definition-header and provenance-preservation fixes produces eight assertion failures; restoring them restores the passing result.

Reproduce with:

```powershell
$env:UI_SHOT_DIR = 'docs/pr-media'
py scripts/run_tests.py --filter 'FullyQualifiedName~UnitTests.ComponentSettings|FullyQualifiedName~ComponentSettingsViewerTests|FullyQualifiedName~ComponentSettingsCompositionTests|FullyQualifiedName~SMatrixFileTests|FullyQualifiedName~SParameterImportBoundaryTests|FullyQualifiedName~SParameterImporterTests' --timeout 300 --lock-timeout 60
```

These headless captures verify layout and application activation state, not native desktop stacking on every platform. Linux/macOS manual activation checks remain in the release checklist. No live FDTD run was performed.

PR #1748 (#1739) also touches the settings view model and dialog. Preserve the writer injection and export action when integrating its shared FDTD panel.

## Definition-level result, all five languages

![German definition source and export](definition-de.png)
![English definition source and export](definition-en.png)
![Spanish definition source and export](definition-es.png)
![Japanese definition source and export](definition-ja.png)
![Chinese definition source and export](definition-zh-Hans.png)

## Instance override and PDK default

![Instance override source and export](override-en.png)
![PDK default source and export](pdk-en.png)
