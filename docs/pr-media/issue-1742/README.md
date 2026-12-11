# Component FDTD mode visibility

Placement: the existing component FDTD dialog, beside the run controls. A fixed
mode line makes Tidy3D's dimensionality explicit for Priya and Mirko without
suggesting an editable cloud mode. Meep retains its selector. The tooltip explains
accuracy and FlexCredits; the existing estimate/confirmation flow is unchanged.

Headless Avalonia captures, German, 680 × 760. Solver services are mocked: no
Docker computation or paid cloud submission occurs.

## Tidy3D

![Tidy3D fixed 3D mode](tidy3d.png)

## Meep

![Meep editable 2D/3D mode](meep.png)

## Reproduction

```powershell
$env:UI_SHOT_DIR = Join-Path (Get-Location) 'docs/pr-media'
py scripts/run_tests.py --filter 'FullyQualifiedName~ComponentSettingsDialogCloudFlowTests|FullyQualifiedName~ComponentSettingsDialogFdtdModeTests|FullyQualifiedName~Issue1742FdtdModeScreenshotTests' --lock-timeout 1500 --timeout 300
```

Windows headless verification does not cover native desktop behavior on macOS or Linux.

Verification on 2026-12-11: 24 selected tests passed, zero skipped. Both backend
screenshots were inspected. Forcing `ShowFixed3DMode` to false made the VM and
headless regressions fail; restoring the implementation returned all 24 tests to
green. `dotnet build UnitTests/UnitTests.csproj --no-restore --nologo -v q -m:1`
completed with zero errors and 536 warnings. Source-size and diff whitespace
checks passed. All .NET runs used the shared test lock and a 300-second timeout.

Review follow-up: the full-suite font coverage check found two new tooltip
characters (`慮`, `虑`) missing from the browser's CJK subset. Rebuilt it with
`scripts/web/build_cjk_font.py`, fonttools 4.61.1, and the upstream
[Noto Sans CJK JP Regular 2.004 font](https://raw.githubusercontent.com/notofonts/noto-cjk/Sans2.004/Sans/OTF/Japanese/NotoSansCJKjp-Regular.otf).
The license is unchanged. `dotnet build -m:1 -v:q` passed, and the reproduction
filter above extended with `FullyQualifiedName~CjkWebFontCoverageTests` passed
all 25 tests (zero skipped). Both checks used the shared test lock. The full
suite is left to the automatic reviewer rerun; native macOS/Linux were not run.

Retirement-test follow-up: the reviewer run failed because the hint retirement
test required an asynchronous cancellation callback within 250 ms. It now awaits
the callback signal with a 30-second deadlock guard, then verifies that both
retirement and the pending hide remain incomplete until the test releases them.
`dotnet build -m:1` passed with zero errors (461 warnings). The test helper passed
all 44 selected tests (zero skipped), using the reproduction filter plus
`CjkWebFontCoverageTests`, `ShellHelperRetirementTests`, `ShellWorkRetirementTests`,
`ShellWorkConcurrencyTests`, and `RunShortcutHintTests`, with the shared lock and
a 300-second timeout. The full suite remains for the automatic reviewer rerun.
