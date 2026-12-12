# Tidy3D static field evidence

These are synthetic fixtures, not a live Tidy3D run. No FlexCredits were spent.
They prove conversion, axes, normalization, storage and viewer plumbing, not live
solver validity or customer discoverability. Customer automation is disabled;
the independent customer role must retry **inspect-Tidy3D-result** on the PR when
re-enabled. No recent customer report is claimed.

Placement: Priya and Mirko inspect results in the existing FdtdRunPanel and field
viewer. No new window/sidebar, extra solve or animation is introduced. Missing
field evidence clears the old picture/check but preserves the S-parameters.
All new UI text ships in English, German, Spanish, Japanese and Chinese.

## Conventions and boundaries

- The first modeler port, mode zero, alone receives the Ex/Ey/Ez FieldMonitor.
  Its z coordinate is the **actual model's** core centre (currently thickness/2).
  Outline and field use the existing request's unshifted component coordinates.
  This does not reinterpret the stack setup being worked on in #1755.
- Sampling intervals are chosen from the constructed simulation grid before
  upload/download. Monitor configuration is shared by estimate and solve.
  Each actual task is uploaded/estimated/deleted separately; the sum is shown
  in the existing confirmation. Only the ordinary solve batch is submitted.
- Nonuniform labeled x/y samples are interpolated onto uniform pixel centres;
  the contract records their outer edges in µm. Row zero is minimum y. Frequencies
  are explicitly selected in sweep wavelength order. Each |E|² map is divided
  by its own peak; these dimensionless images are not power-density measurements.
- The existing 160-pixel side and 2 MiB field budget are reused. Output is further
  resampled as necessary; unreadable overflow is refused. Stored files still use
  FdtdFieldBudget and FdtdFieldStore. Time frames/times are empty.
- The fixture reverses frequency order and dimension order, uses nonuniform y,
  an incident amplitude 2i, reflected amplitude 0.7, output amplitude i and
  reverse output amplitude 0.4. Correct directed fundamental powers are 4 and 1,
  transmission 0.25, matching |S21|² for S21=0.5. Net incident-minus-reflected
  power is deliberately **not** the normalization denominator.
- Tidy3D's power-normalized modal amplitudes at the modeler's reference planes
  supply the check. It shares evidence with the S-matrix, so the UI explicitly
  describes consistency rather than independent validation. No total flux was
  measured: JSON fluxes are null and internal unknown values survive storage.
  No radiation/higher-order-power verdict is inferred from them.
- Direction/normalization follow the
  [Tidy3D 2.10.1 modeler source](https://docs.flexcompute.com/projects/tidy3d/en/v2.10.1/_modules/tidy3d/plugins/smatrix/component_modelers/modal.html).
  The existing 2-percentage-point/5%-relative check tolerances are unchanged.

## Reproduce

Run `py scripts/tests/test_tidy3d_field_capture.py` (numpy/xarray required).
The test calls the actual Python solve/conversion with synthetic modeler/web
data and checks the committed JSON consumed by the C# tests. To deliberately
regenerate it: add `--write-fixture` and review the resulting diff.

Run `py scripts/run_tests.py --filter 'FullyQualifiedName~Tidy3d|FullyQualifiedName~FdtdField|FullyQualifiedName~Issue1756' --timeout 300`.
Set `UI_SHOT_DIR` to `artifacts/ui-screenshots` to regenerate the walkthrough.
The fixture backend's 5-credit estimate is illustrative, not a real quote.

Offline SDK configuration was also verified with Tidy3D 2.10.1 on Python 3.13;
the optional SDK test guards against web upload/batch calls. All eight Python
tests passed in that environment. The system Python 3.14 cannot install this
older SDK version; no global interpreter/package configuration was changed.
Windows checks do not claim a macOS/Linux execution result.

Verification: desktop build succeeded; 113 targeted field/Tidy3D/parser tests
and 14 cloud-flow/walkthrough tests passed on Windows. The four committed
screenshots were opened and inspected. CI installs numpy/xarray for the Python
conversion tests; only the additional SDK configuration check is optional there.

## Walkthrough

![Existing credit confirmation](00-credit-confirmation.png)

![Synthetic wavelength field at 1500 nm](01-field-1500nm.png)

![Synthetic wavelength field at 1600 nm](02-field-1600nm.png)

![Optional field unavailable, S-parameters retained](03-field-unavailable.png)
