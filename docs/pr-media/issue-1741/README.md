# Issue #1741 evidence

The production Avalonia viewer is opened through the editor action and checked for editor ownership, activation, and minimized-window reuse. Synthetic matrix fixtures exercise accepted and rejected overrides, export via the real `.smatrix` writer, import through the catalog, and equality with the target component's simulation matrix. No solver or hardware is used.

Stored and effective source labels have bounded wrapping rows, including at the minimum 400 px width. The shared `FdtdRunPanel` is retained; export stays in the viewer footer and requires a file dialog.

Reproduce the walkthrough:

```powershell
$env:UI_SHOT_DIR = Join-Path (Get-Location) 'artifacts/ui-screenshots'
py scripts/run_tests.py ComponentSettingsViewerTests
```

The manifest and step-ordered PNGs are also copied here for direct PR embedding. Headless checks establish application ownership/activation and layout, not native desktop stacking on every OS. Native Windows/Linux/macOS activation and live FDTD remain unverified. Customer automation is disabled; this is implementation evidence, not independent customer acceptance.

![The component editor exposes its stored S-matrices.](01-editor.png)

![The German viewer opens with definition provenance and export.](02-definition-de.png)

![The English viewer identifies the definition source.](03-definition-en.png)

![The Spanish viewer identifies the definition source.](04-definition-es.png)

![The Japanese viewer identifies the definition source.](05-definition-ja.png)

![The Chinese viewer identifies the definition source.](06-definition-zh-Hans.png)

![The stored override source occupies its own readable row.](07-override-en.png)

![Long provenance wraps within a 400-pixel viewer.](08-narrow-provenance.png)

![A component without stored provenance identifies the PDK default.](09-pdk-en.png)

![The accepted override changes only the matching wavelength.](10-accepted-override.png)

![Export and reimport preserve the accepted matrix and source.](11-accepted-reimported.png)

![Rejected port names leave the effective definition matrix unchanged.](12-rejected-override.png)

![Export and reimport preserve the definition matrix after rejection.](13-rejected-reimported.png)
