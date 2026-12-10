"""Recalculate the frozen benchmark without Meep; negative losses are never clipped."""
import argparse
import csv
import hashlib
import json
import math
from pathlib import Path


HERE = Path(__file__).resolve().parent

# Frozen copy of BendLossPresets.SoiStrip in
# Connect-A-Pic-Core/LightCalculation/BendLoss/BendLossPresets.cs; NormalizedBendReferenceTests
# checks every CSV prediction against that production model, so a drift fails there.
# The values are the rounded fit written by calibrate.py to calibration.json.
SOI_RADIATION_DB_PER_90_AT_REFERENCE = 0.21
SOI_RADIATION_DECAY_LENGTH_UM = 0.18
SOI_JUNCTION_DB_AT_REFERENCE = 0.32
SOI_REFERENCE_RADIUS_UM = 1
SOI_CALIBRATED_MIN_RADIUS_UM = 0.75
EXTRAPOLATION_STEEPENING = 2

# Sampled wavelengths of the approved matrix (experiment.json "wavelengths_nm"), one plot panel each.
PLOT_WAVELENGTHS_NM = (1500, 1550, 1600)


def compact_loss(radius):
    """Frozen SOI coefficients; the C# fixture test checks the actual routed calculator."""
    reference, decay = SOI_REFERENCE_RADIUS_UM, SOI_RADIATION_DECAY_LENGTH_UM
    minimum = SOI_CALIBRATED_MIN_RADIUS_UM
    exponent = (-(radius - reference) / decay if radius >= minimum
                else -(minimum - reference) / decay + EXTRAPOLATION_STEEPENING * (minimum - radius) / decay)
    radiation = SOI_RADIATION_DB_PER_90_AT_REFERENCE * math.exp(exponent)
    junctions = 2 * SOI_JUNCTION_DB_AT_REFERENCE / radius ** 2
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
                             delta_db=radiation + junctions - losses[1], status=status))
    return rows


def plot(rows, output):
    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt
    figure, axes = plt.subplots(1, 3, figsize=(13, 4), sharey=True)
    for axis, wavelength in zip(axes, PLOT_WAVELENGTHS_NM):
        selected = [row for row in rows if row["wavelength_nm"] == wavelength]
        radii = [row["radius_um"] for row in selected]
        axis.plot(radii, [row["compact_db"] for row in selected], "k--", label="Lunima SOI")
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
    for status in ("agree", "diverge", "inconclusive"):
        print(f"{status}: {sum(row['status'] == status for row in rows)}")


if __name__ == "__main__":
    main()
