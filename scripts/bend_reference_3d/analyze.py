"""Turn 3D raw runs into excess loss per 90 deg, convergence spreads and anchor checks; no Meep.

The normalization is the one of the 2D reference (scripts/bend_reference/compare.py):
excess = -10 log10(T_bend / T_straight) with T = forward TE0 power out / forward TE0 power in
and an equal-length straight reference, so propagation and monitor artefacts cancel.
"""
import argparse
import csv
import hashlib
import importlib.util
import json
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import plan  # noqa: E402

_SPEC = importlib.util.spec_from_file_location(
    "bend_reference_2d", HERE.parent / "bend_reference" / "compare.py")
reference_2d = importlib.util.module_from_spec(_SPEC)
_SPEC.loader.exec_module(reference_2d)
loss_db = reference_2d.loss_db
transmission = reference_2d.transmission

SOURCE_FILES = ("experiment.json", "collect.py", "plan.py")


def source_hashes():
    """Hashes a raw run must carry to be accepted for the current recipe."""
    return {name: hashlib.sha256((HERE / name).read_bytes()).hexdigest() for name in SOURCE_FILES}


def is_current(run, hashes):
    """True when a run was produced by exactly the checked-in experiment, collector and plan."""
    provenance = run.get("provenance", {})
    return (provenance.get("experiment_sha256") == hashes["experiment.json"]
            and provenance.get("script_sha256") == hashes["collect.py"]
            and provenance.get("plan_sha256") == hashes["plan.py"])


def point_key(run):
    return (run["width_um"], run["radius_um"], run["resolution"], run["padding_um"])


def load_runs(directory, config, hashes=None):
    """Index valid runs by (width, radius, resolution, padding, kind); reject anything unproven."""
    hashes = hashes or source_hashes()
    runs = {}
    for path in sorted(Path(directory).rglob("*.json")):
        if path.name == "manifest.json":
            continue
        run = json.loads(path.read_text(encoding="utf-8"))
        if run["provenance"]["version"] != config["meep_module_version"] or not is_current(run, hashes):
            raise ValueError(f"Provenance mismatch: {path}")
        key = point_key(run) + (run["kind"],)
        if key in runs:
            raise ValueError(f"Duplicate point: {key}")
        if abs(run["reference_length_um"] - plan.reference_length(config, run["radius_um"])) > 1e-12:
            raise ValueError(f"Unequal reference path: {path}")
        if [power["wavelength_nm"] for power in run["powers"]] != config["wavelengths_nm"]:
            raise ValueError(f"Wavelength matrix mismatch: {path}")
        runs[key] = run
    return runs


def excess_losses(runs):
    """Excess loss per (width, radius, resolution, padding, wavelength) where both kinds exist."""
    losses = {}
    for key, bend in runs.items():
        if key[-1] != "bend" or key[:-1] + ("straight",) not in runs:
            continue
        straight = runs[key[:-1] + ("straight",)]
        for bent, flat in zip(bend["powers"], straight["powers"]):
            losses[key[:-1] + (bent["wavelength_nm"],)] = \
                loss_db(transmission(bent) / transmission(flat))
    return losses


def anchor_status(simulated, uncertainty, anchor, config):
    """agree / diverge / inconclusive against a measured anchor, grid spread first."""
    tolerance = max(config["anchor_absolute_tolerance_db"],
                    config["anchor_relative_tolerance"] * anchor["loss_db_per_90"])
    if uncertainty > tolerance / 2:
        return tolerance, "inconclusive"
    return tolerance, "agree" if abs(simulated - anchor["loss_db_per_90"]) <= tolerance else "diverge"


def sweep_rows(losses, config):
    """One row per width/radius/wavelength: coarse, fine and their spread as uncertainty."""
    coarse, fine = config["resolutions_px_per_um"]
    padding = config["lateral_padding_um"]
    rows = []
    for width in config["widths_um"]:
        for radius in config["radii_um"]:
            for wavelength in config["wavelengths_nm"]:
                low = losses.get((width, radius, coarse, padding, wavelength))
                high = losses.get((width, radius, fine, padding, wavelength))
                if low is None or high is None:
                    continue
                rows.append(dict(width_um=width, radius_um=radius, wavelength_nm=wavelength,
                                 **{f"loss_db_n{coarse}": low, f"loss_db_n{fine}": high},
                                 uncertainty_db=abs(high - low)))
    return rows


def anchor_rows(losses, config):
    """Compare each anchor with the nearest simulated width at its two finest resolutions."""
    rows = []
    for anchor in config["anchors"]:
        matches = {k: v for k, v in losses.items()
                   if k[1] == anchor["radius_um"] and k[3] == config["lateral_padding_um"]
                   and k[4] == anchor["wavelength_nm"]}
        if not matches:
            continue
        width = min({k[0] for k in matches}, key=lambda w: abs(w - anchor["width_um"]))
        resolutions = sorted(k[2] for k in matches if k[0] == width)
        if len(resolutions) < 2:
            continue
        fine = matches[(width, anchor["radius_um"], resolutions[-1], config["lateral_padding_um"],
                        anchor["wavelength_nm"])]
        coarse = matches[(width, anchor["radius_um"], resolutions[-2], config["lateral_padding_um"],
                          anchor["wavelength_nm"])]
        tolerance, status = anchor_status(fine, abs(fine - coarse), anchor, config)
        rows.append(dict(anchor=anchor["loss_db_per_90"], anchor_width_um=anchor["width_um"],
                         simulated_width_um=width, radius_um=anchor["radius_um"],
                         resolution=resolutions[-1], simulated=fine,
                         uncertainty=abs(fine - coarse), tolerance=tolerance, status=status))
    return rows


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("raw", type=Path)
    parser.add_argument("--csv", type=Path)
    args = parser.parse_args()
    config = json.loads((HERE / "experiment.json").read_text())
    runs = load_runs(args.raw, config)
    losses = excess_losses(runs)
    for key in sorted(losses):
        width, radius, resolution, padding, wavelength = key
        print(f"w={width:g} R={radius:g} n={resolution} pad={padding:g} "
              f"lambda={wavelength}: {losses[key]:.4f} dB/90")
    for row in anchor_rows(losses, config):
        print(f"anchor {row['anchor']} dB (w={row['anchor_width_um']:g}) vs "
              f"{row['simulated']:.4f} dB (w={row['simulated_width_um']:g}, "
              f"n={row['resolution']}, spread {row['uncertainty']:.4f}): {row['status']}")
    for key in sorted(k for k in runs if k[-1] == "bend"):
        run = runs[key]
        print(f"runtime {key}: {run['wall_seconds']:.0f} s on {run['mpi_ranks']} ranks, "
              f"{run['peak_rss_mb_all_ranks']:.0f} MB")
    rows = sweep_rows(losses, config)
    if args.csv and rows:
        with args.csv.open("w", newline="", encoding="utf-8") as file:
            writer = csv.DictWriter(file, fieldnames=rows[0].keys(), lineterminator="\n")
            writer.writeheader()
            writer.writerows(rows)


if __name__ == "__main__":
    main()
