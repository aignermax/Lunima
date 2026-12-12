# Declared-gain steady-state failure

These English and German frames show the real `RunSimulationCommand` failure on
the existing shell status/error-console surface. The test uses the synthetic
three-component analytic loop from `DeclaredGainSteadyStateTests` (field gain 2,
attenuation 0.75), with a schematic layout that passes `DesignValidator`.
It asserts that no power-flow result is published and that German console text
does not contain the English fallback. The console wraps the full diagnostic.

Placement stays on the existing failure surface: Mirko can see that the run has
no valid steady-state result, and Jonas gets gain/loss guidance without a modal
interruption. Possible lasing feedback is not a proven lasing diagnosis.

Reproduce on Windows from the repository root:

```powershell
$env:UI_SHOT_DIR = Join-Path (Get-Location) 'artifacts/ui-screenshots'
py scripts/run_tests.py Issue1695
```

The harness writes the ordered PNGs and lowercase-key `manifest.json` to
`artifacts/ui-screenshots/issue-1695/`; copies are committed here for PR review.
These are developer regression/visual checks, not independent customer acceptance.
Customer automation remains disabled.
