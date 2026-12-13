"""Recalculate the frozen benchmark without Meep; negative losses are never clipped."""
import argparse
import csv
import hashlib
import json
import math
from pathlib import Path


HERE = Path(__file__).resolve().parent

# Frozen copies of BendLossPresets.SoiStrip (3D-anchored production default) and
# BendLossPresets.SoiStrip2dEimReference (opt-in fit to this 2D reference, the rounded values
# calibrate.py writes to calibration.json) in
# Connect-A-Pic-Core/LightCalculation/BendLoss/BendLossPresets.cs; NormalizedBendReferenceTests
# checks every CSV prediction against those production models, so a drift fails there.
# Keys: radiation dB/90° at the reference radius, decay length, calibrated minimum radius,
# junction dB at the reference radius (all radii in µm, reference radius 1 µm).
SOI_STRIP = dict(radiation=0.056, decay=0.43, minimum=1.0, junction=0.015)
SOI_STRIP_2D_EIM = dict(radiation=0.21, decay=0.18, minimum=0.75, junction=0.32)
REFERENCE_RADIUS_UM = 1
EXTRAPOLATION_STEEPENING = 2

# Sampled wavelengths of the approved matrix (experiment.json "wavelengths_nm"), one plot panel each.
PLOT_WAVELENGTHS_NM = (1500, 1550, 1600)


def compact_loss(radius, preset=SOI_STRIP):
    """Frozen preset formula; the C# fixture test checks the actual routed calculator."""
    reference, decay, minimum = REFERENCE_RADIUS_UM, preset["decay"], preset["minimum"]
    exponent = (-(radius - reference) / decay if radius >= minimum
                else -(minimum - reference) / decay + EXTRAPOLATION_STEEPENING * (minimum - radius) / decay)
    radiation = preset["radiation"] * math.exp(exponent)
    junctions = 2 * preset["junction"] * (reference / radius) ** 2
    return radiation, junctions


def loss_db(transmission):
    if not math.isfinite(transmission) or transmission <= 0:
        raise ValueError("Transmission must be finite and positive")
    return -10 * math.log10(transmission)


def transmission(power):
    for key in ("input_forward", "output_forward", "input_backward", "output_backward"):
        if not math.isfinite(power[key]) or power[key] < 0:
            raise ValueError(f"Invalid modal power: {key}")
    if power["input_forward"] <= 0:
        raise ValueError("Zero incident power")
    result = power["output_forward"] / power["input_forward"]
    loss_db(result)
    return result


def classify(compact, reference, uncertainty, config):
    tolerance = max(config["absolute_tolerance_db"], config["relative_tolerance"] * reference)
    if uncertainty > config["uncertainty_fraction"] * tolerance or reference < 0:
        return tolerance, "inconclusive"
    return tolerance, "agree" if abs(compact - reference) <= tolerance else "diverge"


def load_runs(directory, config):
    expected_hash = hashlib.sha256((HERE / "experiment.json").read_bytes()).hexdigest()
    script_hash = hashlib.sha256((HERE / "collect.py").read_bytes()).hexdigest()
    runs = {}
    for path in sorted(directory.rglob("*.json")):
        run = json.loads(path.read_text(encoding="utf-8"))
        provenance = run["provenance"]
        if (provenance["solver"] != "Meep" or provenance["version"] != config["meep_version"]
                or provenance["experiment_sha256"] != expected_hash
                or provenance["script_sha256"] != script_hash):
            raise ValueError(f"Provenance mismatch: {path}")
        key = run["radius_um"], run["resolution"], run["kind"]
        if key in runs:
            raise ValueError(f"Duplicate point: {key}")
        expected_length = 2 * config["reference_offset_um"] + math.pi * key[0] / 2
        if not math.isclose(run["reference_length_um"], expected_length, abs_tol=1e-12):
            raise ValueError(f"Unequal reference path: {path}")
        wavelengths = [power["wavelength_nm"] for power in run["powers"]]
        if wavelengths != config["wavelengths_nm"]:
            raise ValueError(f"Wavelength matrix mismatch: {path}")
        runs[key] = {power["wavelength_nm"]: transmission(power) for power in run["powers"]}
    expected = {(r, n, k) for r in config["radii_um"]
                for n in config["resolutions_px_per_um"] for k in ("straight", "bend")}
    if runs.keys() != expected:
        raise ValueError(f"Incomplete/unexpected matrix: {runs.keys() ^ expected}")
    return runs


def compare(runs, config):
    rows = []
    coarse, fine = config["resolutions_px_per_um"]
    for radius in config["radii_um"]:
        radiation, junctions = compact_loss(radius)
        radiation_2d, junctions_2d = compact_loss(radius, SOI_STRIP_2D_EIM)
        for wavelength in config["wavelengths_nm"]:
            values = {}
            losses = []
            for resolution in (coarse, fine):
                straight = runs[radius, resolution, "straight"][wavelength]
                bend = runs[radius, resolution, "bend"][wavelength]
                excess = loss_db(bend / straight)
                losses.append(excess)
                values.update({f"straight_T_{resolution}": straight, f"bend_T_{resolution}": bend,
                               f"reference_db_{resolution}": excess})
            uncertainty = abs(losses[1] - losses[0])
            tolerance, status = classify(radiation + junctions, losses[1], uncertainty, config)
            rows.append(dict(radius_um=radius, wavelength_nm=wavelength,
                             radiation_db=radiation, junction_db=junctions,
                             compact_db=radiation + junctions, **values,
                             uncertainty_db=uncertainty, tolerance_db=tolerance,
                             delta_db=radiation + junctions - losses[1], status=status,
                             eim2d_radiation_db=radiation_2d, eim2d_junction_db=junctions_2d,
                             eim2d_compact_db=radiation_2d + junctions_2d,
                             eim2d_delta_db=radiation_2d + junctions_2d - losses[1],
                             eim2d_status=classify(radiation_2d + junctions_2d, losses[1],
                                                   uncertainty, config)[1]))
    return rows


def plot(rows, output):
    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt
    figure, axes = plt.subplots(1, 3, figsize=(13, 4), sharey=True)
    for axis, wavelength in zip(axes, PLOT_WAVELENGTHS_NM):
        selected = [row for row in rows if row["wavelength_nm"] == wavelength]
        radii = [row["radius_um"] for row in selected]
        axis.plot(radii, [row["compact_db"] for row in selected], "k--", label="Lunima SoiStrip (3D-anchored default)")
        axis.plot(radii, [row["eim2d_compact_db"] for row in selected], "g-.",
                  label="Lunima SoiStrip2dEimReference (opt-in)")
        axis.errorbar(radii, [row["reference_db_80"] for row in selected],
                      yerr=[row["uncertainty_db"] for row in selected],
                      fmt="o-", label="Meep 80; error = |80-40|")
        axis.plot(radii, [row["reference_db_40"] for row in selected], ".:", label="Meep 40")
        axis.set(xlabel="Radius (µm)", title=f"{wavelength} nm", xscale="log")
        axis.set_xticks(radii, labels=[f"{radius:g}" for radius in radii])
        axis.set_yscale("symlog", linthresh=0.02)
        axis.grid(alpha=0.25)
    axes[0].set_ylabel("Excess loss (dB); linear below 0.02")
    axes[-1].legend(fontsize=8)
    figure.tight_layout()
    figure.savefig(output, dpi=160, metadata={"Software": "Lunima bend reference"})
    plt.close(figure)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("raw", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--plot", action="store_true")
    args = parser.parse_args()
    config = json.loads((HERE / "experiment.json").read_text())
    rows = compare(load_runs(args.raw, config), config)
    args.output.mkdir(parents=True, exist_ok=True)
    with (args.output / "comparison.csv").open("w", newline="", encoding="utf-8") as file:
        writer = csv.DictWriter(file, fieldnames=rows[0].keys(), lineterminator="\n")
        writer.writeheader()
        writer.writerows(rows)
    if args.plot:
        plot(rows, args.output / "excess-loss.png")
    for column in ("status", "eim2d_status"):
        counts = {status: sum(row[column] == status for row in rows)
                  for status in ("agree", "diverge", "inconclusive")}
        print(column, counts)


if __name__ == "__main__":
    main()
