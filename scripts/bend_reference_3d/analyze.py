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

FROZEN_PROVENANCE = "provenance.json"


def collector_sha256():
    return hashlib.sha256((HERE / "collect.py").read_bytes()).hexdigest()


def run_point(run):
    return {key: run[key] for key in plan.POINT_KEYS}


def is_current(run, config, collector=None):
    """True when the run's recipe and collector match what the checked-in code would run.

    Only the per-point recipe is compared, so editing anchors or the radius list does not
    invalidate finished points; any change to physics, geometry or collector does.
    """
    provenance = run.get("provenance", {})
    try:
        recipe = plan.recipe_sha256(config, run_point(run))
    except KeyError:
        return False
    return (provenance.get("recipe_sha256") == recipe
            and provenance.get("script_sha256") == (collector or collector_sha256()))


def _frozen(directory):
    """Hashes a legacy data set was produced with (its own provenance.json), if present."""
    path = Path(directory) / FROZEN_PROVENANCE
    return json.loads(path.read_text(encoding="utf-8")) if path.exists() else None


def _accepted(run, config, frozen):
    if frozen is None:
        return (run["provenance"]["version"] == config["meep_module_version"]
                and is_current(run, config))
    return all(run["provenance"].get(key) == frozen[key]
               for key in ("version", "experiment_sha256", "script_sha256", "plan_sha256"))


def load_runs(directory, config):
    """Index valid runs by (width, radius, resolution, padding, kind); reject anything unproven.

    A directory with a provenance.json is a frozen data set from an earlier recipe: its runs
    must all carry exactly the hashes recorded there instead of the current ones.
    """
    frozen = _frozen(directory)
    runs = {}
    for path in sorted(Path(directory).rglob("*.json")):
        if path.name in ("manifest.json", FROZEN_PROVENANCE):
            continue
        run = json.loads(path.read_text(encoding="utf-8"))
        if not _accepted(run, config, frozen):
            raise ValueError(f"Provenance mismatch: {path}")
        key = tuple(run[k] for k in plan.POINT_KEYS if k != "kind") + (run["kind"],)
        if key in runs:
            raise ValueError(f"Duplicate point: {key}")
        if abs(run["reference_length_um"] - plan.reference_length(config, run["radius_um"])) > 1e-12:
            raise ValueError(f"Unequal reference path: {path}")
        if [power["wavelength_nm"] for power in run["powers"]] != config["wavelengths_nm"]:
            raise ValueError(f"Wavelength matrix mismatch: {path}")
        runs[key] = run
    return runs


def excess_losses(runs):
    """Loss per (width, radius, resolution, padding, bend kind, wavelength) with a straight."""
    losses = {}
    for key, bend in runs.items():
        straight = runs.get(key[:-1] + ("straight",))
        if key[-1] == "straight" or straight is None:
            continue
        for bent, flat in zip(bend["powers"], straight["powers"]):
            losses[key + (bent["wavelength_nm"],)] = \
                loss_db(transmission(bent) / transmission(flat))
    return losses


def anchor_status(simulated, uncertainty, anchor, config):
    """agree / diverge / inconclusive against a measured anchor, grid spread first."""
    tolerance = max(config["anchor_absolute_tolerance_db"],
                    config["anchor_relative_tolerance"] * anchor["loss_db_per_90"])
    if anchor.get("cladding") != config["cladding"]:
        return tolerance, f"not comparable (anchor cladding: {anchor.get('cladding')})"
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
                low = losses.get((width, radius, coarse, padding, "bend", wavelength))
                high = losses.get((width, radius, fine, padding, "bend", wavelength))
                if low is None or high is None:
                    continue
                rows.append(dict(width_um=width, radius_um=radius, wavelength_nm=wavelength,
                                 **{f"loss_db_n{coarse}": low, f"loss_db_n{fine}": high},
                                 uncertainty_db=abs(high - low),
                                 marginal=radius in config["marginal_radii_um"]))
    return rows


def anchor_rows(losses, config, padding=None):
    """Compare each anchor with the nearest simulated width at its two finest resolutions."""
    padding = config["lateral_padding_um"] if padding is None else padding
    rows = []
    for anchor in config["anchors"]:
        matches = {k: v for k, v in losses.items()
                   if k[1] == anchor["radius_um"] and k[3] == padding and k[4] == "bend"
                   and k[5] == anchor["wavelength_nm"]}
        if not matches:
            continue
        width = min({k[0] for k in matches}, key=lambda w: abs(w - anchor["width_um"]))
        values = sorted((k[2], v) for k, v in matches.items() if k[0] == width)
        if len(values) < 2:
            continue
        (_, coarse), (resolution, fine) = values[-2], values[-1]
        tolerance, status = anchor_status(fine, abs(fine - coarse), anchor, config)
        rows.append(dict(anchor=anchor["loss_db_per_90"], anchor_width_um=anchor["width_um"],
                         simulated_width_um=width, radius_um=anchor["radius_um"],
                         resolution=resolution, simulated=fine,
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
        width, radius, resolution, padding, kind, wavelength = key
        print(f"{kind} w={width:g} R={radius:g} n={resolution} pad={padding:g} "
              f"lambda={wavelength}: {losses[key]:.4f} dB/90")
    paddings = {key[3] for key in losses}
    for padding in sorted(paddings):
        for row in anchor_rows(losses, config, padding):
            print(f"anchor {row['anchor']} dB (w={row['anchor_width_um']:g}) vs "
                  f"{row['simulated']:.4f} dB (w={row['simulated_width_um']:g}, "
                  f"n={row['resolution']}, spread {row['uncertainty']:.4f}): {row['status']}")
    for key in sorted(runs):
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
