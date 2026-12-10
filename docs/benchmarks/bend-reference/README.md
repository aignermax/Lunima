# Routed bend excess-loss benchmark

This is a numerical characterization, not fabrication validation. Physics owner:
[@aignermax](https://github.com/aignermax/Lunima/issues/1668#issuecomment-7561097399).
The radius/wavelength matrix, tolerance, geometry and grid pair were approved on
2026-12-09 **before** collecting these results. No compact coefficients are fitted.

**Result:** the compact model **underestimates** the excess bend loss of this
reference at every sampled radius and wavelength. There are **3 agree, 18 diverge,
0 inconclusive** points under the approved grid-uncertainty rule. The six radii from
0.75 to 5 µm diverge. The three **R=10 µm** points pass only because both values lie
below the absolute 0.02 dB floor: Lunima predicts 0.0003 dB against a 0.0020–0.0058 dB
reference, 7–19× too low. Their grid indicator is itself sizeable (0.0013 dB, about
31 % of the 1500 nm reference). This is not evidence that the model is accurate at
10 µm, only that the single-bend error is small in absolute terms there. A circuit
with many bends accumulates this underestimate, and the evidence does not establish
a continuous radius range or other wavelengths.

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
excess set to **zero**. The SOI coefficients are 0.056 dB at 1 µm, decay length
0.43 µm, minimum calibrated radius 1 µm, and junction loss 0.015 dB at 1 µm.
The existing steeper extrapolation applies at R=0.75 µm. Python reproduces this
frozen formula; the C# test checks every CSV prediction against the production
calculator and verifies propagation cancellation with an equal-length straight.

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
Disagreement is a benchmark result, not a failing CI test or a coefficient-fit request.

## Engineering interpretation

All losses and grid differences below are in dB. Reference values use 80 px/µm;
`max u_grid` is the maximum over the three wavelengths at that radius.
The [CSV](comparison.csv) retains each wavelength's individual tolerance, uncertainty,
straight/bend transmission, compact contributions and classification.

| Radius (µm) | Compact | Reference 1500 nm | Reference 1550 nm | Reference 1600 nm | max u_grid | All three points |
|---|---:|---:|---:|---:|---:|---|
| 0.75 | 0.232469 | 1.931049 | 1.976086 | 2.030102 | 0.011734 | diverge |
| 1 | 0.086000 | 0.854867 | 0.927848 | 1.010841 | 0.002152 | diverge |
| 1.5 | 0.030840 | 0.274293 | 0.260409 | 0.261355 | 0.002770 | diverge |
| 2 | 0.012973 | 0.164334 | 0.168194 | 0.173404 | 0.008244 | diverge |
| 3 | 0.003868 | 0.077466 | 0.075880 | 0.073425 | 0.004529 | diverge |
| 5 | 0.001205 | 0.036080 | 0.029726 | 0.022936 | 0.001805 | diverge |
| 10 | 0.000300 | 0.004156 | 0.002030 | 0.005773 | 0.001305 | agree |

![Normalized excess loss at the three sampled wavelengths](excess-loss.png)

Lines connect samples, not validated interpolation. The y axis is logarithmic above
0.02 dB and linear below it so the small losses remain visible. Error bars denote
the grid difference, not a statistical confidence interval.

The straight controls have maximum absolute insertion loss **0.00005943 dB** across
all lengths, wavelengths and both grids. Their slight numerical gain/loss is retained
in the normalization. Every grid difference is below half its point's tolerance;
this explains the zero inconclusive count, without implying complete numerical convergence.

The sampled radii 0.75, 1, 1.5, 2, 3 and 5 µm **diverge at all three wavelengths**
under the approved fine-grid comparison. Lunima underestimates this reference.
Its steeper extrapolation below 1 µm is not a conservative upper bound for this 2D
device: the R=0.75 µm reference is around 2 dB, versus roughly 0.23 dB compact loss.

R=5 µm at 1600 nm deserves special caution: the coarse-grid reference is about
0.021131 dB, the fine-grid reference about 0.022936 dB, and Lunima predicts 0.001205 dB.
The coarse-grid difference would pass the 0.02 dB floor, but the fine-grid difference
does not. The 0.001805 dB grid indicator remains below half the tolerance, so the
approved rule calls this **diverge**, not inconclusive. The classification is therefore
boundary-sensitive; two grids do not establish a rigorous error interval.

Below 0.08 dB reference loss, the **absolute 0.02 dB floor** governs acceptance.
A point that agrees there need not have 25% relative accuracy. Nor does a passing
single-bend comparison establish the cumulative accuracy of a circuit with many bends.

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

The reference width is **500 nm**, whereas the compact coefficients derive from
**445 nm** SOI wires. The effective-index reduction cannot model vertical radiation
or reconstruct a full-vector 220 nm stack. The compact coefficients came from
representative measured curves, not this 2D device. Dispersion, roughness, absorption,
fabrication variation and process-specific calibrations are absent. These differences
prevent assigning a measured mismatch solely to a faulty radiation or junction term.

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
