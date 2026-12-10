# Routed bend excess-loss benchmark

This is a numerical characterization, not fabrication validation. Physics owner:
[@aignermax](https://github.com/aignermax/Lunima/issues/1668#issuecomment-7561097399).
The radius/wavelength matrix, tolerance, geometry and grid pair were approved on
2026-12-09 **before** collecting these results. The raw reference data were collected
without any fit; the SOI preset was calibrated to them afterwards in a separate step
(issue #1713, see [Calibration](#calibration)).

**Result (calibrated preset):** **21 agree, 0 diverge, 0 inconclusive**. The
recalibrated `BendLossPresets.SoiStrip` agrees with the fine-grid reference at every
sampled radius (0.75–10 µm) and wavelength (1500–1600 nm); the largest residual is
0.64 of the tolerance (R=1 µm, 1600 nm).

**Original result (pre-calibration preset, PR #1700):** the former Vlasov & McNab
coefficients **underestimated** the excess loss everywhere: 3 agree, 18 diverge. The
six radii from 0.75 to 5 µm diverged; R=10 µm passed only under the absolute 0.02 dB
floor (0.0003 dB against 0.0020–0.0058 dB). The R=10 µm grid indicator is itself
sizeable (0.0013 dB, about 31 % of the 1500 nm reference), so agreement there means a
small absolute single-bend error, not relative accuracy.

## Frozen experiment

Inputs: [`experiment.json`](../../../scripts/bend_reference/experiment.json).
Solver: Meep **1.25.0**, Debian `python3-meep`/`libmeep30` **1.25.0-2**, serial CPU,
Python 3.11.2. The Dockerfile pins the base image digest and solver package version.
Each raw file records its UTC collection time, platform, solver version, and SHA-256
of both the input JSON and collection script. `manifest.json` hashes the artifacts.
Clearance, modal-window size, pulse width, polygon resolution and decay settings below
are explicit numerical implementation choices frozen before collection. The owner
approved the physical geometry, matrix, grid pair and decision rule; these additional
settings have not been independently converged or separately certified.

| Setting | Definition |
|---|---|
| Stack | SOI 220 nm, reduced to 2D; height is contextual, not a meshed z dimension |
| Materials | Real, constant indices 2.848 core / 1.444 cladding; no dispersion or absorption |
| Geometry | 500 nm width, one 90° circular bend; 4 µm tangent straight arms before PML |
| Radii | 0.75, 1, 1.5, 2, 3, 5, 10 µm, centerline radius |
| Wavelengths | 1500, 1550, 1600 nm, exact frequency samples from one broadband pulse per geometry/grid |
| Mode | Fundamental TE-like, in-plane E / out-of-plane Hz, `EVEN_Z`, eigenmode band 1 |
| Reference planes | 2 µm before arc entrance and 2 µm after arc exit, normal to propagation |
| Modal windows | 3 µm across each guide, including evanescent tails |
| Source | Eigenmode source 1 µm before input plane; Gaussian `fwidth=0.15` in inverse µm |
| Grid | Cartesian 40 and 80 px/µm (25 and 12.5 nm), dielectric subpixel averaging |
| Boundaries | 1 µm Meep PML on every side; guide continues through PML; no symmetry reduction |
| Clearance | 2 µm from outer centerline extent to transverse PML; bend cell `(R+8)²` µm² |
| Time step | Meep 1.25.0 default Courant 0.5 |
| Pinned solver defaults | Quadratic PML, `R_asymptotic=1e-15`, `mean_stretch=1`; subpixel tolerance 1e-4, maximum 100000 evaluations |
| Eigenmode solver | Meep/MPB resolution defaults to twice the field-grid resolution; eigenvalue tolerance 1e-12 for source and decomposition |
| Stopping | After source ends, Hz power at output decays by 1e-9 over 50 Meep time units |
| Arc representation | Annular polygon, 512 sections; maximum centerline sagitta <0.012 nm at R=10 µm |

In unshifted coordinates the arc runs from `(0,0)` to `(R,R)`, with center `(0,R)`.
The port planes are `(-2,0)` and `(R,R+2)`. The simulation translates this geometry
to the cell center. The straight control unfolds the same centerline distance
`D = 4 + πR/2` between its planes, with the same source-to-input distance,
output-to-PML distance, width, materials, modal windows, pulse and grid.
Coordinates differ because the control is unfolded; optical reference distances match.
Meep rounds nonintegral cell extents to the nearest pixel (recorded in the straight-run
logs); the requested port coordinates and geometric path length remain those above.

![Actual baseline dielectric grid and reference planes](geometry.png)

Regenerate this geometry check inside the container with
`timeout 60 python3 /work/inspect_geometry.py /work/geometry.png`.

Meep computes forward and backward eigenmode coefficients separately at both ports.
The raw files store their squared magnitudes (powers), not amplitudes or total flux.
Their absolute units follow the arbitrary source normalization; only ratios are used.
For each geometry, `T = P_output,forward / P_input,forward`.
Then `L_reference = -10 log10(T_bend / T_straight)`; the fine-grid value is the
reported reference, and `u_grid = |L_80 - L_40|` is the approved uncertainty indicator.
Backward powers are retained as diagnostics, not subtracted from incident power.
Loss here includes radiation, reflection and conversion out of the selected fundamental
mode. Power arriving in another guided mode is not counted as fundamental transmission.
This experiment does not separately identify radiation along the arc and transition
loss: only their combined fundamental-mode excess is compared with the compact sum.

## Compact counterpart and decisions

[`ConnectionLossCalculator`](../../../Connect-A-Pic-Core/LightCalculation/BendLoss/ConnectionLossCalculator.cs)
at revision `64a603b027a4acdfd31f3fb72347b693745fa5f9` is exercised by
`NormalizedBendReferenceTests` on a straight–arc–straight `RoutedPath` between the
same reference planes, using `BendLossPresets.SoiStrip`.

`L_compact = L_radiation(R,90°) + 2 J(1/R)` with propagation and optional flat
excess set to **zero**. The calibrated SOI coefficients are 0.21 dB at 1 µm, decay
length 0.18 µm, minimum calibrated radius 0.75 µm, and junction loss 0.32 dB at 1 µm
(formerly 0.056 dB, 0.43 µm, 1 µm and 0.015 dB). The steeper extrapolation applies
only below 0.75 µm. Python reproduces this frozen formula; the C# test checks every
CSV prediction against the production calculator and verifies propagation
cancellation with an equal-length straight.

For nonzero propagation `α` in dB/cm, both paths would contain `α D / 10000` dB.
Subtracting the straight's dB loss removes that term exactly. It does **not** remove
the two straight↔bend transitions. The compact model has no wavelength argument:
its prediction is repeated across this band, whereas the FDTD mode changes with λ.
It also has no explicit refractive-index, width or polarization argument. Selecting
the SOI family therefore does not make its fitted device identical to this reference.

Agreement requires `|L_compact - L_80| <= max(0.02 dB, 0.25 L_80)`.
First, mark **inconclusive** wherever `u_grid` exceeds half that tolerance.
Equality at either limit passes. Negative reference loss is retained, flagged
inconclusive as a passivity diagnostic, and never clipped to zero. This conservative
invalid-reference guard does not change the approved positive-loss comparison.
Disagreement is a benchmark result. Since the calibration (#1713) the Python tests
additionally pin that the published coefficients agree at every point.

## Engineering interpretation

All losses and grid differences below are in dB. Reference values use 80 px/µm;
`max u_grid` is the maximum over the three wavelengths at that radius.
The [CSV](comparison.csv) retains each wavelength's individual tolerance, uncertainty,
straight/bend transmission, compact contributions and classification.

`max |Δ|/tol` is the largest tolerance-normalised residual of the three wavelengths
(≤ 1 agrees). "Former" is the pre-calibration preset of PR #1700.

| Radius (µm) | Compact | Former | Reference 1500 nm | Reference 1550 nm | Reference 1600 nm | max u_grid | max \|Δ\|/tol | All three points |
|---|---:|---:|---:|---:|---:|---:|---:|---|
| 0.75 | 1.979960 | 0.232469 | 1.931049 | 1.976086 | 2.030102 | 0.011734 | 0.10 | agree |
| 1 | 0.850000 | 0.086000 | 0.854867 | 0.927848 | 1.010841 | 0.002152 | 0.64 | agree |
| 1.5 | 0.297502 | 0.030840 | 0.274293 | 0.260409 | 0.261355 | 0.002770 | 0.57 | agree |
| 2 | 0.160812 | 0.012973 | 0.164334 | 0.168194 | 0.173404 | 0.008244 | 0.29 | agree |
| 3 | 0.071114 | 0.003868 | 0.077466 | 0.075880 | 0.073425 | 0.004529 | 0.32 | agree |
| 5 | 0.025600 | 0.001205 | 0.036080 | 0.029726 | 0.022936 | 0.001805 | 0.52 | agree |
| 10 | 0.006400 | 0.000300 | 0.004156 | 0.002030 | 0.005773 | 0.001305 | 0.22 | agree |

![Normalized excess loss at the three sampled wavelengths](excess-loss.png)

Lines connect samples, not validated interpolation. The y axis is logarithmic above
0.02 dB and linear below it so the small losses remain visible. Error bars denote
the grid difference, not a statistical confidence interval.

The straight controls have maximum absolute insertion loss **0.00005943 dB** across
all lengths, wavelengths and both grids. Their slight numerical gain/loss is retained
in the normalization. Every grid difference is below half its point's tolerance;
this explains the zero inconclusive count, without implying complete numerical convergence.

With the calibrated preset all sampled points agree. Remaining residuals, documented
rather than fitted away:

- **Wavelength.** The compact model has no wavelength argument. At R ≤ 1 µm the
  reference rises with λ (R=1 µm: 0.85 → 1.01 dB, ±8 %); one coefficient set sits near
  1500–1550 nm and is 16 % low at 1600 nm, inside the 25 % tolerance.
- **R=1.5 µm** is over-predicted by 8–14 % at all wavelengths: the two-term form
  cannot bend exactly through the radiation-to-junction crossover.
- **R ≥ 3 µm** falls under the absolute 0.02 dB floor. There the model follows
  0.64 dB·µm²/R² (two junctions) and is up to 29 % low at R=5 µm, 1500 nm
  (0.026 vs 0.036 dB) and 1.1–3× high at R=10 µm (0.0064 vs 0.002–0.006 dB), where the reference is of the
  same order as its 0.0013 dB grid indicator.

Below 0.08 dB reference loss, the **absolute 0.02 dB floor** governs acceptance.
A point that agrees there need not have 25% relative accuracy. Nor does a passing
single-bend comparison establish the cumulative accuracy of a circuit with many bends.

## Calibration

[`calibrate.py`](../../../scripts/bend_reference/calibrate.py) (standard library,
deterministic) fits the existing `BendLossModel` form, unchanged, to the 21 fine-grid
points:

```text
L(R) = L_ref · exp(−(R − 1 µm) / D) + 2 · J_ref · (1 µm / R)²       dB per 90° corner
```

Residuals are weighted by the approved tolerance `max(0.02 dB, 0.25 L_80)`, so the fit
minimises what the benchmark judges. For each `D` on a 1 nm scan, `L_ref` and `J_ref`
follow from exact non-negative weighted least squares. Results are written to
[`calibration.json`](calibration.json); the published preset rounds them to two
significant digits.

| Coefficient | Former | Fitted | Published |
|---|---:|---:|---:|
| `L_ref` radiation at 1 µm (dB/90°) | 0.056 | 0.2132 | 0.21 |
| `D` decay length (µm) | 0.43 | 0.176 | 0.18 |
| `J_ref` one junction at 1 µm (dB) | 0.015 | 0.3215 | 0.32 |
| `R_cal` calibrated minimum radius (µm) | 1 | 0.75 | 0.75 |

The form already captures the radius dependence: radiation dominates below ~1.5 µm,
the 1/R² straight↔bend mode mismatch above. No wavelength term was added because the
band variation (≤ ±8 %) is well inside the tolerance and the routed-loss calculator
has no wavelength input; adding one would add parameters without changing a verdict.

**Held-out checks** (in `calibration.json`, not used for the published constants):

- Leave one wavelength out (fit two, judge the third): 7/7 agree for each of
  1500, 1550 and 1600 nm; worst residual 0.68 of the tolerance (1600 nm held out).
- Leave one radius out: R = 1.5–10 µm each predicted within tolerance (worst 0.97,
  at 1.5 µm); `J_ref` stays within 0.31–0.34 dB across folds. Leaving out 0.75 or
  1 µm fails (radiation term unconstrained with one small radius left): the two
  radiation parameters rest on the two smallest radii only. Hence the steeper
  extrapolation below `R_cal` = 0.75 µm stays in place.

**Physical caveat.** The reference is an effective-index 2D model of a 500 nm wire.
The former coefficients came from measured 3D 445 nm wires (Vlasov & McNab), which
lose about 0.09 dB per 90° at 1 µm, ten times less. The calibrated preset therefore
errs on the lossy side for real 3D strips; a PDK with measured bend data should
override it (`bendLoss` block, [BEND-LOSS-MODEL.md](../../BEND-LOSS-MODEL.md)).

At R=2 µm and 1550 nm, the fine-grid reference is about 0.1682 dB versus the
playground diagnostic's 0.1592 dB. The roughly 0.009 dB difference is not a formal
cross-solver pass/fail: the planes, grid, PML and normalization differ as described below.

## Reproduce

From the repository root, with Docker (Linux containers) on Linux, macOS or Windows:

```text
docker build -t lunima-bend-reference scripts/bend_reference
docker run --name bend-reference --memory 4g --cpus 2 -d lunima-bend-reference sleep 21600
docker cp scripts/bend_reference/. bend-reference:/work/
docker exec bend-reference timeout 7200 python3 /work/run_matrix.py /work/raw --timeout 1800
docker exec bend-reference timeout 60 python3 /work/compare.py /work/raw /work/results --plot
docker cp bend-reference:/work/raw ./new-bend-raw
docker cp bend-reference:/work/results ./new-bend-results
docker stop bend-reference
```

Use a fresh output directory; collection refuses overwrites. Each of 28 simulations
has a wall timeout and its own log. If a timeout occurs, retain its log and do not
classify the incomplete matrix. Solver runs are deliberately absent from CI.
No GPU, real hardware, proprietary solver, or external compute service is used.

Recalculate the committed CSV without Meep (Python standard library only):

```text
python3 scripts/bend_reference/compare.py docs/benchmarks/bend-reference/raw new-bend-results
python3 -m unittest scripts.tests.test_bend_reference
python3 scripts/run_tests.py NormalizedBendReference --timeout 600
```

Use `py` instead of `python3` on Windows. Add `--plot` to the comparison command
with Matplotlib installed (the container pins 3.6.3). The plot shows all three wavelengths
with both grids and the grid-difference error bars. CSV precision is preserved; printed
digits do not imply that much physical accuracy.

## Playground cross-check

The linked compressed preset decodes to `preset=bend`, `p={}`, indices 2.848/1.444,
2D material mode, 1500–1600 nm, 101 samples, 16 cells per core wavelength, 12 PML
cells, Courant 0.5, -50 dB energy stopping and a 5 ps maximum. Its stack descriptor
has `disp=true`, but `mat=2d` selects constant indices. The upstream default radius
is currently **1.5 µm**, so the diagnostic explicitly sets **R=2 µm** as approved.

`playground-r2.json` records a fresh run of the playground's CPU engine, including
the complete scene, input powers, grid, stopping diagnostic, Node version and hashes
of its three upstream modules. Reproduce with:

```text
node scripts/bend_reference/playground.mjs new-playground-r2.json
```

The script downloads only hash-matching source into a temporary directory, uses a
300-second compute limit, and aborts on source changes. The upstream modules are
not vendored. This is a supplementary cross-check, not the fixed CI reference.
Its mode window is 1.8 µm, input/output planes are 2.6/1.4 µm from the arc, grid
spacing is 34.015 nm, PML about 0.408 µm, and it has no equal-length straight control.
Its straight-arm lengths and transverse clearances also differ; the saved scene
records their coordinates, rather than treating this diagnostic as the same device.
Thus its 1550 nm fundamental transmission (0.9640064, 0.15920 dB insertion loss)
is diagnostic only. Total transmitted flux is 0.9834347 and must **not** be substituted
for fundamental-mode power. The benchmark requires the guided-mode contribution.

Sources: [linked playground preset](https://www.kithminrw.com/silicon-photonics-lasers-tutorial/playground/#zJY9NboMwEIXv8tYjZLuQRrPuusoVDJ60Vo2xsEnSIu4eTbMbjd7ft-MGtoSySpUGxig5gFDA-0GYllXArjv3Z8KUfADbru97wuxV7VRbm59-wDtiAKMuEYQGNp1zhJr8CDaEEGsBt3WTg1DjrIY0x6yJAyHN_qHniVCWmFsFW2MJn2CrvzmBrdNF2-rzf_xAmO7gq09VCEEm__sxggej6x6XCh4Ikr9iFjD81hZo9Zs2Bw0wClIUynTvB-EW5Q7G959CFRHFufraQC_3a_0T),
[Meep mode-decomposition documentation](https://meep.readthedocs.io/en/latest/Python_Tutorials/Mode_Decomposition/),
and [Lunima coefficient provenance](../../BEND-LOSS-MODEL.md).

## Limits

The reference is a **500 nm** wire; the former compact coefficients derived from
measured **445 nm** SOI wires, the calibrated ones from this 2D device. The
effective-index reduction cannot model vertical radiation or reconstruct a full-vector
220 nm stack, so the calibration transfers these 2D limits into the preset. Dispersion,
roughness, absorption, fabrication variation and process-specific calibrations are
absent. The experiment measures only the combined corner loss, so the split between
the fitted radiation and junction terms is a model assumption, not a measurement.

Two grids provide a numerical sensitivity indicator, not a rigorous error bound or
an extrapolation to zero cell size. PML thickness, lateral clearance, mode-window size
and decay criterion are fixed rather than independently converged. The pointwise
output decay test is not a global energy bound. Phase-sensitive recoupling between
the two transitions is present in FDTD but absent from the additive compact model.
Do not extend the conclusion to other widths, polarizations, wavelengths, Euler
bends, foundries or fabrication readiness.

## Verification performed

- 28 completed Meep simulations on Linux/WSL2 Docker, plus the independent playground
  CPU diagnostic; every raw record passed version, script-hash and matrix validation.
- Dockerfile build and Core build succeeded. The test project compiled successfully.
- `py -m unittest scripts.tests.test_bend_reference -v`: **9 passed**, including
  complete raw-to-CSV reproduction, artifact hashes, normalization, tolerance boundaries,
  uncertainty precedence and rejection of invalid/missing/duplicate data.
- `py scripts/run_tests.py --filter 'FullyQualifiedName~NormalizedBendReferenceTests|FullyQualifiedName~ConnectionLossCalculatorTests|FullyQualifiedName~BendLossModelTests' --timeout 600 --lock-timeout 30`:
  **46 passed, 0 failed, 0 skipped** on Windows/.NET 10; the helper also rebuilt dependencies.
- Geometry and excess-loss plots were visually inspected. The staged source-size
  guard and whitespace checks passed. No UI was changed or UI screenshots required.
- Native Linux/macOS .NET runs and the full suite were not run locally. Existing CI
  discovers both the Python fixture tests and xUnit tests; it does not rerun Meep.
- Calibration (#1713): `py -m unittest scripts.tests.test_bend_reference` **14 passed**
  (adds calibration reproduction, constant mirroring, all-points agreement, held-out
  wavelengths, passivity/monotonicity). Raw data, `experiment.json` and `collect.py`
  are unchanged, so every raw provenance hash still validates.
