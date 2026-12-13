# Tidy3D 2.10 compatibility and offline submission journey

## Version boundary and correction

On Windows x64, **CPython 3.13.5, Pydantic 2.14.4 and NumPy 2.4.6**, the unchanged
`test_real_sdk_accepts_core_plane_and_bounded_monitor_without_web_calls` fails on
Tidy3D **2.10.0** and passes on **2.10.1**. Only the Tidy3D wheel was replaced
(`--no-deps`); all 55 other pinned packages remained identical, confirmed by
comparing `pip freeze` output. Both installations pass `pip check`. The full environment is
pinned in [requirements.txt](../../../scripts/tests/tidy3d_sdk/requirements.txt).
The [exact traceback](2.10.0-traceback.txt) substitutes `<repo>` for the worktree path.

The failure occurs at `modeler.sim_dict -> shift_port -> Port.copy -> Port.center`
validation, before Lunima adds monitors. It reproduces with production geometry,
so this is an SDK compatibility defect, not merely a fake-modeler fixture failure.
The matched experiment establishes this environment/version boundary; it does not
claim every Python/Pydantic combination fails on 2.10.0.

The managed backend installer now requests `tidy3d>=2.10.1`. The bridge enforces
that floor on **check, setup, estimate and solve**, before model construction or
any cloud operation. It uses the existing structured missing-backend/upgrade
diagnostic. No SDK internals, geometry, monitor fields, UI or credit confirmation
were changed; there is no fallback submission. No new UX copy or screenshots.

## Deterministic reproduction

Run from the repository root (Windows; replace the interpreter path with
`.venv-tidy1773-review/bin/python` on Linux/macOS):

```powershell
uv venv --python 3.13.5 --seed .venv-tidy1773-review
.venv-tidy1773-review/Scripts/python.exe -m pip install -r scripts/tests/tidy3d_sdk/requirements.txt
.venv-tidy1773-review/Scripts/python.exe -m pip check
.venv-tidy1773-review/Scripts/python.exe -m pip freeze > .venv-tidy1773-review/freeze-2.10.1.txt
.venv-tidy1773-review/Scripts/python.exe scripts/tests/tidy3d_sdk/verify.py
.venv-tidy1773-review/Scripts/python.exe -m pip install --no-deps tidy3d==2.10.0
.venv-tidy1773-review/Scripts/python.exe -m pip check
.venv-tidy1773-review/Scripts/python.exe -m pip freeze > .venv-tidy1773-review/freeze-2.10.0.txt
.venv-tidy1773-review/Scripts/python.exe scripts/tests/tidy3d_sdk/verify.py
Compare-Object (Get-Content .venv-tidy1773-review/freeze-2.10.1.txt) (Get-Content .venv-tidy1773-review/freeze-2.10.0.txt)
```

`verify.py` gives each test-file subprocess a **180-second timeout** and fails on
unexpected failures or skips. The 2.10.0 leg requires the original Port.center
traceback, then checks the production rejection gate. The supported leg imports
the SDK unconditionally: absence is a failure, never an optional skip.
The dedicated [CI matrix](../../../.github/workflows/Tidy3dSdk.yaml) runs both
wheels with Python 3.13.5 and the same dependency pins under a ten-minute job limit,
including `pip check` after the SDK selection.
CI results and Linux execution are not claimed by this local report.

## What the journey proves

- The C# production serializer is compared structurally against the shared
  [taper request](../../../scripts/tests/tidy3d_sdk/request.json) for setup,
  estimate and solve. Python reads that exact request through production `main`.
  Its 0.5/0.8 µm ports remain distinct; a transposed variant covers all four
  Manhattan orientations.
- Actual `_build_modeler`, `ModalComponentModeler.sim_dict`, shifted ports,
  `tidy3d_setup` and `monitor_simulations` run. Sources retain each port's width
  and orientation; extension-stub widths and 0–0.22 µm slab bounds are checked.
  Both field monitors are colocated at the actual core plane, z = 0.11 µm.
- Setup causes zero uploads. Estimate uploads two simulations and deletes both
  estimate tasks. Solve creates one batch containing exactly the same two SDK
  simulations, compared in full. Only the first existing excitation receives
  the static E-field and Hz time monitor; the original monitors survive.
- SDK `monitors_data_size` reports **834,024 added bytes** and the time monitor
  reports **47 samples**, for either orientation: below 2 MiB and 48 respectively.
- Only web upload/cost/delete/batch results are faked. Socket connections are
  blocked and asserted unused. Real SDK `SimulationData`, modeler-result
  composition and S-matrix calculation feed production `solve` conversion.
  The existing synthetic field is translated to z = 0.11 µm; all other converted
  S-parameter, static-field and power values equal the established fixture.
  Its absent time data preserves static output. The same fixture/plane is run
  through the production C# parser, store/reload and viewer wavelength selection.
  Existing time-playback and malformed-time regressions remain intact.

## Local verification

Review correction rerun on **2026-12-13**, Windows x64, uv **0.12.1**, pip
**26.3.1**: the commands above installed all 56 pinned packages in a fresh venv
with the normal pip resolver (no dependency bypass for the initial installation).
Both `pip check` runs returned `No broken requirements found.` and both
`verify.py` runs exited 0 with the outcomes below. The freeze comparison contained
only `tidy3d==2.10.0` and `tidy3d==2.10.1`.

This rerun supersedes the earlier SDK evidence from an inconsistent environment.
The six incompatible pins were resolved to dask **2025.12.0**, NumPy **2.4.6**,
pandas **2.3.3**, importlib-metadata **8.9.0**, responses **0.25.8**, and xarray
**2025.12.0**; pandas also requires the newly pinned pytz **2026.6**. These satisfy
the published [Tidy3D 2.10.1 package requirements](https://pypi.org/pypi/tidy3d/2.10.1/json).
The traceback was recaptured in this environment. Source-size (4,902 files) and
whitespace checks passed again. No application or test code changed in this
correction; .NET tests/build were not repeated.

Earlier verification on Windows with .NET **10.0.405** (selected by `global.json`):

```powershell
dotnet build UnitTests/UnitTests.csproj --nologo -v q -m:1
py scripts/run_tests.py --filter 'FullyQualifiedName~ManagedEnvironmentPackageSetupTests|FullyQualifiedName~PythonEnvironmentManagerViewModelTests|FullyQualifiedName~PythonPackagePublicationTests|FullyQualifiedName~Tidy3dFieldPipelineTests|FullyQualifiedName~Tidy3dTimePipelineTests|FullyQualifiedName~FdtdFieldViewModelTests|FullyQualifiedName~Tidy3dJsonContractTests' --timeout 900 --lock-timeout 60
py scripts/run_tests.py --filter 'FullyQualifiedName~Tidy3dJsonContractTests|FullyQualifiedName~Tidy3dFieldPipelineTests' --timeout 900 --lock-timeout 60
py scripts/check_source_size.py
git diff --check
```

The build was bounded by `subprocess.run(..., timeout=900)` and passed with zero
errors (731 existing warnings). The first .NET run passed **70**, skipped **0**.
After adding serialization/plane coverage, the second run rebuilt and passed
**36**, skipped **0** (74 distinct tests across the runs). Slow/Heavy tests were
excluded by the repository helper; the full suite was not run.

Tidy3D 2.10.1: **24 tests passed, zero skipped**: journey 2, field capture 8,
time capture 3, setup 5, port widths 6. Tidy3D 2.10.0: the original one-test
reproduction fails as expected, and the one-test rejection matrix passes; no
skips. Restoring the previous `(2, 10)` floor in memory makes the rejection
regression fail. Source-size and whitespace checks passed.

No live upload, paid solve or hardware access occurred. Offline SDK construction
and synthetic results do **not** establish physical solver accuracy. Customer
automation is disabled: no independent discoverability acceptance is claimed.
When enabled, retest Priya's component configuration → setup inspection → estimate
→ result inspection/seek goal. macOS, Linux and the full CI suite remain unrun locally.
