# 3D FDTD bend excess-loss reference (SOI 220 nm strip)

Tracking issue: [#1723](https://github.com/aignermax/Lunima/issues/1723).

**Status: extended convergence probe and full sweep done (10.12.2026).** Raw JSON, logs and
`manifest.json` are in [`probe-convergence/`](probe-convergence/) and [`raw/`](raw/); the
excess-loss table is [`comparison.csv`](comparison.csv). Calibrating
`BendLossPresets.SoiStrip` from these numbers is a separate follow-up.

**Convergence (prism bend, R = 2 µm, 500 nm, 1550 nm):** 0.0660 / 0.0697 / 0.0710 / 0.0721
dB/90° at 32 / 40 / 48 / 56 px/µm. The increments are 3.7 / 1.3 / 1.1 mdB; relative to the
grid ratios that is an observed order of about 0, and at 1500 nm the last increment grows
again (3.2 / 0.8 / 1.0 mdB). The series is therefore **not yet asymptotic** (Acceptance 1 is
not met). A Richardson estimate with p = 2 from 48 / 56 gives about 0.075 dB/90°, which puts
the 40 px/µm sweep about 7 % low and 32 px/µm about 12 % low; treat these as lower bounds of
the grid error. The `uncertainty_db` column (|n40 - n32|) underestimates the grid error
accordingly. The seamed CSG bend at 32 px/µm differs from the prism by only 1.7 mdB.

**Sweep (excess loss in dB/90°, 1550 nm, 40 px/µm; 32 px/µm in brackets):**

| R (µm) | 450 nm | 500 nm |
|---|---|---|
| 1 | 0.452 (0.431) | 0.425 (0.405) |
| 1.5 | 0.147 (0.141) | 0.163 (0.162) |
| 2 | 0.068 (0.066) | 0.070 (0.066) |
| 3 | 0.028 (0.027) | 0.029 (0.028) |
| 5 | 0.011 (0.009) | 0.011 (0.010) |

**Open before calibration: R = 1.5 µm.** There the 450 nm wire loses less than the 500 nm
wire, and the 500 nm loss falls with wavelength (0.179 / 0.163 / 0.162 dB at 1500 / 1550 /
1600 nm) while every other point rises strongly. A code error is unlikely (generic geometry,
T_straight about 1.000, back-reflection below 1e-4), so the data suggest an oscillating
share of about ±0.03-0.05 dB: interference of the two junctions, which depends on the arc
length, or radiation still overlapping the output monitor only 1 µm behind the bend.
Re-run R = 1.5 µm with `output_offset_um` 2-3 µm plus an intermediate radius before fitting
loss against R. 1500 and 1600 nm values are in `comparison.csv`.

**First-probe finding** ([`probe/`](probe/), frozen recipe of commit `a0768bc3`, seamed
cylinder/block bend): R = 2 µm, 500 nm, 1550 nm gives **0.066-0.071 dB/90°**. That loss
includes both junctions, so it is plausible for a fully oxide-clad 500 nm wire. The grid
increments *grow* from 24 to 32 to 40 px/µm, and 1500 nm is not monotone. This is not
asymptotic convergence yet. A 16 px/µm smoke test also shows the overlap seams of the
old construction move the result by about 0.02 dB. The bend is therefore now one seamless
prism (below), and the extended probe quantifies both effects.

**Anchors:** Vlasov & McNab (2004) report 0.086 / 0.013 dB/90° at R = 1 / 2 µm for
445 x 220 nm wires. Their wires were most likely air-clad, and this is not yet verified
from the full text. An air-clad wire is not comparable with this SiO2-clad model.
`experiment.json` records each anchor's cladding. `analyze.py` reports an anchor whose
cladding differs as *not comparable*, never as agree or diverge.

## Why a 3D reference

The 2D effective-index reference in [`../bend-reference/`](../bend-reference/README.md)
(#1668, #1700) reduces the 220 nm stack to a slab index of 2.848. That reduction cannot
represent vertical confinement. A physics review found that it overestimates real SOI strip
bend loss by about 10-20x at small radii.

## Method

| Setting | Definition ([`experiment.json`](../../../scripts/bend_reference_3d/experiment.json)) |
|---|---|
| Stack | 220 nm Si core (n = 3.476) in SiO2 (n = 1.444) above and below; constant indices, no dispersion |
| Widths | 500 nm and 450 nm |
| Radii | 1, 1.5, 2, 3, 5 µm (centreline); R = 5 µm flagged *marginal* (near the ~0.003 dB numerical floor); R = 10 µm dropped (below the floor, >50 % of the cost) |
| Wavelengths | 1500, 1550, 1600 nm from one broadband pulse per run (`fwidth` 0.25) |
| Geometry | `bend`: one `mp.Prism`. The input arm, the quarter annulus (128 sections, vertices on the circles) and the output arm form one outline, with no overlapping objects. `bend-csg`: the earlier cylinders + masks + blocks, kept only for the seam comparison |
| Mode | TE0 (`EVEN_Z`, band 1); `Mirror(Z)` symmetry halves the volume (exact for the symmetric cladding) |
| Planes | Input monitor 1 µm before the arc; output monitor `output_offset_um` after it (default 1 µm; can be moved further so radiation leaves the guide first); window 2 µm laterally x full non-PML height |
| Clearance | 1 µm cladding from the guide edge laterally, 1 µm vertically, then a 1 µm PML |
| Grids | Sweep pair 32 / 40 px/µm (220 nm core = 7 / 9 cells); extended probe 32 / 40 / 48 / 56 |
| Stop | Fields at the output plane decayed by 1e-8 (checked every 25 time units) after the source |
| Solver | Meep 1.25.0 (conda-forge `pymeep` MPI/MPICH build; module reports `1.25.0-beta`), MPB 1.11.1 |

The normalization is identical to the 2D reference and reuses its code
(`scripts/bend_reference/compare.py`: `transmission`, `loss_db`):

    T = |a_out,+|^2 / |a_in,+|^2      (eigenmode coefficients, forward TE0)
    excess loss per 90° = -10 log10(T_bend / T_straight)

The reference is a straight guide whose monitor separation equals the bend's centreline
length (input offset + πR/2 + output offset). Propagation, source and monitor
discretization errors therefore cancel. The result includes radiation and the
straight-to-bend mode mismatch at both junctions.

Debian's MPI Meep package is built without MPB, so it has no eigenmode sources; that is
why the image uses conda.

**Provenance.** Every run records the SHA-256 of its *recipe*: all physical and
numerical inputs of that point plus `plan.GEOMETRY_REVISION`. It also records the hash of
`collect.py` and the Docker image id. A finished point is reused when its recipe and
collector hash still match. Editing anchors or the radius list therefore does not force a
recompute; any change to physics, numerics or geometry does. The frozen first probe keeps
its original hashes in [`probe/provenance.json`](probe/provenance.json).

## First probe (frozen, R = 2 µm, w = 500 nm, seamed CSG bend)

Excess loss per 90° (dB):

| Grid (px/µm) | PML distance | 1500 nm | 1550 nm | 1600 nm |
|---|---|---|---|---|
| 24 | 2 µm | 0.0549 | 0.0661 | 0.0880 |
| 24 | 3 µm | 0.0549 | 0.0661 | 0.0880 |
| 32 | 2 µm | 0.0548 | 0.0677 | 0.0855 |
| 40 | 2 µm | 0.0581 | 0.0705 | 0.0892 |

- **PML distance:** 2 µm and 3 µm agree to five digits. The earlier 1 µm-clearance runs in
  [`padding-evidence/`](padding-evidence/) cover 32 px/µm with a 1.5 µm PML. They give the
  same 0.0548 / 0.0677 / 0.0855 dB, and the straight transmission agrees to 1e-6. (That folder predates
  `provenance.json` and `padding_um`, so `analyze.py` refuses it; the values were checked by
  hand and by the CSG point in `probe-convergence/`.) The
  default clearance is therefore 1 µm, which cuts cell cost.
- **Resolution:** the increments grow (1550 nm: 0.066 -> 0.068 -> 0.071), so this is not
  asymptotic. See the extended probe.
- **Straight reference:** T_straight = 0.9999-1.0011, so discretization errors cancel in
  the ratio to better than 0.1 %.

## Extended convergence probe (done)

Prism bend at 32 / 40 / 48 / 56 px/µm, its straights, and the CSG bend at 32 px/µm. The
CSG bend at the same grid and cell isolates the seam effect. All points are R = 2 µm,
500 nm, all three wavelengths, written to `probe-convergence/`. From the repository root
in PowerShell:

```powershell
docker build --platform=linux/amd64 -t lunima-bend-reference-3d scripts/bend_reference_3d
$image = docker image inspect --format '{{.Id}}' lunima-bend-reference-3d
docker run --rm --platform=linux/amd64 -e BEND_REFERENCE_IMAGE=$image -v "${PWD}:/repo" lunima-bend-reference-3d python3 scripts/bend_reference_3d/run_sweep.py docs/benchmarks/bend-reference-3d/probe-convergence --set convergence --jobs 4
docker run --rm --platform=linux/amd64 -v "${PWD}:/repo" lunima-bend-reference-3d python3 scripts/bend_reference_3d/analyze.py docs/benchmarks/bend-reference-3d/probe-convergence
```

Estimated duration: about 8.6 point-hours. With `--jobs 4` that is about **2.5 h** of
wall time, set by the 56 px/µm bend (about 20 M voxels, about 2.4 h, 4 GB); peak memory
is about 12 GB. The estimate comes from the cost model in
`plan.estimated_seconds`, which overestimated the first probe by about 25 %. The run can
be resumed with the same command.

## Runtime and memory (first probe)

Measured on the Windows dev machine (Docker Desktop / WSL2, 24 logical CPUs, 23 GB). Four
points ran concurrently with four MPI ranks each, while another Meep container was also
active.

| Point (R = 2 µm, 500 nm, 2 µm clearance) | Grid | Simulated voxels (after z mirror) | Wall time | Peak RSS (all ranks) |
|---|---|---|---|---|
| bend | 24 | 2.0 M | 405 s | 0.75 GB |
| straight | 24 | 1.8 M | 337 s | 0.71 GB |
| bend | 32 | 4.7 M | 1188 s | 1.19 GB |
| straight | 32 | 4.1 M | 1041 s | 1.10 GB |
| bend | 40 | 9.3 M | 2252 s | 1.85 GB |
| straight | 40 | 8.1 M | 2161 s | 1.69 GB |

Throughput is 25-33 M voxel-steps/s per four-rank point under that load. Eight ranks per
point were slower than four (WSL2 scaling), so parallelism comes from running points
concurrently. Memory is about 0.2 kB per simulated voxel. The per-point timeout is five
times the modelled cost, and at least one hour.

## How to run the sweep

Same image and variables as above, with `--set sweep` and the output directory `raw`:

```powershell
docker run --rm --platform=linux/amd64 -e BEND_REFERENCE_IMAGE=$image -v "${PWD}:/repo" lunima-bend-reference-3d python3 scripts/bend_reference_3d/run_sweep.py docs/benchmarks/bend-reference-3d/raw --set sweep --jobs 4
docker run --rm --platform=linux/amd64 -v "${PWD}:/repo" lunima-bend-reference-3d python3 scripts/bend_reference_3d/analyze.py docs/benchmarks/bend-reference-3d/raw --csv docs/benchmarks/bend-reference-3d/comparison.csv
```

```bash
docker build --platform=linux/amd64 -t lunima-bend-reference-3d scripts/bend_reference_3d
image=$(docker image inspect --format '{{.Id}}' lunima-bend-reference-3d)
docker run --rm --platform=linux/amd64 -e BEND_REFERENCE_IMAGE="$image" -v "$PWD:/repo" lunima-bend-reference-3d python3 scripts/bend_reference_3d/run_sweep.py docs/benchmarks/bend-reference-3d/raw --set sweep --jobs 4
```

`--platform=linux/amd64` keeps the pinned x86-64 conda builds on arm64 Macs, which run
them under emulation and are much slower. In Git Bash on Windows, prefix
`MSYS_NO_PATHCONV=1` and use `"$(pwd -W):/repo"`. Each finished point rewrites
`manifest.json`, which lists the SHA-256 of every finished point's JSON and log; a log of
a running or failed point is not listed. Source files must keep LF line endings
(`.gitattributes`) because the collector hash covers their bytes.

**Estimated sweep duration:** 40 points (2 widths x 5 radii x 2 grids x 2 kinds), about
19 point-hours by the cost model, or about **5 h** with `--jobs 4`. The longest point is
the R = 5 µm bend at 40 px/µm, about 1.5 h. A shared straight reference with several
monitors could save the straight half of the cost. It is not implemented, because each
straight currently matches its bend's exact path length (the cell and the waveguide's position in the grid differ).

## Acceptance

From #1723, in order:

1. Convergence in resolution (asymptotic over at least three grids) and in PML distance.
   PML distance: shown above. Resolution: extended probe done, see Status.
2. Runtime budget documented: above.
3. Full sweep run; raw JSON, logs and `manifest.json` committed.
4. Anchors: only anchors with the same cladding count. The grid spread (finest minus next
   finest) must be at most half of the tolerance `max(0.01 dB, 30 %)`; otherwise the result
   is *inconclusive*, never *agree*. A SiO2-clad 3D anchor is still needed. Kakihara et
   al. (Opt. Express 14(23), 2006) is a candidate, and its cladding has to be checked.
5. Only then calibrate the `SoiStrip` default from the 3D data, in a separate PR.
