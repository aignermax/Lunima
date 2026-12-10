"""Fit the SOI-strip compact bend-loss coefficients to the frozen normalized Meep reference.

The compact form is unchanged from BendLossModel:
    L(R) = L_ref * exp(-(R - R_ref) / D) + 2 * J_ref * (R_jref / R)**2      [dB per 90° corner]
with R_ref = R_jref = 1 µm. It has no wavelength argument, so one coefficient set is fitted to
all sampled wavelengths of the fine (80 px/µm) grid. Residuals are weighted by the approved
acceptance tolerance max(0.02 dB, 25 % of the reference), so the fit minimises the same
quantity the benchmark judges. For a fixed decay length D the model is linear in L_ref and
J_ref, which are solved exactly (weighted least squares, both constrained >= 0); D is scanned
on a fixed grid. Standard library only, deterministic.

Overfitting checks (reported, not used for the published constants):
  * leave-one-wavelength-out: fit two wavelengths, judge the third;
  * leave-one-radius-out: fit six radii, judge the seventh.

Usage: py scripts/bend_reference/calibrate.py docs/benchmarks/bend-reference/raw \
           docs/benchmarks/bend-reference/calibration.json
"""
import argparse
import importlib.util
import json
import math
from pathlib import Path

HERE = Path(__file__).resolve().parent
_SPEC = importlib.util.spec_from_file_location("bend_compare", HERE / "compare.py")
benchmark = importlib.util.module_from_spec(_SPEC)
_SPEC.loader.exec_module(benchmark)

REFERENCE_RADIUS_UM = 1.0
DECAY_SCAN_UM = [round(0.001 * step, 3) for step in range(50, 5001)]
SIGNIFICANT_DIGITS = 2


def reference_points(runs, config):
    """(radius, wavelength, fine-grid excess loss dB) for every sampled point."""
    coarse, fine = config["resolutions_px_per_um"]
    points = []
    for radius in config["radii_um"]:
        for wavelength in config["wavelengths_nm"]:
            straight = runs[radius, fine, "straight"][wavelength]
            bend = runs[radius, fine, "bend"][wavelength]
            points.append((radius, wavelength, benchmark.loss_db(bend / straight)))
    return points


def tolerance(reference, config):
    return max(config["absolute_tolerance_db"], config["relative_tolerance"] * reference)


def model_db(radius, radiation, decay, junction):
    return (radiation * math.exp(-(radius - REFERENCE_RADIUS_UM) / decay)
            + 2 * junction * (REFERENCE_RADIUS_UM / radius) ** 2)


def _solve_linear(points, decay, config):
    """Exact non-negative weighted least squares for (L_ref, J_ref) at fixed D."""
    rows = [(math.exp(-(r - REFERENCE_RADIUS_UM) / decay), 2 / r ** 2, ref,
             1 / tolerance(ref, config) ** 2) for r, _, ref in points]
    saa = sum(w * a * a for a, b, y, w in rows)
    sab = sum(w * a * b for a, b, y, w in rows)
    sbb = sum(w * b * b for a, b, y, w in rows)
    say = sum(w * a * y for a, b, y, w in rows)
    sby = sum(w * b * y for a, b, y, w in rows)
    determinant = saa * sbb - sab * sab
    candidates = [(max(say / saa, 0), 0.0), (0.0, max(sby / sbb, 0))]
    if determinant > 0:
        radiation = (say * sbb - sby * sab) / determinant
        junction = (saa * sby - sab * say) / determinant
        if radiation >= 0 and junction >= 0:
            candidates.append((radiation, junction))
    return min(candidates, key=lambda c: cost(points, c[0], decay, c[1], config))


def cost(points, radiation, decay, junction, config):
    return sum(((model_db(r, radiation, decay, junction) - ref) / tolerance(ref, config)) ** 2
               for r, _, ref in points)


def fit(points, config):
    """Best (L_ref, D, J_ref) over the decay scan; ties resolve to the smaller D."""
    best = None
    for decay in DECAY_SCAN_UM:
        radiation, junction = _solve_linear(points, decay, config)
        value = cost(points, radiation, decay, junction, config)
        if best is None or value < best[0]:
            best = (value, radiation, decay, junction)
    return dict(radiation_db_per_90_at_reference=best[1], decay_length_um=best[2],
                junction_db_at_reference=best[3])


def rounded(coefficients):
    return {key: float(f"{value:.{SIGNIFICANT_DIGITS}g}") for key, value in coefficients.items()}


def evaluate(points, coefficients, config):
    """Per-point prediction, residual and tolerance-normalised residual (|x| <= 1 agrees)."""
    result = []
    for radius, wavelength, reference in points:
        predicted = model_db(radius, coefficients["radiation_db_per_90_at_reference"],
                             coefficients["decay_length_um"], coefficients["junction_db_at_reference"])
        limit = tolerance(reference, config)
        result.append(dict(radius_um=radius, wavelength_nm=wavelength, reference_db=reference,
                           compact_db=predicted, delta_db=predicted - reference,
                           normalized=(predicted - reference) / limit))
    return result


def summary(evaluated):
    worst = max(abs(row["normalized"]) for row in evaluated)
    return dict(points=len(evaluated), agree=sum(abs(row["normalized"]) <= 1 for row in evaluated),
                max_abs_normalized_residual=worst)


def held_out(points, config, key):
    """Fit without each value of `key` (wavelength or radius) and judge only the left-out points."""
    folds = []
    index = {"wavelength_nm": 1, "radius_um": 0}[key]
    for value in sorted({point[index] for point in points}):
        train = [p for p in points if p[index] != value]
        test = [p for p in points if p[index] == value]
        coefficients = fit(train, config)
        folds.append(dict({key: value}, coefficients=coefficients,
                          **summary(evaluate(test, coefficients, config))))
    return folds


def calibrate(raw, config):
    points = reference_points(benchmark.load_runs(raw, config), config)
    exact = fit(points, config)
    published = rounded(exact)
    return dict(
        model="L(R) = L_ref*exp(-(R-1um)/D) + 2*J_ref*(1um/R)^2, wavelength independent",
        reference="Meep 1.25.0, 80 px/um, docs/benchmarks/bend-reference/raw",
        reference_radius_um=REFERENCE_RADIUS_UM,
        calibrated_min_radius_um=min(config["radii_um"]),
        fitted=exact, published=published,
        published_fit=summary(evaluate(points, published, config)),
        leave_one_wavelength_out=held_out(points, config, "wavelength_nm"),
        leave_one_radius_out=held_out(points, config, "radius_um"))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("raw", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    config = json.loads((HERE / "experiment.json").read_text())
    result = calibrate(args.raw, config)
    with args.output.open("w", encoding="utf-8", newline="\n") as file:
        file.write(json.dumps(result, indent=2) + "\n")
    print("published:", result["published"], result["published_fit"])
    for name in ("leave_one_wavelength_out", "leave_one_radius_out"):
        for fold in result[name]:
            held = {k: v for k, v in fold.items() if k != "coefficients"}
            print(name, held)


if __name__ == "__main__":
    main()
