# Shared component FDTD mode

Placement: the existing shared `FdtdRunPanel` inside component settings and the
component definition editor. Priya and Mirko see Tidy3D's fixed 3D mode and its
accuracy/FlexCredits guidance from either entry point; switching to Meep restores
the editable 2D/3D selector and local estimate. The settings footer has no duplicate
solver pipeline.

These German headless Avalonia/Skia captures use mocked solver availability and
no paid cloud submissions. The definition editor opens through the canvas editor
dispatcher. They demonstrate UI behavior, not independent customer acceptance or
physical validation; customer automation remains disabled. The cost tooltip text is
asserted on each real control; native tooltip popups are not captured by this harness.

## Component settings

![Tidy3D fixed 3D](01-settings-tidy3d.png)

![Meep editable mode after switching](02-settings-meep.png)

![Tidy3D fixed mode after switching back](03-settings-tidy3d.png)

## Definition editor

![Tidy3D fixed 3D](04-definition-tidy3d.png)

![Meep editable mode after switching](05-definition-meep.png)

![Tidy3D fixed mode after switching back](06-definition-tidy3d.png)

## Reproduction

```powershell
$env:UI_SHOT_DIR = Join-Path (Get-Location) 'artifacts/ui-screenshots'
py scripts/run_tests.py --filter 'FullyQualifiedName~ComponentSettingsDialogCloudFlowTests|FullyQualifiedName~ComponentSettingsDialogFdtdModeTests|FullyQualifiedName~Issue1742FdtdModeScreenshotTests|FullyQualifiedName~Issue1739|FullyQualifiedName~NewComponentBackendSelectionTests|FullyQualifiedName~CjkWebFontCoverageTests'
```

The manifest and step-ordered captures are written under `issue-1742/`.
The browser CJK subset is rebuilt from the combined translations using
`scripts/web/build_cjk_font.py` and Noto Sans CJK JP Regular 2.004, retaining every
glyph from both merge parents. Native macOS/Linux desktop behavior is not covered
by these Windows headless captures.
