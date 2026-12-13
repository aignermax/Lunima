# Tidy3D bounded time playback â€” developer proof

Placement: the existing component field viewer, shared by both FDTD hosts. Priya and Mirko can inspect recorded samples alongside wavelength maps and the mode-power check; Jonas sees the signed `Hz` quantity, physical time in ps, source and sampling limitations. No new window, sidebar or volume view. The shared field/setup coordinate transform is unchanged.

The first existing port-excitation task receives one colocated core-plane `FieldTimeMonitor`, recording real `Hz`. Estimate and solve build the same monitors; the existing credit confirmation remains in front of submission. There is no additional task. Sampling spans the configured simulation time with at most the existing 48-frame limit. Spatial strides account for three complex frequency components plus one real time component within the existing 2 MiB budget **before download**. The converter and JSON parser also bound output; the existing store enforces its encoded budget.

Time samples retain their actual seconds in `frame_times` with `frame_time_unit = "s"`, including nonuniform spacing. Stored legacy Meep data defaults to `um/c`; the viewer converts either unit to ps. Frames are normalized together to their global peak, not individually. Playback advances recorded samples at the existing UI cadence, **not physical real time**. Sparse recording can miss fast propagation, carrier changes or reflections between samples; no temporal interpolation or invented frames are presented. Missing, malformed or oversized time payloads leave valid static maps, mode-power checks and S-parameters usable, with an unavailable-animation message.

## Verification

- Review fix: regenerated the bundled browser CJK font with `scripts/web/build_cjk_font.py` from Noto Sans CJK JP Regular 2.004 to include `帧` and `遗` from the playback translations. `dotnet build` and the focused font-coverage, time-pipeline and playback-screenshot run passed (16 tests) on Windows.
- After the font fix, `py scripts/run_tests.py --timeout 1800` passed: **12,088 passed, 12 skipped, zero failures** in 11m 23s, with the default Slow/Heavy exclusions. `py scripts/check_source_size.py` and `git diff --check` also passed.
- `dotnet build CAP.Desktop/CAP.Desktop.csproj --no-restore --nologo -v q -m:1` passed on Windows with .NET 10.
- Scoped tests through `py scripts/run_tests.py --filter 'FullyQualifiedName~Tidy3dTimePipelineTests|FullyQualifiedName~Issue1758TimePlaybackScreenshotTests|FullyQualifiedName~Tidy3dFieldPipelineTests|FullyQualifiedName~FdtdFieldViewModelTests|FullyQualifiedName~FdtdFieldStorageTests|FullyQualifiedName~FdtdFieldJsonContractTests|FullyQualifiedName~FdtdSetupTests|FullyQualifiedName~LocalizationCompletenessTests|FullyQualifiedName~Issue1756Tidy3dFieldScreenshotTests' --timeout 900 --lock-timeout 60` passed **69 tests** covering parser/store round trips, play/step/seek, frame/time correspondence, shared geometry, static fallback, existing credit confirmation and localization.
- `scripts/tests/test_tidy3d_field_capture.py`: seven synthetic tests passed; the optional installed-SDK test was skipped in the default Python environment. The fake modeler/web boundary asserts identical estimate/solve frequency **and time** monitors, one solve batch and no monitors on the second excitation.
- `scripts/tests/test_tidy3d_time_capture.py`: three tests passed with Python 3.13 and Tidy3D 2.10.0 in an isolated temporary environment. Includes a real SDK simulation/monitor construction and `monitors_data_size` check on a 40 Ã— 40 Âµm plane, with web upload/batch blocked. Known descending/nonuniform axes are converted through production `field_payload` into the checked-in JSON consumed by the C# tests. Invalid dimensions, duplicate/negative times, nonfinite/complex values, wrong plane, incomplete spatial coverage, missing time and frame/output-budget overflow preserve static data.
- The pre-existing optional modeler SDK test fails in that isolated environment during `ModalComponentModeler.shift_port`, with a Pydantic `Port.center` validation error. Reproduced using the unchanged base `a9e5a760` capture implementation; it occurs before the new monitor construction. This baseline incompatibility is not fixed here.
- Screenshots below come from real headless Avalonia controls, the production parser and field store, with synthetic 3 Ã— 3 pixel data at 0, 2 and 7 ps. The tests click Play/Pause and Step and seek through the bound slider. Refresh with `CAP_UPDATE_PR_MEDIA=1` and the screenshot-test filter.

**No live or paid cloud run occurred. Synthetic fixtures and offline SDK construction do not establish real Tidy3D physics accuracy.** macOS/Linux execution and independent customer acceptance were not run. Customer automation is disabled; when re-enabled, the independent customer role must retry inspect-result â†’ play/seek â†’ explain source/time/limits on the PR. These images are developer proofs, not discoverability acceptance.

## English

![Recorded Hz frame at physical time 7 ps, source and sampling limits](en-playback.png)
![Unavailable animation preserves static field and Tidy3D source](en-unavailable.png)

## German

![German playback with physical time and field quantity](de-playback.png)
![German unavailable-animation state](de-unavailable.png)

## Spanish

![Spanish playback with physical time and field quantity](es-playback.png)
![Spanish unavailable-animation state](es-unavailable.png)

## Japanese

![Japanese playback with physical time and field quantity](ja-playback.png)
![Japanese unavailable-animation state](ja-unavailable.png)

## Simplified Chinese

![Chinese playback with physical time and field quantity](zh-Hans-playback.png)
![Chinese unavailable-animation state](zh-Hans-unavailable.png)
