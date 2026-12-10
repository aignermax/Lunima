"""Deterministic benchmark arithmetic and rejection tests; no solver in CI."""
import copy
import csv
import hashlib
import importlib.util
import json
import math
from pathlib import Path
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "scripts" / "bend_reference"
DATA = ROOT / "docs" / "benchmarks" / "bend-reference"
SPEC = importlib.util.spec_from_file_location("bend_compare", SOURCE / "compare.py")
benchmark = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(benchmark)
CONFIG = json.loads((SOURCE / "experiment.json").read_text())


class BendReferenceTests(unittest.TestCase):
    def test_normalization_removes_equal_path_propagation(self):
        straight = 0.8
        bend = straight * 10 ** (-0.3 / 10)
        self.assertAlmostEqual(0.3, benchmark.loss_db(bend / straight), places=12)
        self.assertGreater(benchmark.loss_db(bend), 0.3)

    def test_modal_power_is_a_power_ratio_not_an_amplitude_ratio(self):
        self.assertEqual(0.5, benchmark.transmission(dict(
            input_forward=4, output_forward=2, input_backward=1, output_backward=0)))
        self.assertAlmostEqual(3.01029995664, benchmark.loss_db(0.5))

    def test_grid_uncertainty_takes_precedence_over_apparent_agreement(self):
        self.assertEqual("inconclusive", benchmark.classify(0.1, 0.1, 0.02, CONFIG)[1])
        self.assertEqual("inconclusive", benchmark.classify(0.5, 0.1, 0.02, CONFIG)[1])

    def test_absolute_relative_and_half_tolerance_boundaries(self):
        self.assertEqual((0.02, "agree"), benchmark.classify(0.02, 0, 0.01, CONFIG))
        self.assertEqual((0.25, "agree"), benchmark.classify(1.25, 1, 0.125, CONFIG))
        self.assertEqual("diverge", benchmark.classify(1.251, 1, 0.125, CONFIG)[1])
        self.assertEqual("inconclusive", benchmark.classify(1, 1, 0.126, CONFIG)[1])

    def test_negative_loss_is_retained_and_not_claimed_as_agreement(self):
        self.assertLess(benchmark.loss_db(1.01), 0)
        self.assertEqual("inconclusive", benchmark.classify(0, -0.01, 0, CONFIG)[1])

    def test_invalid_transmission_is_rejected(self):
        for value in (0, -1, math.nan, math.inf):
            with self.subTest(value=value), self.assertRaises(ValueError):
                benchmark.loss_db(value)

    def test_committed_csv_reproduces_from_all_28_raw_runs(self):
        rows = benchmark.compare(benchmark.load_runs(DATA / "raw", CONFIG), CONFIG)
        with (DATA / "comparison.csv").open(newline="") as file:
            committed = list(csv.DictReader(file))
        self.assertEqual(21, len(rows))
        self.assertEqual(len(rows), len(committed))
        for actual, expected in zip(rows, committed):
            for key, value in actual.items():
                if key == "status":
                    self.assertEqual(value, expected[key])
                else:
                    self.assertAlmostEqual(value, float(expected[key]), places=12)

    def test_artifacts_match_the_committed_provenance_manifest(self):
        manifest = json.loads((DATA / "manifest.json").read_text())
        self.assertEqual(28, sum(name.endswith(".json") and name.startswith("raw/")
                                 for name in manifest["sha256"]))
        for name, expected in manifest["sha256"].items():
            self.assertEqual(expected, hashlib.sha256((DATA / name).read_bytes()).hexdigest(), name)

    def test_missing_duplicate_mismatched_and_unproven_runs_are_rejected(self):
        original = json.loads(next((DATA / "raw").rglob("*.json")).read_text())
        mutations = [lambda run: run["provenance"].update(version="unknown"),
                     lambda run: run.update(reference_length_um=1),
                     lambda run: run["powers"].pop(),
                     lambda run: run["powers"][0].update(input_forward=0),
                     lambda run: run["powers"][0].update(output_forward=math.nan)]
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory)
            with self.assertRaisesRegex(ValueError, "matrix"):
                benchmark.load_runs(path, CONFIG)
            for mutation in mutations:
                run = copy.deepcopy(original)
                mutation(run)
                (path / "point.json").write_text(json.dumps(run))
                with self.assertRaises(ValueError):
                    benchmark.load_runs(path, CONFIG)
            for name in ("point.json", "duplicate.json"):
                (path / name).write_text(json.dumps(original))
            with self.assertRaisesRegex(ValueError, "Duplicate"):
                benchmark.load_runs(path, CONFIG)


CALIBRATION_SPEC = importlib.util.spec_from_file_location("bend_calibrate", SOURCE / "calibrate.py")
calibration = importlib.util.module_from_spec(CALIBRATION_SPEC)
CALIBRATION_SPEC.loader.exec_module(calibration)


class BendCalibrationTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.result = calibration.calibrate(DATA / "raw", CONFIG)
        cls.committed = json.loads((DATA / "calibration.json").read_text(encoding="utf-8"))

    def test_committed_calibration_reproduces_from_the_raw_runs(self):
        for key, value in self.result["fitted"].items():
            self.assertAlmostEqual(value, self.committed["fitted"][key], places=9, msg=key)
        self.assertEqual(self.result["published"], self.committed["published"])

    def test_benchmark_constants_mirror_the_published_fit(self):
        published = self.result["published"]
        self.assertEqual(published["radiation_db_per_90_at_reference"], benchmark.SOI_RADIATION_DB_PER_90_AT_REFERENCE)
        self.assertEqual(published["decay_length_um"], benchmark.SOI_RADIATION_DECAY_LENGTH_UM)
        self.assertEqual(published["junction_db_at_reference"], benchmark.SOI_JUNCTION_DB_AT_REFERENCE)
        self.assertEqual(self.result["calibrated_min_radius_um"], benchmark.SOI_CALIBRATED_MIN_RADIUS_UM)

    def test_published_coefficients_agree_at_every_sampled_point(self):
        self.assertEqual(21, self.result["published_fit"]["agree"])
        rows = benchmark.compare(benchmark.load_runs(DATA / "raw", CONFIG), CONFIG)
        self.assertTrue(all(row["status"] == "agree" for row in rows))

    def test_held_out_wavelength_is_predicted_within_tolerance(self):
        for fold in self.result["leave_one_wavelength_out"]:
            self.assertEqual(fold["points"], fold["agree"], fold["wavelength_nm"])

    def test_fit_is_passive_and_monotonic_in_radius(self):
        published = self.result["published"]
        self.assertTrue(all(value > 0 for value in published.values()))
        losses = [calibration.model_db(radius / 10, *published.values()) for radius in range(5, 500)]
        self.assertTrue(all(a >= b >= 0 for a, b in zip(losses, losses[1:])))


if __name__ == "__main__":
    unittest.main()
