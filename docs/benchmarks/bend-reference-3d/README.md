# 3D FDTD bend excess-loss reference (SOI 220 nm strip)

Tracking issue: [#1723](https://github.com/aignermax/Lunima/issues/1723).

**Status: convergence probe only.** The full sweep has not been run yet; nothing here
may be used to calibrate `BendLossPresets.SoiStrip` until the sweep is complete, hashed,
and agrees with the measured anchors (see [Acceptance](#acceptance)).

**Probe finding:** at R = 2 µm, 500 nm, 1550 nm the 3D excess loss is **0.066-0.071 dB/90°**
(three grids, two PML distances), about **5x the Vlasov anchor** of 0.013 dB/90° for a
narrower 445 nm guide (which should lose *more*, not less). The anchor check therefore
reads *diverge*. Before the sweep is trusted, the anchor's cladding must be confirmed: this
model is fully SiO2-clad, and an air top cladding (exposed sidewalls) would cut bend loss
strongly. Until that is settled, neither the anchors nor this probe may drive calibration.

## Why a 3D reference

The 2D effective-index reference in [`../bend-reference/`](../bend-reference/README.md)
(#1668, #1700) reduces the 220 nm stack to a slab index of 2.848. That reduction cannot
represent vertical confinement, and a physics review found it overestimates real SOI
strip bend loss by about 10-20x at small radii. Published anchors for 445 x 220 nm strips:
Vlasov & McNab, Opt. Express 12, 1622 (2004): 0.086 dB/90° at R = 1 µm and 0.013 dB/90°
at R = 2 µm (1550 nm); Kakihara et al., Opt. Express 14(23) (2006).

## Method

| Setting | Definition ([`experiment.json`](../../../scripts/bend_reference_3d/experiment.json)) |
|---|---|
| Stack | 220 nm Si core (n = 3.476) in SiO2 (n = 1.444) above and below; constant indices, no dispersion |
| Widths | 500 nm and 450 nm |
| Radii | 1, 1.5, 2, 3, 5, 10 µm (centreline) |
| Wavelengths | 1500, 1550, 1600 nm from one broadband pulse per run (`fwidth` 0.25) |
| Geometry | Exact circular annulus (two cylinders, quadrant masks) with tangent straight arms running into the PML |
| Mode | TE0 (`EVEN_Z`, band 1); `Mirror(Z)` symmetry halves the volume (exact for the symmetric cladding) |
| Planes | Mode monitors 1 µm before the arc and 1 µm after it; window 2 µm laterally x full non-PML height |
| Clearance | 2 µm cladding from the guide edge laterally (outer side of the bend), 1 µm vertically, then a 1 µm PML |
| Grids | Sweep pair 32 / 40 px/µm (220 nm core = 7 / 9 cells); probe ladder 24 / 32 / 40 |
| Stop | Fields at the output plane decayed by 1e-8 (checked every 25 time units) after the source |
| Solver | Meep 1.25.0 (conda-forge `pymeep` MPI/MPICH build; module reports `1.25.0-beta`), MPB 1.11.1 |

The normalization is identical to the 2D reference and reuses its code
(`scripts/bend_reference/compare.py`: `transmission`, `loss_db`):

    T = |a_out,+|^2 / |a_in,+|^2      (eigenmode coefficients, forward TE0)
    excess loss per 90° = -10 log10(T_bend / T_straight)

with a straight guide whose monitor separation equals the bend's centreline length
(2 x 1 µm + πR/2), so propagation, source and monitor discretization errors cancel. The
result therefore includes both radiation and the straight-to-bend mode mismatch at the two
junctions, which is what a cascaded-bend measurement such as Vlasov's also sees.

Debian's MPI Meep package is built without MPB (no eigenmode sources), hence the conda image.

## Convergence probe (R = 2 µm, w = 500 nm)

Raw JSON, logs and [`probe/manifest.json`](probe/manifest.json) are committed;
`scripts/tests/test_bend_reference_3d.py` re-checks the hashes and that every run carries
the SHA-256 of the checked-in `experiment.json`, `collect.py` and `plan.py`.

Excess loss per 90° (dB):

| Grid (px/µm) | PML distance | 1500 nm | 1550 nm | 1600 nm |
|---|---|---|---|---|
| 24 | 2 µm | 0.0549 | 0.0661 | 0.0880 |
| 24 | 3 µm | 0.0549 | 0.0661 | 0.0880 |
| 32 | 2 µm | 0.0548 | 0.0677 | 0.0855 |
| 40 | 2 µm | 0.0581 | 0.0705 | 0.0892 |

- **PML distance:** 2 µm and 3 µm agree to five digits. A first probe with 1 µm clearance
  (not committed; superseded recipe) gave the same values, so the absorber does not touch
  the radiating tail.
- **Resolution:** the spread between the two finest grids (32 -> 40) is 0.003 dB at
  1500/1550 nm and 0.004 dB at 1600 nm, about 5 % of the value; the ladder is not yet
  monotone (24 -> 32 -> 40 at 1550 nm: 0.066, 0.068, 0.071), so a 48 px/µm point is
  advisable before final sign-off of the small-radius values.
- **Straight reference:** T_straight = 1.0005-0.9999 at 40 px/µm (0.9999-1.0011 at 24),
  i.e. source and monitor discretization errors are below 0.1 % and cancel in the ratio.
- **Anchor (Vlasov, R = 2 µm, 1550 nm):** 0.013 dB/90° (445 nm) vs 0.0705 dB/90° (500 nm,
  40 px/µm, spread 0.0028 dB) -> *diverge*, see the status note above.

## Runtime and memory

Measured on the Windows dev machine (Docker Desktop / WSL2, 24 logical CPUs, 23 GB),
four points running concurrently with four MPI ranks each, while another Meep container
was also active. Simulated time is about 100 Meep units for R = 2 µm (pulse + decay).

| Point (R = 2 µm, 500 nm) | Grid | Simulated voxels (after z mirror) | Wall time | Peak RSS (all ranks) |
|---|---|---|---|---|
| bend | 24 | 2.0 M | 405 s | 0.75 GB |
| straight | 24 | 1.8 M | 337 s | 0.71 GB |
| bend | 32 | 4.7 M | 1188 s | 1.19 GB |
| straight | 32 | 4.1 M | 1041 s | 1.10 GB |
| bend | 40 | 9.3 M | 2252 s | 1.85 GB |
| straight | 40 | 8.1 M | 2161 s | 1.69 GB |

Throughput is 25-33 M voxel-steps/s per four-rank point under that load. Eight ranks per
point were slower than four for the same cell (WSL2 scaling), so parallelism comes from
running points concurrently. Memory is about 0.2 kB per simulated voxel.

## How to run the full sweep

From the repository root (Docker with Linux containers; Windows, macOS or Linux). The run
is resumable: points whose JSON carries the hashes of the current `experiment.json`,
`collect.py` and `plan.py` are skipped; everything else is recomputed. `manifest.json`
(SHA-256 of every raw JSON and log) is rewritten after each finished point.

PowerShell:

```powershell
docker build -t lunima-bend-reference-3d scripts/bend_reference_3d
docker run --rm -v "${PWD}:/repo" lunima-bend-reference-3d python3 scripts/bend_reference_3d/run_sweep.py docs/benchmarks/bend-reference-3d/raw --set sweep --jobs 3
docker run --rm -v "${PWD}:/repo" lunima-bend-reference-3d python3 scripts/bend_reference_3d/analyze.py docs/benchmarks/bend-reference-3d/raw --csv docs/benchmarks/bend-reference-3d/comparison.csv
```

bash:

```bash
docker build -t lunima-bend-reference-3d scripts/bend_reference_3d
docker run --rm -v "$PWD:/repo" lunima-bend-reference-3d python3 scripts/bend_reference_3d/run_sweep.py docs/benchmarks/bend-reference-3d/raw --set sweep --jobs 3
docker run --rm -v "$PWD:/repo" lunima-bend-reference-3d python3 scripts/bend_reference_3d/analyze.py docs/benchmarks/bend-reference-3d/raw --csv docs/benchmarks/bend-reference-3d/comparison.csv
```

(Git Bash on Windows: prefix `MSYS_NO_PATHCONV=1` and use `"$(pwd -W):/repo"`.)
`--jobs` points run concurrently with `mpi_ranks` (4) MPI ranks each; on this machine
four ranks per point scaled better than eight. Source files must keep LF line endings
(`.gitattributes`): run provenance hashes their bytes. Re-running the probe:
`... run_sweep.py docs/benchmarks/bend-reference-3d/probe --set probe --jobs 4`.

**Estimated full-sweep duration:** 48 points (2 widths x 6 radii x 2 grids x 2 kinds).
With the measured throughput, simulated time scaled with the reference path length, and
cell volume from `plan.voxel_estimate`: about 46 point-hours in total. The largest point
(R = 10 µm, 40 px/µm bend, 36 M voxels, ~7 GB) takes about 4.8 h. With `--jobs 3`
(recommended: the two R = 10 µm bends at 40 px/µm start together and need ~14 GB) the
sweep runs about **15-16 h**; `--jobs 4` is ~12 h if 23 GB is free. It can be stopped and
resumed at any time; only unfinished points are recomputed.

## Acceptance

From #1723, in order:

1. Convergence in resolution (three levels) and PML distance documented — probe above.
2. Runtime budget documented — above.
3. Full sweep run; raw JSON, logs and `manifest.json` committed.
4. Agreement with the Vlasov / Kakihara anchors: `analyze.py` compares each anchor with
   the nearest simulated width (450 nm for the 445 nm anchors) at the finest resolution.
   The grid spread (finest minus next finest) must be at most half the tolerance
   `max(0.01 dB, 30 %)`, otherwise the point is *inconclusive*, never *agree*.
5. Only then calibrate the `SoiStrip` default from the 3D data, in a separate PR.

Known differences to the anchors: 445 nm vs 450 nm width; the anchor top cladding and
exact sidewall geometry should be confirmed against the paper before sign-off; constant
indices (Si dispersion over 1500-1600 nm is about 0.01 in index).
